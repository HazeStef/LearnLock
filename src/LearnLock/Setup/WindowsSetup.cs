using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using LearnLock.Core;
using Microsoft.Win32;

namespace LearnLock;

internal sealed class SetupException : Exception
{
	public SetupException(string message) : base(message)
	{
	}
}

/// <summary>Everything the installer and the uninstaller change on Windows. The decisions are in SetupPlanner (unit tested).</summary>
internal static class WindowsSetup
{
	private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\LearnLock";

	// Well-known SIDs instead of group names: on Danish Windows the groups are "Administratorer" and "Brugere".
	private const string SidAdministrators = "S-1-5-32-544";
	private const string SidUsers = "S-1-5-32-545";
	private const string SidSystem = "S-1-5-18";

	public static bool IsAdministrator() =>
		new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

	public static string CurrentUserSid => WindowsIdentity.GetCurrent().User?.Value ?? "";

	/// <summary>Starts this exe again with administrator rights (Windows shows its UAC prompt). False if the parent said no.</summary>
	public static bool RelaunchElevated(string arguments)
	{
		try
		{
			Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments) { UseShellExecute = true, Verb = "runas" });
			return true;
		}
		catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED: "No" in the UAC prompt
		{
			return false;
		}
	}

	public static InstallRecord? ReadRecord() => SetupPlanner.ReadRecord(InstallLocation.RecordFile);

	public static bool PinAlreadySet() =>
		File.Exists(InstallLocation.ConfigFile) && PinHasher.IsConfigured(Storage.LoadConfig(InstallLocation.ConfigFile).Value?.ParentPin);

	/// <summary>True when content.json is there and is not the one the installer wrote: the parent has edited it.</summary>
	public static bool ContentIsEdited() =>
		File.Exists(InstallLocation.ContentFile)
		&& !SetupPlanner.ReplaceContent(File.ReadAllText(InstallLocation.ContentFile), ReadRecord()?.ContentHash, reset: false);

	public static AppConfig? CurrentConfig() =>
		File.Exists(InstallLocation.ConfigFile) ? Storage.LoadConfig(InstallLocation.ConfigFile).Value : null;

	// ---------- install ----------

	public static void Install(SetupChoices choices, Action<string> say)
	{
		InstallRecord? previous = ReadRecord();
		List<string> errors = SetupPlanner.Validate(choices, PinAlreadySet());
		if (errors.Count > 0)
		{
			throw new SetupException(string.Join(" ", errors));
		}

		say("Lukker LearnLock, hvis den kører...");
		StopOtherInstances();

		say($"Kopierer programmet til {InstallLocation.InstallDir}");
		Directory.CreateDirectory(InstallLocation.InstallDir);
		string self = Path.GetFullPath(Environment.ProcessPath!);
		if (!string.Equals(self, InstallLocation.ExePath, StringComparison.OrdinalIgnoreCase))
		{
			CopyWithRetry(self, InstallLocation.ExePath);
		}

		RemoveDownloadMark(InstallLocation.ExePath);
		string webDir = Path.Combine(InstallLocation.InstallDir, "web");
		if (Directory.Exists(webDir))
		{
			Directory.Delete(webDir, recursive: true);
		}

		Payload.Extract("web", webDir);

		say($"Gemmer indstillinger og lektioner i {InstallLocation.DataDir}");
		Directory.CreateDirectory(InstallLocation.DataDir);
		AppConfig config = SetupPlanner.MergeConfig(CurrentConfig(), choices);
		File.WriteAllText(InstallLocation.ConfigFile, SetupPlanner.Serialize(config));
		string? currentContent = File.Exists(InstallLocation.ContentFile) ? File.ReadAllText(InstallLocation.ContentFile) : null;
		string? contentHash = previous?.ContentHash;
		if (SetupPlanner.ReplaceContent(currentContent, contentHash, choices.ResetContent))
		{
			string shipped = Payload.ReadText("defaults/content.json");
			File.WriteAllText(InstallLocation.ContentFile, shipped);
			contentHash = SetupPlanner.ContentHash(shipped);
			say("  Videoer og spørgsmål: de nyeste er lagt ind");
		}
		else
		{
			say("  Videoer og spørgsmål: dine egne rettelser er bevaret");
		}

		// Administrators and SYSTEM may change the files; ordinary users (the children) may only read them.
		Run("icacls.exe", $"\"{InstallLocation.DataDir}\" /inheritance:r /grant:r *{SidAdministrators}:(OI)(CI)F *{SidSystem}:(OI)(CI)F *{SidUsers}:(OI)(CI)RX", "rettighederne på " + InstallLocation.DataDir);

		var check = new HostPaths { WebDir = webDir, DataDir = InstallLocation.DataDir, StateDir = Path.GetTempPath() };
		List<string> problems = Program.CheckProblems(check, out _).Where(p => !p.StartsWith("webview2", StringComparison.Ordinal)).ToList();
		if (problems.Count > 0)
		{
			throw new SetupException("Filerne har problemer: " + string.Join(" ", problems));
		}

		say("Opretter planlagte opgaver (start ved login)...");
		foreach (InstalledChild removed in SetupPlanner.Removed(previous, choices.Children))
		{
			DeleteTask(TaskNameFromAccount(removed.Account));
			if (removed.TaskManagerDisabled)
			{
				SetTaskManagerPolicy(removed.Sid, disable: false, say);
			}

			say($"  {removed.Account}: fjernet");
		}

		var taskManagerOff = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (LocalAccount child in choices.Children)
		{
			CreateTask(child, choices.RelaunchMinutes);
			bool wasOff = previous?.Users.Any(u => string.Equals(u.Sid, child.Sid, StringComparison.OrdinalIgnoreCase) && u.TaskManagerDisabled) ?? false;
			bool off = SetupPlanner.TaskManagerOff(wasOff, choices.DisableTaskManager, disable => SetTaskManagerPolicy(child.Sid, disable, say));

			if (off)
			{
				taskManagerOff.Add(child.Sid);
			}

			say($"  {child.Account}: starter ved login{(choices.RelaunchMinutes > 0 ? " og igen hvert minut, hvis den lukkes" : "")}{(off ? ", Jobliste slået fra" : "")}");
		}

		InstallRecord record = SetupPlanner.Record(choices, InstallLocation.InstallDir, Payload.Version, c => taskManagerOff.Contains(c.Sid), contentHash);
		File.WriteAllText(InstallLocation.RecordFile, SetupPlanner.Serialize(record));

		say("Tilføjer LearnLock under Indstillinger > Apps...");
		RegisterUninstall();
		say("Færdig.");
	}

	private static void CopyWithRetry(string source, string target)
	{
		for (int attempt = 1; ; attempt++)
		{
			try
			{
				File.Copy(source, target, overwrite: true);
				return;
			}
			catch (IOException) when (attempt < 10)
			{
				Thread.Sleep(500); // a LearnLock that was just stopped may hold the file for a moment
			}
		}
	}

	/// <summary>A downloaded file carries a "came from the internet" mark; SmartScreen could then stop the lock at the child's sign-in.</summary>
	private static void RemoveDownloadMark(string path) => DeleteFile(path + ":Zone.Identifier");

	private static void StopOtherInstances()
	{
		foreach (Process process in Process.GetProcessesByName("LearnLock"))
		{
			using (process)
			{
				if (process.Id == Environment.ProcessId)
				{
					continue;
				}

				try
				{
					process.Kill();
					process.WaitForExit(5000);
				}
				catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
				{
				}
			}
		}
	}

	private static string TaskNameFromAccount(string account) => "LearnLock - " + account.Split('\\')[^1];

	private static void CreateTask(LocalAccount child, int relaunchMinutes)
	{
		string file = Path.Combine(Path.GetTempPath(), $"learnlock-task-{Guid.NewGuid():N}.xml");
		try
		{
			File.WriteAllText(file, SetupPlanner.TaskXml(child, InstallLocation.ExePath, relaunchMinutes), Encoding.Unicode);
			Run("schtasks.exe", $"/Create /TN \"{SetupPlanner.TaskFolder}{SetupPlanner.TaskName(child)}\" /XML \"{file}\" /F", "den planlagte opgave for " + child.Account);
		}
		finally
		{
			File.Delete(file);
		}
	}

	private static void DeleteTask(string name) =>
		Run("schtasks.exe", $"/Delete /TN \"{SetupPlanner.TaskFolder}{name}\" /F", null);

	/// <summary>Removes every task in the LearnLock folder and the folder itself (also tasks made by older versions).</summary>
	private static void DeleteTaskFolder()
	{
		try
		{
			Type? type = Type.GetTypeFromProgID("Schedule.Service");
			if (type is null)
			{
				return;
			}

			dynamic service = Activator.CreateInstance(type)!;
			service.Connect();
			dynamic folder = service.GetFolder(SetupPlanner.TaskFolder.TrimEnd('\\'));
			foreach (dynamic task in folder.GetTasks(1))
			{
				folder.DeleteTask(task.Name, 0);
			}

			service.GetFolder("\\").DeleteFolder("LearnLock", 0);
		}
		catch (Exception ex) when (ex is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or FileNotFoundException)
		{
			// The folder is not there (any more).
		}
	}

	/// <summary>Turns Task Manager off or on for one account, also when that account is not signed in.</summary>
	private static bool SetTaskManagerPolicy(string sid, bool disable, Action<string> say)
	{
		string hive = sid;
		bool mounted = false;
		using (RegistryKey? loaded = Registry.Users.OpenSubKey(sid))
		{
			if (loaded is null)
			{
				string? profile = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{sid}")?.GetValue("ProfileImagePath") as string;
				string? ntuser = profile is null ? null : Path.Combine(Environment.ExpandEnvironmentVariables(profile), "NTUSER.DAT");
				if (ntuser is null || !File.Exists(ntuser))
				{
					say("  Kontoen har aldrig været logget ind, så Jobliste kunne ikke slås fra. Log ind på kontoen én gang, og kør installationen igen.");
					return false;
				}

				hive = "LearnLock_" + sid.Replace('-', '_');
				if (Run("reg.exe", $"load \"HKU\\{hive}\" \"{ntuser}\"", null) != 0)
				{
					say("  Kunne ikke åbne kontoens indstillinger (er den logget ind lige nu?).");
					return false;
				}

				mounted = true;
			}
		}

		try
		{
			using RegistryKey key = Registry.Users.CreateSubKey($@"{hive}\Software\Microsoft\Windows\CurrentVersion\Policies\System");
			if (disable)
			{
				key.SetValue("DisableTaskMgr", 1, RegistryValueKind.DWord);
			}
			else
			{
				key.DeleteValue("DisableTaskMgr", throwOnMissingValue: false);
			}

			return true;
		}
		finally
		{
			if (mounted)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				Run("reg.exe", $"unload \"HKU\\{hive}\"", null);
			}
		}
	}

	private static void RegisterUninstall()
	{
		string exe = InstallLocation.ExePath;
		using RegistryKey key = Registry.LocalMachine.CreateSubKey(UninstallKey);
		key.SetValue("DisplayName", "LearnLock");
		key.SetValue("DisplayVersion", Payload.Version);
		key.SetValue("Publisher", "LearnLock");
		key.SetValue("DisplayIcon", $"\"{exe}\",0");
		key.SetValue("InstallLocation", InstallLocation.InstallDir);
		key.SetValue("UninstallString", $"\"{exe}\" --uninstall");
		key.SetValue("QuietUninstallString", $"\"{exe}\" --uninstall --silent");
		key.SetValue("ModifyPath", $"\"{exe}\" --setup"); // "Rediger" in Settings: change children, PIN or settings
		key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
		key.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
	}

	// ---------- uninstall ----------

	public static void Uninstall(bool keepSettings, Action<string> say)
	{
		InstallRecord? record = ReadRecord();

		say("Fjerner de planlagte opgaver...");
		foreach (InstalledChild child in record?.Users ?? new List<InstalledChild>())
		{
			DeleteTask(TaskNameFromAccount(child.Account));
		}

		DeleteTaskFolder();

		foreach (InstalledChild child in record?.Users.Where(u => u.TaskManagerDisabled) ?? Enumerable.Empty<InstalledChild>())
		{
			if (SetTaskManagerPolicy(child.Sid, disable: false, say))
			{
				say($"  Jobliste er slået til igen for {child.Account}");
			}
		}

		say("Lukker LearnLock...");
		StopOtherInstances();
		Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);

		if (!keepSettings)
		{
			say("Fjerner indstillinger og børnenes LearnLock-data...");
			foreach (InstalledChild child in record?.Users ?? new List<InstalledChild>())
			{
				string? profile = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{child.Sid}")?.GetValue("ProfileImagePath") as string;
				if (profile is not null)
				{
					TryDeleteDirectory(Path.Combine(Environment.ExpandEnvironmentVariables(profile), "AppData", "Local", "LearnLock"));
				}
			}

			TryDeleteDirectory(InstallLocation.DataDir);
		}

		say("Fjerner programmet...");
		string installDir = record?.InstallDir is { Length: > 0 } dir ? dir : InstallLocation.InstallDir;
		string self = Path.GetFullPath(Environment.ProcessPath!);
		if (self.StartsWith(Path.GetFullPath(installDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
		{
			// A running exe cannot delete itself: a hidden command removes the folder a few seconds after we exit.
			Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 5 > nul & rmdir /s /q \"{installDir}\"")
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				WorkingDirectory = Path.GetTempPath(),
			});
		}
		else
		{
			TryDeleteDirectory(installDir);
		}

		say("LearnLock er fjernet.");
	}

	private static void TryDeleteDirectory(string path)
	{
		try
		{
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	// ---------- accounts ----------

	/// <summary>The local accounts on this PC, with SID and whether they are administrators.</summary>
	public static List<LocalAccount> LocalAccounts()
	{
		var accounts = new List<LocalAccount>();
		int resume = 0;
		int status;
		do
		{
			status = NetUserEnum(null, 1, FilterNormalAccount, out IntPtr buffer, MaxPreferredLength, out int read, out _, ref resume);
			try
			{
				if (status is not (0 or ErrorMoreData))
				{
					break;
				}

				int size = Marshal.SizeOf<UserInfo1>();
				for (int i = 0; i < read; i++)
				{
					var info = Marshal.PtrToStructure<UserInfo1>(buffer + (i * size));
					try
					{
						var sid = (SecurityIdentifier)new NTAccount(Environment.MachineName, info.Name).Translate(typeof(SecurityIdentifier));
						string account = ((NTAccount)sid.Translate(typeof(NTAccount))).Value;
						accounts.Add(new LocalAccount(info.Name, account, sid.Value, info.Privilege == UserPrivAdmin, (info.Flags & UfAccountDisable) != 0));
					}
					catch (IdentityNotMappedException)
					{
					}
				}
			}
			finally
			{
				if (buffer != IntPtr.Zero)
				{
					NetApiBufferFree(buffer);
				}
			}
		}
		while (status == ErrorMoreData);

		return accounts;
	}

	// ---------- helpers ----------

	/// <summary>Runs a Windows tool hidden. With <paramref name="what"/> a failure is an error; without, it is only returned.</summary>
	private static int Run(string file, string arguments, string? what)
	{
		var start = new ProcessStartInfo(file, arguments)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		using Process process = Process.Start(start)!;
		string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
		process.WaitForExit();
		if (process.ExitCode != 0 && what is not null)
		{
			throw new SetupException($"Kunne ikke oprette {what}: {output.Trim()}");
		}

		return process.ExitCode;
	}

	private const int FilterNormalAccount = 2;
	private const int MaxPreferredLength = -1;
	private const int ErrorMoreData = 234;
	private const int UserPrivAdmin = 2;
	private const int UfAccountDisable = 0x2;

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct UserInfo1
	{
		public string Name;
		public string Password;
		public int PasswordAge;
		public int Privilege;
		public string HomeDir;
		public string Comment;
		public int Flags;
		public string ScriptPath;
	}

	[DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
	private static extern int NetUserEnum(string? server, int level, int filter, out IntPtr buffer, int preferredMaxLength, out int entriesRead, out int totalEntries, ref int resumeHandle);

	[DllImport("netapi32.dll")]
	private static extern int NetApiBufferFree(IntPtr buffer);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool DeleteFile(string path);
}
