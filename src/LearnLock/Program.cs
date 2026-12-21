using System.Reflection;
using LearnLock.Core;
using Microsoft.Web.WebView2.Core;

namespace LearnLock;

/// <summary>
/// One file, several jobs, picked by the command line:
///   LearnLock-Setup.exe            downloaded copy, no arguments: the installer (asks for administrator rights)
///   LearnLock.exe --lock           the lock, started by the scheduled task at the child's sign-in
///   LearnLock.exe --uninstall      the uninstaller (Settings > Apps runs this)
///   --setup / --demo / --check REPORT / --selftest DIR (CI: the page and every video on real Windows)
///   --setup-shots DIR (CI: a picture of each page of the installer; changes nothing)
/// The installed copy without arguments is the lock, so tasks made by older versions keep working.
/// </summary>
internal static class Program
{
	[STAThread]
	private static int Main(string[] args)
	{
		HostOptions options = HostOptions.Parse(args);
		return options.Mode switch
		{
			HostMode.Setup => SetupMain.Install(options),
			HostMode.Uninstall => SetupMain.Uninstall(options),
			HostMode.SetupShots => SetupMain.Shots(options.ReportPath!),
			HostMode.Check => Check(HostPaths.Resolve(options), options.ReportPath!),
			_ => RunLock(options),
		};
	}

	/// <summary>Exit codes: 0 nothing to do or unlocked, 2 config.json broken, 3 lessons broken and no PIN; self-test: see LockForm.</summary>
	private static int RunLock(HostOptions options)
	{
		HostPaths paths = HostPaths.Resolve(options);
		var log = new FileLog(paths.LogFile);

		// One lock per sign-in: the every-minute relaunch finds this and leaves at once.
		using var mutex = new Mutex(initiallyOwned: true, options.Mode == HostMode.Lock ? @"Local\LearnLock.Lock" : $@"Local\LearnLock.{options.Mode}", out bool first);
		if (!first)
		{
			return 0;
		}

		LoadResult<AppConfig> config = Storage.LoadConfig(paths.ConfigFile);
		if (!config.Ok)
		{
			// Without settings there is no parent PIN either, so locking now could lock everyone out for good.
			log.Write("Not locking: config.json has problems: " + string.Join(" ", config.Errors));
			return 2;
		}

		LoadResult<LessonContent> content = Storage.LoadContent(paths.ContentFile, config.Value!.QuestionsPerQuiz);
		LockState state = Storage.LoadState(paths.StateFile);
		string sessionKey = SessionKey.Get();
		if (options.Mode == HostMode.Lock && !Gate.ShouldLock(config.Value, state, DateOnly.FromDateTime(DateTime.Now), sessionKey))
		{
			return 0;
		}

		var controller = new LockController(config.Value, content.Value, content.Errors, state, new Random(),
			() => DateTime.Now, sessionKey, s => { if (!options.Windowed) { Storage.SaveState(paths.StateFile, s); } }, log.Write);
		if (controller.MustFailOpen)
		{
			log.Write("Not locking: the lessons have problems and no parent PIN is set: " + string.Join(" ", content.Errors));
			return 3;
		}

		log.Write($"Started {options.Mode} (session {sessionKey}, data {paths.DataDir}, version {Payload.Version}).");
		ApplicationConfiguration.Initialize();
		var form = new LockForm(controller, content.Value, paths, options, log);
		Application.Run(form);
		log.Write("Closed.");
		return form.ExitCode;
	}

	/// <summary>LearnLock.exe --check report.txt: validates the installed files, for the installer and for parents editing them.</summary>
	internal static int Check(HostPaths paths, string reportPath)
	{
		List<string> problems = CheckProblems(paths, out string? webView);
		var report = new List<string> { problems.Count == 0 ? "OK" : "PROBLEMS", $"data: {paths.DataDir}", $"webview2: {webView ?? "missing"}", $"version: {Payload.Version}" };
		report.AddRange(problems);
		File.WriteAllLines(reportPath, report);
		return problems.Count == 0 ? 0 : 1;
	}

