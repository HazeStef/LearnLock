using System.Text.Json.Nodes;
using LearnLock.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace LearnLock;

/// <summary>
/// The full-screen window. It shows web/index.html in WebView2 and passes the page's messages to the
/// LockController; it only closes once the controller says so (quiz passed or parent PIN).
/// </summary>
internal sealed class LockForm : Form
{
	// A made-up host name (.example is reserved, RFC 2606) mapped to the web folder, so the page has a real
	// https origin: YouTube will not play an embedded video for a page without one.
	private const string Host = "learnlock.example";
	private const string Origin = "https://" + Host + "/";
	private static readonly Color Background = Color.FromArgb(0, 0, 81);

	private readonly LockController _controller;
	private readonly LessonContent? _content;
	private readonly HostPaths _paths;
	private readonly HostOptions _options;
	private readonly FileLog _log;
	private readonly WebView2 _web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Background };
	private readonly List<Form> _blockers = new();
	private readonly System.Windows.Forms.Timer _guard = new() { Interval = 1000 };
	private KeyboardBlocker? _keys;
	private TextBox? _fallbackPin;
	private bool _closingAllowed;
	private readonly System.Windows.Forms.Timer _selfTestTimeout = new() { Interval = 15 * 60 * 1000 };
	private readonly List<CoreWebView2Frame> _frames = new();
	private int _selfTestTopics = -1;
	private bool _selfTestLayoutOk;

	/// <summary>Self-test: 0 page and all videos fine, 1 the page failed, 2 the page is fine but a video did not play.</summary>
	public int ExitCode { get; private set; }

	private bool SelfTest => _options.Mode == HostMode.SelfTest;

	public LockForm(LockController controller, LessonContent? content, HostPaths paths, HostOptions options, FileLog log)
	{
		_controller = controller;
		_content = content;
		_paths = paths;
		_options = options;
		_log = log;

		Text = options.Mode switch
		{
			HostMode.Demo => "LearnLock (demo: intet gemmes, luk vinduet for at stoppe)",
			HostMode.SelfTest => "LearnLock (self-test)",
			_ => "LearnLock",
		};
		BackColor = Background;
		if (options.Windowed)
		{
			StartPosition = FormStartPosition.CenterScreen;
			Size = new Size(1280, 800);
		}
		else
		{
			FormBorderStyle = FormBorderStyle.None;
			StartPosition = FormStartPosition.Manual;
			ShowInTaskbar = false;
			TopMost = true;
			Bounds = Screen.PrimaryScreen!.Bounds;
		}

		Controls.Add(_web);
		_controller.UnlockRequested += () => BeginInvoke(Unlock);
	}

	protected override async void OnLoad(EventArgs e)
	{
		base.OnLoad(e);

		// In --demo only the parent shortcut is caught; the other shortcuts keep working.
		_keys = new KeyboardBlocker(!_options.Windowed, () => WindowOrder.IsForeground(OurWindows()), () => BeginInvoke(OpenParentPin));
		if (!_keys.Installed)
		{
			_log.Write("The keyboard filter could not be installed.");
		}

		if (SelfTest)
		{
			_selfTestTimeout.Tick += (_, _) => FinishSelfTest(null, "timeout: the page did not finish within 15 minutes");
			_selfTestTimeout.Start();
		}

		if (!_options.Windowed)
		{
			CoverOtherScreens();
			_guard.Tick += (_, _) => KeepOnTop();
			_guard.Start();
			SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
		}

		try
		{
			await StartBrowserAsync();
		}
		catch (Exception ex)
		{
			_log.Write("WebView2 could not start: " + ex);
			if (SelfTest)
			{
				FinishSelfTest(null, "WebView2 could not start: " + ex.Message);
				return;
			}

			ShowFallback();
		}
	}

	private async Task StartBrowserAsync()
	{
		// Autoplay without a click: the child already chose the topic, the video should simply start.
		var environment = await CoreWebView2Environment.CreateAsync(null, _paths.WebViewDataDir,
			new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required"));
		await _web.EnsureCoreWebView2Async(environment);
		CoreWebView2 core = _web.CoreWebView2;

		bool devTools = _options.Windowed && _options.DevTools;
		core.Settings.AreDevToolsEnabled = devTools;
		core.Settings.AreBrowserAcceleratorKeysEnabled = devTools;
		core.Settings.AreDefaultContextMenusEnabled = false;
		core.Settings.IsStatusBarEnabled = false;
		core.Settings.IsZoomControlEnabled = false;
		core.Settings.IsPasswordAutosaveEnabled = false;
		core.Settings.IsGeneralAutofillEnabled = false;

		core.SetVirtualHostNameToFolderMapping(Host, _paths.WebDir, CoreWebView2HostResourceAccessKind.Allow);

		// Nothing may leave the lesson page: no new windows (YouTube's logo and title open one), and the
		// page itself never navigates anywhere else. The video iframe may load what YouTube needs.
		core.NewWindowRequested += (_, args) => args.Handled = true;
		core.NavigationStarting += (_, args) =>
		{
			if (!args.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase))
			{
				args.Cancel = true;
				_log.Write("Blocked a page navigation to " + args.Uri);
			}
		};
		core.FrameNavigationStarting += (_, args) =>
		{
			if (!args.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !args.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
			{
				args.Cancel = true;
				_log.Write("Blocked a frame navigation to " + args.Uri);
			}
		};
		core.DownloadStarting += (_, args) => args.Cancel = true;
		core.FrameCreated += (_, args) =>
		{
			// Kept so the text YouTube shows in its frame (why a video will not play) can be logged.
			CoreWebView2Frame frame = args.Frame;
			_frames.Add(frame);
			frame.Destroyed += (_, _) => _frames.Remove(frame);
		};
		core.WebMessageReceived += OnWebMessage;
		core.ProcessFailed += OnProcessFailed;
		core.Navigate(Origin + (SelfTest ? "index.html?selftest=1" : "index.html"));
	}

	private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
	{
		if (!args.Source.StartsWith(Origin, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}

		JsonObject? peek = JsonNode.Parse(args.WebMessageAsJson) as JsonObject;
		string? type = (string?)peek?["type"];
		if (SelfTest && type?.StartsWith("selftest", StringComparison.Ordinal) == true)
		{
			HandleSelfTest(peek!);
			return;
		}

		if (type == "logPlayerText")
		{
			LogPlayerText(peek!["code"]?.ToString() ?? "");
			return;
		}

		string? reply = _controller.Handle(args.WebMessageAsJson);
		if (reply is not null && _web.CoreWebView2 is not null)
		{
			_web.CoreWebView2.PostWebMessageAsJson(reply);
		}
	}

	/// <summary>
	/// --selftest DIR (run by the CI on a real Windows machine): the page must show every topic, and every
	/// video must start playing in this WebView2 with this origin. Screenshots and report.json go to DIR.
	/// </summary>
	private async void HandleSelfTest(JsonObject message)
	{
		string dir = _options.ReportPath!;
		Directory.CreateDirectory(dir);
		switch ((string?)message["type"])
		{
			case "selftestReady":
				_selfTestTopics = message["topics"]?.GetValue<int>() ?? 0;
				_selfTestLayoutOk = message["layoutOk"]?.GetValue<bool>() ?? false;
				await CaptureAsync(Path.Combine(dir, "topics.png"));
				var videos = new JsonArray();
				foreach (Video video in _content?.Topics.SelectMany(t => t.Videos) ?? Enumerable.Empty<Video>())
				{
					videos.Add(new JsonObject { ["id"] = video.Id, ["youtubeId"] = video.YoutubeId, ["title"] = video.Title, ["channel"] = video.Channel, ["seconds"] = video.Seconds });
				}

				// Controls that any player can embed: if these fail too, the machine or the player setup is the cause, not our videos.
				videos.Add(new JsonObject { ["id"] = "control-api-sample", ["youtubeId"] = "M7lc1UVf-VE", ["title"] = "YouTube IFrame API sample", ["channel"] = "YouTube Developers", ["seconds"] = 0, ["control"] = true });
				videos.Add(new JsonObject { ["id"] = "control-popular", ["youtubeId"] = "dQw4w9WgXcQ", ["title"] = "Popular music video", ["channel"] = "control", ["seconds"] = 0, ["control"] = true });

				_web.CoreWebView2?.PostWebMessageAsJson(new JsonObject { ["type"] = "selftestVideos", ["videos"] = videos }.ToJsonString());
				break;
			case "selftestShot":
				string name = new string(((string?)message["name"] ?? "shot").Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
				await CaptureAsync(Path.Combine(dir, name + ".png"));
				_web.CoreWebView2?.PostWebMessageAsJson("{\"type\":\"selftestShotDone\"}");
				break;
			case "selftestFrameText":
				var texts = new JsonArray((await FrameTextsAsync()).Select(t => (JsonNode?)JsonValue.Create(t)).ToArray());
				_web.CoreWebView2?.PostWebMessageAsJson(new JsonObject { ["type"] = "selftestFrameTextDone", ["texts"] = texts }.ToJsonString());
				break;
			case "selftestDone":
				FinishSelfTest(message["results"] as JsonArray, null);
				break;
		}
	}

	/// <summary>The visible text of each frame (the YouTube player), e.g. "Video unavailable" and why.</summary>
	private async Task<List<string>> FrameTextsAsync()
	{
		var texts = new List<string>();
		foreach (CoreWebView2Frame frame in _frames.ToList())
		{
			try
			{
				string json = await frame.ExecuteScriptAsync("document.body ? document.body.innerText.replace(/\\s+/g, ' ').trim().slice(0, 400) : ''");
				string text = JsonNode.Parse(json)?.GetValue<string>() ?? "";
				texts.Add(text.Length > 0 ? text : $"(no text in frame '{frame.Name}')");
			}
			catch (Exception ex)
			{
				texts.Add($"(could not read frame: {ex.GetType().Name})");
			}
		}

		return texts;
	}

	private async void LogPlayerText(string code)
	{
		List<string> texts = await FrameTextsAsync();
		_log.Write($"YouTube player error {code}: {string.Join(" | ", texts)}");
	}

	private async Task CaptureAsync(string path)
	{
		if (_web.CoreWebView2 is null)
		{
			return;
		}

		using FileStream file = File.Create(path);
		await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
	}

	private void FinishSelfTest(JsonArray? results, string? error)
	{
		if (_closingAllowed)
		{
			return;
		}

		_selfTestTimeout.Stop();
		results ??= new JsonArray();
		bool pageOk = error is null && _selfTestLayoutOk && _content is not null && _selfTestTopics == _content.Topics.Count;
		List<JsonNode?> lessons = results.Where(r => r?["control"]?.GetValue<bool>() != true).ToList();
		bool videosOk = lessons.Count > 0 && lessons.All(r => r?["ok"]?.GetValue<bool>() == true);
		var report = new JsonObject
		{
			["version"] = Payload.Version,
			["webview2"] = Program.WebView2Version(),
			["topicsShown"] = _selfTestTopics,
			["layoutOk"] = _selfTestLayoutOk,
			["pageOk"] = pageOk,
			["videosOk"] = videosOk,
			["error"] = error,
			["videos"] = results.DeepClone(),
		};
		Directory.CreateDirectory(_options.ReportPath!);
		File.WriteAllText(Path.Combine(_options.ReportPath!, "report.json"), report.ToJsonString(Json.Options));
		ExitCode = !pageOk ? 1 : videosOk ? 0 : 2;
		_closingAllowed = true;
		Close();
	}

	private IEnumerable<IntPtr> OurWindows() => _blockers.Select(b => b.Handle).Prepend(Handle);

	/// <summary>Ctrl+Alt+G: the hidden way for a parent to reach the PIN box (there is no visible button).</summary>
	private void OpenParentPin()
	{
		if (_closingAllowed)
		{
			return;
		}

		Activate();
		if (_fallbackPin is not null)
		{
			_fallbackPin.Focus();
		}
		else
		{
			_web.CoreWebView2?.PostWebMessageAsJson("{\"type\":\"openPin\"}");
		}
	}

	private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs args)
	{
		_log.Write($"WebView2 process failed: {args.ProcessFailedKind} ({args.Reason}).");
		if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
		{
			BeginInvoke(ShowFallback);
		}
		else if (args.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
		{
			BeginInvoke(() => _web.CoreWebView2?.Navigate(Origin + "index.html"));
		}
	}

	private async void Unlock()
	{
		_closingAllowed = true;
		_guard.Stop();
		_keys?.Dispose();
		_keys = null;
		await Task.Delay(900); // the page shows "Have fun!" meanwhile
		Close();
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		// Alt+F4 and the like. Signing out, shutting down and Task Manager are always allowed by Windows.
		if (!_closingAllowed && !_options.Windowed && e.CloseReason == CloseReason.UserClosing)
		{
			e.Cancel = true;
			return;
		}

		base.OnFormClosing(e);
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		_guard.Dispose();
		_keys?.Dispose();
		SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
		foreach (Form blocker in _blockers)
		{
			blocker.Dispose();
		}

		base.OnFormClosed(e);
	}

	/// <summary>Every second: stay full screen, on top and un-minimised, and cover all screens.</summary>
	private void KeepOnTop()
	{
		if (_closingAllowed)
		{
			return;
		}

		if (WindowState != FormWindowState.Normal)
		{
			WindowState = FormWindowState.Normal;
		}

		Rectangle primary = Screen.PrimaryScreen!.Bounds;
		if (Bounds != primary)
		{
			Bounds = primary;
		}

		foreach (Form blocker in _blockers)
		{
			WindowOrder.Raise(blocker.Handle);
		}

		WindowOrder.Raise(Handle);
		if (ActiveForm is null)
		{
			Activate();
		}
	}

	private void OnDisplaySettingsChanged(object? sender, EventArgs e) => BeginInvoke(CoverOtherScreens);

	/// <summary>A plain cover on every other screen, so the lesson is the only thing to look at.</summary>
	private void CoverOtherScreens()
	{
		foreach (Form old in _blockers)
		{
			old.Dispose();
		}

		_blockers.Clear();
		string text = _controller.Language == "da" ? "Gør dagens lektion færdig på hovedskærmen" : "Finish today's lesson on the main screen";
		foreach (Screen screen in Screen.AllScreens.Where(s => !s.Primary))
		{
			var blocker = new Form
			{
				FormBorderStyle = FormBorderStyle.None,
				StartPosition = FormStartPosition.Manual,
				ShowInTaskbar = false,
				TopMost = true,
				BackColor = Background,
				AutoScaleMode = AutoScaleMode.None,
				Bounds = screen.Bounds,
			};
			var label = new Label
			{
				Dock = DockStyle.Fill,
				Text = text,
				ForeColor = Color.White,
				TextAlign = ContentAlignment.MiddleCenter,
				Font = new Font("Segoe UI", 28f),
			};
			label.Click += (_, _) => Activate();
			blocker.Controls.Add(label);
			Rectangle bounds = screen.Bounds;
			blocker.Shown += (_, _) => blocker.Bounds = bounds;
			blocker.FormClosing += (_, args) => args.Cancel = !_closingAllowed && args.CloseReason == CloseReason.UserClosing;
			blocker.Show(this);
			_blockers.Add(blocker);
		}
	}

	/// <summary>
	/// Shown if WebView2 cannot run (missing or crashed). Without a parent PIN the lock steps aside rather
	/// than locking anyone out; with one, a parent can unlock here.
	/// </summary>
	private void ShowFallback()
	{
		if (!_controller.PinConfigured)
		{
			_log.Write("No parent PIN either: closing instead of locking.");
			_closingAllowed = true;
			Close();
			return;
		}

		bool danish = _controller.Language == "da";
		Controls.Clear();
		var title = new Label
		{
			Text = danish ? "LearnLock kunne ikke starte videoen.\nBed en voksen om at låse op." : "LearnLock could not start the video player.\nPlease ask a parent to unlock.",
			ForeColor = Color.White,
			Font = new Font("Segoe UI", 22f),
			AutoSize = true,
			TextAlign = ContentAlignment.MiddleCenter,
		};
		var pin = new TextBox { UseSystemPasswordChar = true, MaxLength = PinHasher.MaxLength, Font = new Font("Segoe UI", 22f), Width = 240 };
		_fallbackPin = pin;
		var ok = new Button { Text = danish ? "Lås op" : "Unlock", Font = new Font("Segoe UI", 16f), AutoSize = true, BackColor = Color.White };
		var message = new Label { ForeColor = Color.FromArgb(181, 146, 255), Font = new Font("Segoe UI", 14f), AutoSize = true };
		ok.Click += (_, _) =>
		{
			string? reply = _controller.Handle(new JsonObject { ["type"] = "pin", ["pin"] = pin.Text }.ToJsonString());
			pin.Clear();
			JsonNode? result = reply is null ? null : JsonNode.Parse(reply);
			int wait = result?["wait"]?.GetValue<int>() ?? 0;
			if (result?["ok"]?.GetValue<bool>() != true)
			{
				message.Text = wait > 0
					? (danish ? $"For mange forsøg. Vent {wait} sekunder." : $"Too many tries. Wait {wait} seconds.")
					: (danish ? "Forkert PIN." : "Wrong PIN.");
			}
		};
		AcceptButton = ok;

		var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Background };
		layout.Controls.AddRange(new Control[] { title, pin, ok, message });
		foreach (Control control in layout.Controls)
		{
			control.Margin = new Padding(0, 0, 0, 16);
		}

		Controls.Add(layout);
		void Center() => layout.Location = new Point((ClientSize.Width - layout.Width) / 2, (ClientSize.Height - layout.Height) / 2);
		Resize += (_, _) => Center();
		Center();
		pin.Focus();
	}
}
