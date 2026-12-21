using System.Diagnostics;
using LearnLock.Core;

namespace LearnLock;

/// <summary>
/// The installation guide: welcome, the children's accounts, PIN and settings, installing, done.
/// All pages are built up front (so Windows scales them for the screen) and shown one at a time.
/// </summary>
internal sealed class SetupForm : Form
{
	private const int TextWidth = 560;
	private static readonly Font BodyFont = new("Segoe UI", 10f);
	private static readonly Font HeadingFont = new("Segoe UI Semibold", 15f);

	private readonly SetupHeader _heading = new() { Dock = DockStyle.Top, Height = 76, Font = HeadingFont };
	private readonly Panel _body = new() { Dock = DockStyle.Fill, Padding = new Padding(24, 8, 24, 8) };
	private readonly Button _back = new() { Text = "< Tilbage", AutoSize = true, MinimumSize = new Size(96, 30) };
	private readonly Button _next = new() { Text = "Næste >", AutoSize = true, MinimumSize = new Size(96, 30) };
	private readonly Button _cancel = new() { Text = "Annuller", AutoSize = true, MinimumSize = new Size(96, 30) };
	private readonly List<(string Heading, Control Page)> _pages = new();
	private int _page;

	private readonly InstallRecord? _record = WindowsSetup.ReadRecord();
	private readonly AppConfig? _config = WindowsSetup.CurrentConfig();
	private readonly bool _pinExists = WindowsSetup.PinAlreadySet();

	private readonly CheckedListBox _children = new() { CheckOnClick = true, Width = TextWidth, Height = 150, IntegralHeight = false };
	private readonly Label _adminWarning = new() { AutoSize = true, MaximumSize = new Size(TextWidth, 0), ForeColor = Color.FromArgb(176, 64, 0) };
	private List<LocalAccount> _accounts = new();

	private readonly CheckBox _changePin = new() { Text = "Skift forælder-PIN", AutoSize = true };
	private readonly TextBox _pin1 = PinBox();
	private readonly TextBox _pin2 = PinBox();
	private readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
	private readonly RadioButton _everyLogon = new() { Text = "Ved hvert login", AutoSize = true, Checked = true };
	private readonly RadioButton _oncePerDay = new() { Text = "Én gang om dagen (indtil lektionen er klaret)", AutoSize = true };
	private readonly CheckBox _taskManager = new() { Text = "Slå Jobliste (Task Manager) fra på børnenes konti", AutoSize = true };

	private readonly CheckBox _resetContent = new() { Text = "Erstat mine rettede videoer og spørgsmål med de nyeste", AutoSize = true };