	internal static List<string> CheckProblems(HostPaths paths, out string? webView)
	{
		var problems = new List<string>();
		LoadResult<AppConfig> config = Storage.LoadConfig(paths.ConfigFile);
		problems.AddRange(config.Errors.Select(e => "config: " + e));
		if (config.Value is not null)
		{
			LoadResult<LessonContent> content = Storage.LoadContent(paths.ContentFile, config.Value.QuestionsPerQuiz);
			problems.AddRange(content.Errors.Select(e => "content: " + e));
			if (!PinHasher.IsConfigured(config.Value.ParentPin))
			{
				problems.Add("config: no parent PIN is set (run LearnLock-Setup.exe again).");
			}
		}

		if (!File.Exists(Path.Combine(paths.WebDir, "index.html")))
		{
			problems.Add($"web: {paths.WebDir}\\index.html is missing.");
		}

		webView = WebView2Version();
		if (string.IsNullOrEmpty(webView))
		{
			problems.Add("webview2: the Microsoft Edge WebView2 Runtime is not installed (https://go.microsoft.com/fwlink/p/?LinkId=2124703).");
		}

		return problems;
	}

	internal static string? WebView2Version()
	{
		try
		{
			return CoreWebView2Environment.GetAvailableBrowserVersionString();
		}
		catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or DllNotFoundException or BadImageFormatException)
		{
			return null;
		}
	}
}

internal enum HostMode
{
	Lock,
	Setup,
	Uninstall,
	Demo,
	Check,
	SelfTest,
	SetupShots,
}

internal sealed class HostOptions
{
	public HostMode Mode { get; private set; }
	public bool DevTools { get; private set; }
	public string? DataDir { get; private set; }
	public string? ReportPath { get; private set; }
	public bool Silent { get; private set; }
	public List<string> Users { get; } = new();
	public string? Pin { get; private set; }
	/// <summary>Null when not given: a re-install keeps what config.json already says.</summary>
	public string? Language { get; private set; }
	public string? Frequency { get; private set; }
	public bool DisableTaskManager { get; private set; }
	public bool ResetContent { get; private set; }
	public int RelaunchMinutes { get; private set; } = 1;
	public bool KeepSettings { get; private set; }
	public string? LogPath { get; private set; }

	/// <summary>A normal window, nothing saved, no keyboard blocking: --demo and --selftest.</summary>
	public bool Windowed => Mode is HostMode.Demo or HostMode.SelfTest;

	public static HostOptions Parse(string[] args)
	{
		var options = new HostOptions();
		HostMode? mode = null;
		for (int i = 0; i < args.Length; i++)
		{
			string next = i + 1 < args.Length ? args[i + 1] : "";
			switch (args[i].ToLowerInvariant())
			{
				case "--lock": mode = HostMode.Lock; break;
				case "--setup": mode = HostMode.Setup; break;
				case "--uninstall": mode = HostMode.Uninstall; break;
				case "--demo": mode = HostMode.Demo; break;
				case "--check" when next != "": mode = HostMode.Check; options.ReportPath = args[++i]; break;
				case "--selftest" when next != "": mode = HostMode.SelfTest; options.ReportPath = args[++i]; break;
				case "--setup-shots" when next != "": mode = HostMode.SetupShots; options.ReportPath = args[++i]; break;
				case "--devtools": options.DevTools = true; break;
				case "--data" when next != "": options.DataDir = args[++i]; break;

				// Unattended install (for automation and the CI test): --setup --silent --users a,b --pin 1234
				case "--silent": options.Silent = true; break;
				case "--users" when next != "": options.Users.AddRange(args[++i].Split(',', ';').Select(u => u.Trim()).Where(u => u != "")); break;
				case "--pin" when next != "": options.Pin = args[++i]; break;
				case "--language" when next != "": options.Language = args[++i]; break;
				case "--frequency" when next != "": options.Frequency = args[++i]; break;
				case "--disable-taskmanager": options.DisableTaskManager = true; break;
				case "--reset-content": options.ResetContent = true; break;
				case "--relaunch" when int.TryParse(next, out int minutes): options.RelaunchMinutes = minutes; i++; break;
				case "--keep-settings": options.KeepSettings = true; break;
				case "--log" when next != "": options.LogPath = args[++i]; break;
			}
		}

		options.Mode = mode ?? (InstallLocation.IsInstalledCopy ? HostMode.Lock : HostMode.Setup);
		return options;
	}
}

