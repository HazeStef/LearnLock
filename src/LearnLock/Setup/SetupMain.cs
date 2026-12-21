using LearnLock.Core;

namespace LearnLock;

/// <summary>The installer's and uninstaller's entry points: rights, the unattended mode, the windows.</summary>
internal static class SetupMain
{
	/// <summary>Exit codes: 0 done (or the parent said no to the UAC prompt), 1 failed, 5 not run as administrator (--silent).</summary>
	public static int Install(HostOptions options)
	{
		if (!WindowsSetup.IsAdministrator())
		{
			return Elevate(options, "--setup");
		}

		if (options.Silent)
		{
			return Unattended(options, log => WindowsSetup.Install(ChoicesFrom(options), log));
		}

		ApplicationConfiguration.Initialize();
		Application.Run(new SetupForm());
		return 0;
	}

	public static int Uninstall(HostOptions options)
	{
		if (!WindowsSetup.IsAdministrator())
		{
			return Elevate(options, "--uninstall");
		}

		if (options.Silent)
		{
			return Unattended(options, log => WindowsSetup.Uninstall(options.KeepSettings, log));
		}

		ApplicationConfiguration.Initialize();
		var keep = new TaskDialogVerificationCheckBox("Behold PIN, indstillinger og rettede spørgsmål (til en senere geninstallation)");
		var remove = new TaskDialogButton("Fjern LearnLock");
		var page = new TaskDialogPage
		{
			Caption = "LearnLock",
			Heading = "Vil du fjerne LearnLock fra denne computer?",
			Text = "Børnene skal så ikke længere se en video og tage en quiz, når de logger ind. Jobliste bliver slået til igen, hvis installationen slog den fra.",
			Icon = TaskDialogIcon.Warning,
			Verification = keep,
			Buttons = { remove, TaskDialogButton.Cancel },
		};
		if (TaskDialog.ShowDialog(page) != remove)
		{
			return 0;
		}

		try
		{
			WindowsSetup.Uninstall(keep.Checked, _ => { });
			TaskDialog.ShowDialog(new TaskDialogPage { Caption = "LearnLock", Heading = "LearnLock er fjernet.", Icon = TaskDialogIcon.ShieldSuccessGreenBar });
			return 0;
		}
		catch (Exception ex) when (ex is SetupException or IOException or UnauthorizedAccessException)
		{
			TaskDialog.ShowDialog(new TaskDialogPage { Caption = "LearnLock", Heading = "Afinstallationen fejlede", Text = ex.Message, Icon = TaskDialogIcon.Error });
			return 1;
		}
	}

	/// <summary>Draws every page of the installer to DIR, so its look can be checked without clicking through it.</summary>
	public static int Shots(string dir)
	{
		ApplicationConfiguration.Initialize();
		Directory.CreateDirectory(dir);
		using var form = new SetupForm();
		form.Show();
		for (int page = 0; page < form.PageCount; page++)
		{
			form.ShowPage(page);
			form.Refresh();
			Application.DoEvents();
			using var picture = new Bitmap(form.Width, form.Height);
			form.DrawToBitmap(picture, new Rectangle(Point.Empty, form.Size));
			picture.Save(Path.Combine(dir, $"setup-{page + 1}.png"), System.Drawing.Imaging.ImageFormat.Png);
		}

		return 0;
	}

	private static int Elevate(HostOptions options, string mode)
	{
		if (options.Silent)
		{
			WriteLog(options, "Run as administrator.");
			return 5;
		}

		// Starts the same file again with administrator rights; the parent sees Windows' own prompt.
		WindowsSetup.RelaunchElevated(mode);
		return 0;
	}

	private static int Unattended(HostOptions options, Action<Action<string>> work)
	{
		try
		{
			work(line => WriteLog(options, line));
			return 0;
		}
		catch (Exception ex) when (ex is SetupException or IOException or UnauthorizedAccessException)
		{
			WriteLog(options, "FAILED: " + ex.Message);
			return 1;
		}
	}

	private static SetupChoices ChoicesFrom(HostOptions options)
	{
		List<LocalAccount> accounts = WindowsSetup.LocalAccounts();
		AppConfig? current = WindowsSetup.CurrentConfig();
		var choices = new SetupChoices
		{
			NewPin = options.Pin,
			Language = options.Language ?? current?.Language ?? "en",
			Frequency = options.Frequency ?? current?.Frequency ?? Frequencies.EveryLogon,
			DisableTaskManager = options.DisableTaskManager,
			ResetContent = options.ResetContent,
			RelaunchMinutes = options.RelaunchMinutes,
		};
		foreach (string name in options.Users)
		{
			LocalAccount account = accounts.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
				?? throw new SetupException($"Kontoen '{name}' findes ikke. Konti: {string.Join(", ", accounts.Select(a => a.Name))}");
			choices.Children.Add(account);
		}

		return choices;
	}

	private static void WriteLog(HostOptions options, string line)
	{
		string path = options.LogPath ?? Path.Combine(Path.GetTempPath(), "LearnLock-setup.log");
		try
		{
			File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss} {line}{Environment.NewLine}");
		}
		catch (IOException)
		{
		}
	}
}
