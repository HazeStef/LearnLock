using System.Security;
using System.Text.Json;

namespace LearnLock.Core;

/// <summary>What the installer remembers (install.json in %ProgramData%\LearnLock), so a re-run and the uninstaller know what was done.</summary>
public sealed class InstallRecord
{
	public string InstallDir { get; set; } = "";
	public string Version { get; set; } = "";
	public List<InstalledChild> Users { get; set; } = new();

	/// <summary>SHA-256 of the content.json the installer wrote: if the file still matches, no parent has edited it.</summary>
	public string? ContentHash { get; set; }
}

public sealed class InstalledChild
{
	public string Account { get; set; } = "";
	public string Sid { get; set; } = "";
	public bool TaskManagerDisabled { get; set; }
}

/// <summary>A Windows account the parent can tick in the installer.</summary>
public sealed record LocalAccount(string Name, string Account, string Sid, bool IsAdmin, bool IsDisabled);

/// <summary>The choices made in the installer (or on the command line with --silent).</summary>
public sealed class SetupChoices
{
	public List<LocalAccount> Children { get; set; } = new();
	public string? NewPin { get; set; }
	public string Language { get; set; } = "en";
	public string Frequency { get; set; } = Frequencies.EveryLogon;
	public bool DisableTaskManager { get; set; }
	public int RelaunchMinutes { get; set; } = 1;
	public bool ResetContent { get; set; }
}

/// <summary>Installer decisions that do not need Windows, kept here so they are unit tested.</summary>
public static class SetupPlanner
{
	public const string TaskFolder = @"\LearnLock\";

	private static readonly HashSet<string> BuiltInAccounts = new(StringComparer.OrdinalIgnoreCase)
	{
		"Administrator", "Guest", "DefaultAccount", "WDAGUtilityAccount", "defaultuser0",
		"Administrateur", "Invité", "Gast", "Gæst", "Invitado", "Gjest", "Gäst",
	};

	/// <summary>The accounts worth offering: enabled, not built in, not the parent running the installer.</summary>
	public static List<LocalAccount> Offerable(IEnumerable<LocalAccount> all, string currentUserSid) =>
		all.Where(a => !a.IsDisabled
				&& a.Sid != currentUserSid
				&& !BuiltInAccounts.Contains(a.Name)
				&& !a.Sid.EndsWith("-500", StringComparison.Ordinal) // the built-in Administrator, whatever it is called
				&& !a.Sid.EndsWith("-501", StringComparison.Ordinal)) // the built-in Guest
			.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
			.ToList();

	public static string TaskName(LocalAccount child) => $"LearnLock - {child.Name}";

	/// <summary>Children ticked before but not now: their tasks (and Task Manager setting) are undone.</summary>
	public static List<InstalledChild> Removed(InstallRecord? previous, IEnumerable<LocalAccount> chosen)
	{
		var keep = new HashSet<string>(chosen.Select(c => c.Sid), StringComparer.OrdinalIgnoreCase);
		return previous?.Users.Where(u => !keep.Contains(u.Sid)).ToList() ?? new List<InstalledChild>();
	}

	/// <summary>
	/// The new config.json: the previous settings stay (a parent may have edited them), the installer's
	/// choices are applied, and the PIN is only replaced when a new one was typed.
	/// </summary>
	public static AppConfig MergeConfig(AppConfig? previous, SetupChoices choices)
	{
		AppConfig config = previous ?? new AppConfig();
		config.Language = choices.Language;
		config.Frequency = choices.Frequency;
		if (choices.NewPin is not null)
		{
			config.ParentPin = PinHasher.Create(choices.NewPin);
		}

		return config;
	}

	/// <summary>
	/// An update brings its new videos along, unless the parent has edited content.json: their work is
	/// only replaced when they ask for it. Without a recorded hash the file is treated as edited.
	/// </summary>
	public static bool ReplaceContent(string? currentText, string? recordedHash, bool reset) =>
		reset || currentText is null || (recordedHash is not null && string.Equals(ContentHash(currentText), recordedHash, StringComparison.OrdinalIgnoreCase));

	public static string ContentHash(string text) =>
		Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n"))));