/// <summary>Where an installed LearnLock lives.</summary>
internal static class InstallLocation
{
	public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LearnLock");
	public static string ExePath => Path.Combine(InstallDir, "LearnLock.exe");
	public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "LearnLock");
	public static string ConfigFile => Path.Combine(DataDir, "config.json");
	public static string ContentFile => Path.Combine(DataDir, "content.json");
	public static string RecordFile => Path.Combine(DataDir, "install.json");

	public static bool IsInstalledCopy =>
		Environment.ProcessPath is { } self && string.Equals(Path.GetFullPath(self), ExePath, StringComparison.OrdinalIgnoreCase);
}

internal sealed class HostPaths
{
	public required string WebDir { get; init; }
	public required string DataDir { get; init; }
	public required string StateDir { get; init; }
	public string ConfigFile => Path.Combine(DataDir, "config.json");
	public string ContentFile => Path.Combine(DataDir, "content.json");
	public string StateFile => Path.Combine(StateDir, "state.json");
	public string LogFile => Path.Combine(StateDir, "learnlock.log");
	public string WebViewDataDir => Path.Combine(StateDir, "WebView2");

	public static HostPaths Resolve(HostOptions options)
	{
		// The installed copy has its page in Program Files (children cannot change it). Anywhere else
		// (a downloaded copy running --demo or --selftest) the built-in page is unpacked to a temp folder.
		string webDir = Path.Combine(AppContext.BaseDirectory, "web");
		if (!File.Exists(Path.Combine(webDir, "index.html")))
		{
			webDir = Path.Combine(Path.GetTempPath(), $"LearnLock-web-{Payload.Version}");
			Payload.Extract("web", webDir);
		}

		string dataDir;
		if (options.DataDir is not null)
		{
			dataDir = options.DataDir;
		}
		else if (options.Mode != HostMode.SelfTest && File.Exists(InstallLocation.ConfigFile))
		{
			dataDir = InstallLocation.DataDir;
		}
		else
		{
			dataDir = Path.Combine(Path.GetTempPath(), $"LearnLock-defaults-{Payload.Version}");
			Payload.Extract("defaults", dataDir);
		}

		// Per child: their own state, log and browser cache, in a folder they can write to.
		string stateDir = options.Windowed
			? Path.Combine(Path.GetTempPath(), "LearnLock-demo")
			: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LearnLock");

		return new HostPaths { WebDir = webDir, DataDir = dataDir, StateDir = stateDir };
	}
}

/// <summary>The page (web/) and the default lessons (defaults/) are built into the exe.</summary>
internal static class Payload
{
	private static readonly Assembly Self = typeof(Payload).Assembly;

	public static string Version => Self.GetName().Version?.ToString(3) ?? "0.0.0";

	public static void Extract(string folder, string targetDir)
	{
		Directory.CreateDirectory(targetDir);
		string prefix = $"payload/{folder}/";
		foreach (string name in Self.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)))
		{
			string target = Path.Combine(targetDir, name[prefix.Length..]);
			try
			{
				using Stream source = Self.GetManifestResourceStream(name)!;
				using FileStream file = File.Create(target);
				source.CopyTo(file);
			}
			catch (IOException) when (File.Exists(target))
			{
				// Another LearnLock is writing the same file at this moment; its copy is just as good.
			}
		}
	}

	public static string ReadText(string name)
	{
		using Stream stream = Self.GetManifestResourceStream("payload/" + name) ?? throw new FileNotFoundException("Built-in file missing: " + name);
		using var reader = new StreamReader(stream);
		return reader.ReadToEnd();
	}
}

internal sealed class FileLog
{
	private const long MaxBytes = 1_000_000;
	private readonly string _path;
	private readonly object _gate = new();

	public FileLog(string path) => _path = path;

	public void Write(string line)
	{
		try
		{
			lock (_gate)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
				var info = new FileInfo(_path);
				if (info.Exists && info.Length > MaxBytes)
				{
					File.Move(_path, _path + ".old", overwrite: true);
				}

				File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Logging must never stop the lock.
		}
	}
}