	private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Width = TextWidth, Height = 210, BackColor = SystemColors.Window };
	private readonly ProgressBar _progress = new() { Style = ProgressBarStyle.Marquee, Width = TextWidth, Height = 14 };
	private readonly Label _doneText = new() { AutoSize = true, MaximumSize = new Size(TextWidth, 0) };
	private bool _installed;

	public SetupForm()
	{
		AutoScaleDimensions = new SizeF(96F, 96F);
		AutoScaleMode = AutoScaleMode.Dpi;
		Text = "LearnLock - installation";
		Font = BodyFont;
		BackColor = Color.White;
		FormBorderStyle = FormBorderStyle.FixedDialog;
		MaximizeBox = false;
		StartPosition = FormStartPosition.CenterScreen;
		ClientSize = new Size(640, 540);
		try
		{
			Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
		}
		catch (ArgumentException)
		{
		}

		_pages.Add(("Velkommen til LearnLock", WelcomePage()));
		_pages.Add(("Hvilke konti er børnenes?", ChildrenPage()));
		_pages.Add(("Forælder-PIN og indstillinger", SettingsPage()));
		_pages.Add(("Installerer...", InstallingPage()));
		_pages.Add(("LearnLock er installeret", DonePage()));

		var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(12, 10, 12, 12) };
		buttons.Controls.AddRange(new Control[] { _cancel, _next, _back });
		var line = new Label { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(228, 216, 255) };
		foreach ((_, Control page) in _pages)
		{
			page.Visible = false;
			_body.Controls.Add(page);
		}

		Controls.Add(_body);
		Controls.Add(line);
		Controls.Add(buttons);
		Controls.Add(_heading);

		_back.Click += (_, _) => ShowPage(_page - 1);
		_next.Click += (_, _) => Next();
		_cancel.Click += (_, _) => Close();
		AcceptButton = _next;
		_next.FlatStyle = FlatStyle.Flat;
		_next.FlatAppearance.BorderSize = 0;
		_next.BackColor = Color.FromArgb(96, 0, 224);
		_next.FlatAppearance.MouseOverBackColor = Color.FromArgb(64, 0, 192);
		_next.ForeColor = Color.White;
		foreach (Button other in new[] { _back, _cancel })
		{
			other.FlatStyle = FlatStyle.Flat;
			other.FlatAppearance.BorderColor = Color.FromArgb(181, 146, 255);
			other.ForeColor = Color.FromArgb(0, 0, 81);
		}

		ShowPage(0);
	}

	private static TextBox PinBox()
	{
		var box = new TextBox { UseSystemPasswordChar = true, MaxLength = PinHasher.MaxLength, Width = 140 };
		box.KeyPress += (_, e) => e.Handled = !char.IsControl(e.KeyChar) && e.KeyChar is not (>= '0' and <= '9');
		return box;
	}

	private static Label Para(string text, Font? font = null) =>
		new() { Text = text, AutoSize = true, MaximumSize = new Size(TextWidth, 0), Margin = new Padding(0, 0, 0, 10), Font = font ?? BodyFont };

	private static FlowLayoutPanel Column() =>
		new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };

	private static LinkLabel Link(string text, string target)
	{
		var link = new LinkLabel { Text = text, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
		link.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
		return link;
	}

	// ---------- pages ----------

	private Control WelcomePage()
	{
		FlowLayoutPanel page = Column();
		page.Controls.Add(Para("Når et barn logger ind på Windows, skal det først se en kort læringsvideo og svare på 10 spørgsmål. Med 7 rigtige kan computeren bruges."));
		page.Controls.Add(Para("Emner: kunstig intelligens (AI), rummet og planeter, kroppen og sundhed. Hvert emne har 6 eller 7 videoer på engelsk med undertekster."));
		page.Controls.Add(Para("Du skal bruge: børnenes egne Windows-konti (standardkonti, ikke administrator) og en PIN-kode, som kun de voksne kender."));
		if (_record is not null)
		{
			page.Controls.Add(Para($"LearnLock {_record.Version} er allerede installeret. Her kan du opdatere den og ændre børn, PIN og indstillinger.", new Font(BodyFont, FontStyle.Bold)));
		}

		string? webView = Program.WebView2Version();
		if (webView is null)
		{
			page.Controls.Add(Para("Microsoft Edge WebView2 Runtime mangler. Den skal bruges til at vise videoen. Hent og installer den, og start så installationen igen:", new Font(BodyFont, FontStyle.Bold)));
			page.Controls.Add(Link("Hent WebView2 Runtime fra Microsoft", "https://go.microsoft.com/fwlink/p/?LinkId=2124703"));
		}
		else
		{
			page.Controls.Add(Para($"WebView2 Runtime er installeret ({webView})."));
		}

		return page;
	}

	private Control ChildrenPage()
	{
		FlowLayoutPanel page = Column();
		page.Controls.Add(Para("Sæt flueben ved de konti, der skal se en lektion, når de logger ind. Din egen konto vises ikke."));
		page.Controls.Add(_children);
		page.Controls.Add(_adminWarning);
		var row = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 6, 0, 0) };
		var refresh = new Button { Text = "Opdater listen", AutoSize = true };
		refresh.Click += (_, _) => LoadAccounts();
		row.Controls.Add(refresh);
		row.Controls.Add(Link("Mangler et barn? Opret en konto i Windows' indstillinger", "ms-settings:otherusers"));
		page.Controls.Add(row);
		_children.ItemCheck += (_, _) => BeginInvoke(UpdateAdminWarning);
		LoadAccounts();
		return page;
	}

	private void LoadAccounts()
	{
		var wasChecked = new HashSet<string>(CheckedChildren().Select(c => c.Sid), StringComparer.OrdinalIgnoreCase);
		if (wasChecked.Count == 0 && _record is not null)
		{
			wasChecked.UnionWith(_record.Users.Select(u => u.Sid));
		}

		_accounts = SetupPlanner.Offerable(WindowsSetup.LocalAccounts(), WindowsSetup.CurrentUserSid);
		_children.Items.Clear();
		foreach (LocalAccount account in _accounts)
		{
			_children.Items.Add(account.IsAdmin ? $"{account.Name}  (administrator)" : account.Name, wasChecked.Contains(account.Sid));
		}

		UpdateAdminWarning();
	}

	private List<LocalAccount> CheckedChildren() =>
		_children.CheckedIndices.Cast<int>().Where(i => i < _accounts.Count).Select(i => _accounts[i]).ToList();

	private void UpdateAdminWarning()
	{
		List<string> admins = CheckedChildren().Where(c => c.IsAdmin).Select(c => c.Name).ToList();
		_adminWarning.Text = admins.Count == 0 ? "" :
			$"{string.Join(", ", admins)} er administrator og kan slå LearnLock fra. Gør kontoen til en standardkonto i Indstillinger > Konti > Andre brugere.";
	}

	private Control SettingsPage()
	{
		FlowLayoutPanel page = Column();
		page.Controls.Add(Para("Forælder-PIN (4 til 8 cifre). På låseskærmen åbner Ctrl+Alt+G et felt til PIN-koden; der er ingen synlig knap.", new Font(BodyFont, FontStyle.Bold)));
		if (_pinExists)
		{
			page.Controls.Add(_changePin);
			_changePin.CheckedChanged += (_, _) => _pin1.Enabled = _pin2.Enabled = _changePin.Checked;
			_pin1.Enabled = _pin2.Enabled = false;
		}

		var pins = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 0, 0, 12) };
		pins.Controls.Add(new Label { Text = "PIN:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
		pins.Controls.Add(_pin1, 1, 0);
		pins.Controls.Add(new Label { Text = "Gentag PIN:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
		pins.Controls.Add(_pin2, 1, 1);
		page.Controls.Add(pins);

		page.Controls.Add(Para("Sprog på knapper og beskeder (spørgsmål og videoer er på engelsk):"));
		_language.Items.AddRange(new object[] { "Engelsk", "Dansk" });
		_language.SelectedIndex = _config?.Language == "da" ? 1 : 0;
		_language.Margin = new Padding(0, 0, 0, 12);
		page.Controls.Add(_language);

		page.Controls.Add(Para("Hvornår skal lektionen vises?", new Font(BodyFont, FontStyle.Regular)));
		_oncePerDay.Checked = _config?.Frequency == Frequencies.OncePerDay;
		_everyLogon.Checked = !_oncePerDay.Checked;
		page.Controls.Add(_everyLogon);
		_oncePerDay.Margin = new Padding(3, 3, 3, 12);
		page.Controls.Add(_oncePerDay);

		_taskManager.Checked = _record?.Users.Any(u => u.TaskManagerDisabled) ?? false;
		page.Controls.Add(_taskManager);
		page.Controls.Add(Para("Lukkes LearnLock fra Jobliste, starter den igen inden for et minut. Slå Jobliste fra, hvis den heller ikke skal kunne lukkes kortvarigt."));
		if (WindowsSetup.ContentIsEdited())
		{
			page.Controls.Add(_resetContent);
		}

		return page;
	}

	private Control InstallingPage()
	{
		FlowLayoutPanel page = Column();
		page.Controls.Add(_progress);
		_log.Margin = new Padding(0, 12, 0, 0);
		page.Controls.Add(_log);
		return page;
	}

	private Control DonePage()
	{
		FlowLayoutPanel page = Column();
		page.Controls.Add(_doneText);
		var demo = new Button { Text = "Prøv låsen nu (demo, intet gemmes)", AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
		demo.Click += (_, _) => Process.Start(new ProcessStartInfo(InstallLocation.ExePath, "--demo") { UseShellExecute = false });
		page.Controls.Add(demo);
		return page;
	}

	// ---------- navigation ----------

	internal int PageCount => _pages.Count;

	internal void ShowPage(int index)
	{
		_page = Math.Clamp(index, 0, _pages.Count - 1);
		for (int i = 0; i < _pages.Count; i++)
		{
			_pages[i].Page.Visible = i == _page;
		}

		_heading.Text = _pages[_page].Heading;
		_back.Visible = _page is 1 or 2;
		_next.Visible = _page != 3;
		_next.Text = _page switch { 2 => "Installer", 4 => "Luk", _ => "Næste >" };
		_cancel.Visible = _page < 3;
		ActiveControl = _next.Visible ? _next : null; // Enter goes on, and Annuller is never the highlighted button
	}

	private void Next()
	{
		switch (_page)
		{
			case 1 when CheckedChildren().Count == 0:
				MessageBox.Show(this, "Vælg mindst én konto.", "LearnLock", MessageBoxButtons.OK, MessageBoxIcon.Information);
				return;
			case 2:
				StartInstall();
				return;
			case 4:
				Close();
				return;
			default:
				ShowPage(_page + 1);
				return;
		}
	}

	private void StartInstall()
	{
		bool typingPin = !_pinExists || _changePin.Checked;
		if (typingPin && _pin1.Text != _pin2.Text)
		{
			MessageBox.Show(this, "De to PIN-koder er ikke ens.", "LearnLock", MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}

		var choices = new SetupChoices
		{
			Children = CheckedChildren(),
			NewPin = typingPin ? _pin1.Text : null,
			Language = _language.SelectedIndex == 1 ? "da" : "en",
			Frequency = _oncePerDay.Checked ? Frequencies.OncePerDay : Frequencies.EveryLogon,
			DisableTaskManager = _taskManager.Checked,
			ResetContent = _resetContent.Checked,
		};
		List<string> errors = SetupPlanner.Validate(choices, _pinExists);
		if (errors.Count > 0)
		{
			MessageBox.Show(this, string.Join(Environment.NewLine, errors), "LearnLock", MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}

		ShowPage(3);
		void Say(string line) => BeginInvoke(() => _log.AppendText(line + Environment.NewLine));
		Task.Run(() =>
		{
			try
			{
				WindowsSetup.Install(choices, Say);
				BeginInvoke(() => Finished(choices));
			}
			catch (Exception ex) when (ex is SetupException or IOException or UnauthorizedAccessException)
			{
				BeginInvoke(() => Failed(ex.Message));
			}
		});
	}

	private void Finished(SetupChoices choices)
	{
		_installed = true;
		_doneText.Text =
			$"LearnLock starter næste gang {string.Join(" og ", choices.Children.Select(c => c.Name))} logger ind.{Environment.NewLine}{Environment.NewLine}" +
			$"Voksen-genvej på låseskærmen: Ctrl+Alt+G åbner feltet til forælder-PIN.{Environment.NewLine}{Environment.NewLine}" +
			$"Vil du ændre noget senere, så kør LearnLock-Setup.exe igen, eller vælg LearnLock under Indstillinger > Apps. Der kan den også afinstalleres.{Environment.NewLine}{Environment.NewLine}" +
			$"Videoer og spørgsmål kan rettes i {InstallLocation.ContentFile} (som administrator).";
		ShowPage(4);
	}

	private void Failed(string message)
	{
		_progress.Style = ProgressBarStyle.Continuous;
		_log.AppendText(Environment.NewLine + "FEJL: " + message + Environment.NewLine);
		_cancel.Text = "Luk";
		_cancel.Visible = true;
		MessageBox.Show(this, message, "Installationen fejlede", MessageBoxButtons.OK, MessageBoxIcon.Error);
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		// Closing in the middle of installing would leave half an installation.
		if (_page == 3 && !_installed && !_cancel.Visible)
		{
			e.Cancel = true;
		}

		base.OnFormClosing(e);
	}
}

/// <summary>The navy strip at the top: the icon and the page's heading, drawn at the screen's own scaling.</summary>
internal sealed class SetupHeader : Panel
{
	private readonly Icon? _icon;

	public SetupHeader()
	{
		SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
		BackColor = Color.FromArgb(0, 0, 81);
		ForeColor = Color.White;

		// The largest frame of our own icon file, scaled down smoothly: sharp from 100 % to 400 % scaling.
		using Stream? stream = typeof(SetupHeader).Assembly.GetManifestResourceStream("payload/icon.ico");
		_icon = stream is null ? null : new Icon(stream, 256, 256);
	}

	protected override void OnTextChanged(EventArgs e)
	{
		base.OnTextChanged(e);
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		int margin = Height / 4;
		int side = Height - (2 * margin);
		int textLeft = margin;
		if (_icon is not null)
		{
			e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
			e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
			using Bitmap bitmap = _icon.ToBitmap();
			e.Graphics.DrawImage(bitmap, new Rectangle(margin, margin, side, side));
			textLeft += side + (margin / 2);
		}

		var area = new Rectangle(textLeft, 0, Width - textLeft - margin, Height);
		TextRenderer.DrawText(e.Graphics, Text, Font, area, ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_icon?.Dispose();
		}

		base.Dispose(disposing);
	}
}