	public static List<string> Validate(SetupChoices choices, bool pinAlreadySet)
	{
		var errors = new List<string>();
		if (choices.Children.Count == 0)
		{
			errors.Add("Vælg mindst én konto til et barn.");
		}

		if (choices.NewPin is null && !pinAlreadySet)
		{
			errors.Add("Vælg en forælder-PIN.");
		}

		if (choices.NewPin is not null && !PinHasher.IsValidFormat(choices.NewPin))
		{
			errors.Add($"PIN skal være {PinHasher.MinLength} til {PinHasher.MaxLength} cifre.");
		}

		if (choices.RelaunchMinutes is < 0 or > 60)
		{
			errors.Add("Genstart skal være mellem 0 og 60 minutter.");
		}

		return errors;
	}

	/// <summary>
	/// Whether Task Manager is now off for a child: wanted and done, or wanted off before and turning it back on failed.
	/// The uninstaller turns it back on for every child recorded as off.
	/// </summary>
	public static bool TaskManagerOff(bool wasOff, bool wantOff, Func<bool, bool> apply) =>
		wantOff ? apply(true) || wasOff
		: wasOff && !apply(false);

	public static InstallRecord Record(SetupChoices choices, string installDir, string version, Func<LocalAccount, bool> taskManagerOffNow, string? contentHash = null) =>
		new()
		{
			InstallDir = installDir,
			Version = version,
			ContentHash = contentHash,
			Users = choices.Children.Select(c => new InstalledChild { Account = c.Account, Sid = c.Sid, TaskManagerDisabled = taskManagerOffNow(c) }).ToList(),
		};

	/// <summary>
	/// The scheduled task: at the child's sign-in, as the child, and again every minute so closing
	/// LearnLock from Task Manager does not help (a relaunch after the lesson was passed exits at once).
	/// </summary>
	public static string TaskXml(LocalAccount child, string exePath, int relaunchMinutes)
	{
		static string X(string s) => SecurityElement.Escape(s) ?? "";
		string repetition = relaunchMinutes > 0
			? $"<Repetition><Interval>PT{relaunchMinutes}M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>"
			: "";
		return $"""
			<?xml version="1.0" encoding="UTF-16"?>
			<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
			  <RegistrationInfo>
			    <Description>LearnLock: a learning video and a quiz before the computer can be used.</Description>
			  </RegistrationInfo>
			  <Triggers>
			    <LogonTrigger>
			      <Enabled>true</Enabled>
			      <UserId>{X(child.Account)}</UserId>
			      {repetition}
			    </LogonTrigger>
			  </Triggers>
			  <Principals>
			    <Principal id="Child">
			      <UserId>{X(child.Sid)}</UserId>
			      <LogonType>InteractiveToken</LogonType>
			      <RunLevel>LeastPrivilege</RunLevel>
			    </Principal>
			  </Principals>
			  <Settings>
			    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
			    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
			    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
			    <AllowHardTerminate>true</AllowHardTerminate>
			    <StartWhenAvailable>false</StartWhenAvailable>
			    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
			    <IdleSettings>
			      <StopOnIdleEnd>false</StopOnIdleEnd>
			      <RestartOnIdle>false</RestartOnIdle>
			    </IdleSettings>
			    <AllowStartOnDemand>true</AllowStartOnDemand>
			    <Enabled>true</Enabled>
			    <Hidden>false</Hidden>
			    <RunOnlyIfIdle>false</RunOnlyIfIdle>
			    <WakeToRun>false</WakeToRun>
			    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
			    <Priority>4</Priority>
			  </Settings>
			  <Actions Context="Child">
			    <Exec>
			      <Command>"{X(exePath)}"</Command>
			      <Arguments>--lock</Arguments>
			    </Exec>
			  </Actions>
			</Task>
			""";
	}

	public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json.Options);

	public static InstallRecord? ReadRecord(string path)
	{
		try
		{
			return File.Exists(path) ? JsonSerializer.Deserialize<InstallRecord>(File.ReadAllText(path), Json.Options) : null;
		}
		catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
		{
			return null;
		}
	}
}
