using CueScript;

namespace CueScript.App;

internal sealed partial class MainForm : Form
{
    private static readonly Color CurrentColor = Color.FromArgb(186, 232, 186);
    private static readonly Color AltCurrentColor = Color.FromArgb(168, 214, 236);
    private static readonly Color VisitedColor = Color.FromArgb(220, 220, 220);
    private static readonly Color IdleColor = Color.White;
    private static readonly Color CurrentText = Color.FromArgb(20, 50, 20);
    private static readonly Color IdleText = Color.FromArgb(30, 30, 30);
    private const int AltCellWidth = 92;
    private const int AltCellPadding = 8;

    private readonly ServiceSession _session = new();
    private readonly PowerShellScriptRunner _runner = new();
    private readonly ObsClient _obs = new();
    private readonly System.Windows.Forms.Timer _tickTimer;
    private readonly string _applicationDirectory;

    private AppConfig _config = AppConfig.CreateDefault();
    private bool _syncingSelection;
    private bool _syncingAutoAdvance;
    private int? _lastAutoIndex;
    private string? _reloadPath;
    private string? _reloadPaste;
    private string? _reloadWebUrl;

    private readonly Font _bookendFont;
    private readonly Font _cardFont;
    private readonly Font _cardBookendFont;
    private readonly Font _badgeFont;
    private readonly TitleBar _titleBar;
    private readonly NavRail _nav;
    private readonly Panel _servicePage;
    private readonly Panel _logPage;
    private readonly BulletinView _bulletinView;
    private readonly BoardView _boardView;
    private RecordingRenamer? _renamer;
    private RecordingWarningBanner _recordingBanner = null!;
    private readonly HashSet<ServiceLine> _running = new();
    private readonly System.Windows.Forms.Timer _animTimer;
    private NavPage _page = NavPage.Service;
    private Rectangle _normalBounds;
    private readonly Label _titleLabel;
    private readonly Label _sourceLabel;
    private readonly NumericUpDown _delayBox;
    private readonly CheckBox _autoAdvanceBox;
    private readonly ToolTip _headerTip = new()
    {
        ShowAlways = true,
        AutoPopDelay = 20000,
        InitialDelay = 400
    };
    private readonly BufferedListBox _lineList;
    private readonly TextBox _logBox;
    private readonly StatusStrip _status;
    private readonly ToolStripStatusLabel _statusLabel;
    private CueList? _loadedCues;
    private bool _cueListDirty;
    private McpLoopbackHost? _mcpHost;

    public MainForm()
    {
        _applicationDirectory = AppContext.BaseDirectory;
        _config = AppConfig.LoadOrDefault(_applicationDirectory);
        CameraProfileCatalog.Active = CameraProfileCatalog.Load(
            CameraProfileCatalog.FolderFor(_config.LoadedFromPath, _applicationDirectory));
        Theme.Current = _config.IsLightTheme ? Theme.Light : Theme.Dark;

        Text = "CueScript";
        Width = 1100;
        Height = 720;
        MinimumSize = new Size(820, 560);
        FormBorderStyle = FormBorderStyle.None;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.CenterScreen;
        Font = Theme.UiFont(11F);
        _bookendFont = new Font(Font, FontStyle.Italic);
        _cardFont = Theme.UiFont(16F);
        _cardBookendFont = new Font(_cardFont, FontStyle.Italic);
        _badgeFont = Theme.UiFont(11F, FontStyle.Bold);
        KeyPreview = true;
        BackColor = Theme.Current.Background;

        _titleLabel = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = Color.FromArgb(31, 63, 96),
            Text = "Cue list",
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 8, 0)
        };

        _sourceLabel = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(91, 100, 117),
            Text = "No cue list loaded",
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 8, 0)
        };

        var delayCaption = new Label
        {
            AutoSize = true,
            Text = "Delay (seconds):",
            Tag = "muted",
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 8, 6, 0)
        };

        _delayBox = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 600,
            DecimalPlaces = 0,
            Width = 70,
            Value = AppConfig.DefaultDelaySeconds,
            Margin = new Padding(0, 4, 0, 0)
        };
        _delayBox.ValueChanged += (_, _) =>
        {
            _config.DelaySeconds = (int)_delayBox.Value;
            _session.Delay = _config.Delay;
        };

        var reloadButton = NewButton("Reload", (_, _) => _ = ReloadAsync());
        var loadFileButton = NewButton("Load file", (_, _) => LoadFromFile());
        var pasteButton = NewButton("Paste text", (_, _) => PasteText());
        var importButton = NewButton("Import page", (_, _) => _ = ImportWebPageAsync(null));
        var newButton = NewButton("New", (_, _) => NewCueList());
        var addCueButton = NewButton("Add cue", (_, _) => AddCueByHand());
        var saveButton = NewButton("Save", (_, _) => SaveCueList());
        _autoAdvanceBox = new CheckBox
        {
            Text = "Auto-advance by time",
            AutoSize = true,
            Margin = new Padding(12, 8, 4, 2),
            Checked = _config.AutoAdvanceByTime
        };
        _autoAdvanceBox.CheckedChanged += (_, _) =>
        {
            if (_syncingAutoAdvance)
            {
                return;
            }

            _config.AutoAdvanceByTime = _autoAdvanceBox.Checked;
            _lastAutoIndex = null;
        };

        var delayCluster = HeaderCluster(delayCaption, _delayBox);
        delayCluster.Margin = new Padding(8, 0, 8, 0);
        var extraButtons = HeaderCluster(reloadButton, loadFileButton, pasteButton, importButton);
        var editButtons = HeaderCluster(newButton, addCueButton, saveButton);

        // Height follows the two AutoSize rows (and DPI). Button clusters are AutoSize,
        // not Dock=Fill, so they cannot steal leftover width from the title column.
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 2,
            Padding = new Padding(12, 10, 12, 4),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(_titleLabel, 0, 0);
        header.Controls.Add(delayCluster, 1, 0);
        header.Controls.Add(extraButtons, 2, 0);
        header.Controls.Add(_sourceLabel, 0, 1);
        header.Controls.Add(editButtons, 1, 1);
        header.Controls.Add(_autoAdvanceBox, 2, 1);
        WatchEllipsis(_titleLabel);
        WatchEllipsis(_sourceLabel);

        _lineList = new BufferedListBox
        {
            Dock = DockStyle.Fill,
            DrawMode = DrawMode.OwnerDrawFixed,
            IntegralHeight = false,
            Font = _cardFont,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Current.Background
        };
        _lineList.ItemHeight = 68;
        _lineList.DrawItem += LineListOnDrawItem;
        _lineList.SelectedIndexChanged += LineListOnSelectedIndexChanged;
        _lineList.KeyDown += LineListOnKeyDown;
        _lineList.MouseDown += LineListOnMouseDown;
        _lineList.DoubleClick += (_, _) => RunNow();

        _logBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 10F),
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Current.Surface
        };

        var listHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 4) };
        listHost.Controls.Add(_lineList);
        var logHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 8) };
        var logLabel = new Label
        {
            Text = "Script log",
            Dock = DockStyle.Top,
            Height = 22,
            ForeColor = Color.FromArgb(91, 100, 117)
        };
        logHost.Controls.Add(_logBox);
        logHost.Controls.Add(logLabel);


        _statusLabel = new ToolStripStatusLabel
        {
            Spring = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "Ready"
        };
        _status = new StatusStrip { SizingGrip = false, BackColor = Theme.Current.Background };
        _status.Items.Add(_statusLabel);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 3,
            ColumnCount = 1,
            Padding = new Padding(6)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(header, 0, 0);
        root.Controls.Add(listHost, 0, 1);
        root.Controls.Add(_status, 0, 2);
        _servicePage = root;

        var logPageLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 1, Padding = new Padding(6) };
        logPageLayout.Controls.Add(logHost, 0, 0);
        _logPage = logPageLayout;
        _logPage.Visible = false;

        _bulletinView = new BulletinView { Visible = false };

        _boardView = new BoardView(() => _config.Board, DefaultBoardPath) { Visible = false };
        _boardView.ZoneRunRequested += (_, zone) =>
        {
            var result = StartBoardZone(zone);
            _boardView.SetStatus(result.Message);
            if (!result.Ok)
            {
                Log(result.Message);
            }
        };
        _boardView.BoardPathChanged += (_, path) => OnBoardPathChanged(path);

        _nav = new NavRail();
        _nav.PageChosen += (_, page) => ShowPage(page);

        _titleBar = new TitleBar(this);
        _recordingBanner = new RecordingWarningBanner();
        _recordingBanner.KeepRecording += (_, _) => OnKeepRecordingClicked();
        _recordingBanner.StopNow += (_, _) => OnStopRecordingNowClicked();

        var content = new Panel { Dock = DockStyle.Fill };
        content.Controls.Add(_servicePage);
        content.Controls.Add(_logPage);
        content.Controls.Add(_bulletinView);
        content.Controls.Add(_boardView);
        content.Controls.Add(_recordingBanner);
        content.Controls.Add(_nav);

        Controls.Add(content);
        Controls.Add(_titleBar);
        ApplyThemeToMain();

        _animTimer = new System.Windows.Forms.Timer { Interval = 50 };
        _animTimer.Tick += (_, _) => AnimateCurrentCard();
        _tickTimer = new System.Windows.Forms.Timer { Interval = 100 };
        _tickTimer.Tick += (_, _) => OnTick();

        Load += (_, _) =>
        {
            LoadConfig();
            RestoreWindowPlacement();
            ApplyThemeToMain();
            _renamer = new RecordingRenamer(_obs, () => _config, CurrentRecordingItem, LogSafe2);
            ServiceEnvironment.LastRecording = () => _renamer?.LastRecordingPath;
            BindRecordingWatch();
            _ = ConnectObsForEventsAsync();
            _tickTimer.Start();
            _animTimer.Start();
            if (DemoMode)
            {
                LoadDemoCues();
            }
            else
            {
                LoadStartupCues();
            }

            RefreshBoardScripts();
            LoadStartupBoard();
            RestartMcpHost();
        };

        FormClosing += (_, _) =>
        {
            _boardView.FlushPendingSave();
            StopRecordingIfClosing();
            if (!DemoMode)
            {
                SaveWindowPlacement();
            }
        };
        FormClosed += async (_, _) =>
        {
            StopMcpHost();
            _tickTimer.Stop();
            _animTimer.Stop();
            await _obs.DisposeAsync();
        };
        KeyDown += MainFormOnKeyDown;
    }

    private static Button NewButton(string text, EventHandler onClick)
    {
        var button = new FlatButton
        {
            Width = 104,
            Height = 36,
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 4, 10, 4),
            Margin = new Padding(4, 2, 0, 2),
            UseVisualStyleBackColor = true
        };
        button.Click += onClick;
        return button;
    }

    private static FlowLayoutPanel HeaderCluster(params Control[] children)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
            Anchor = AnchorStyles.Right
        };
        foreach (var child in children)
        {
            panel.Controls.Add(child);
        }

        return panel;
    }

    private void WatchEllipsis(Label label)
    {
        void Sync()
        {
            var text = label.Text ?? "";
            var width = label.ClientSize.Width;
            if (text.Length == 0 || width <= 1)
            {
                _headerTip.SetToolTip(label, string.Empty);
                return;
            }

            var needed = TextRenderer.MeasureText(
                text,
                label.Font,
                new Size(int.MaxValue, label.ClientSize.Height),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            _headerTip.SetToolTip(label, needed > width ? text : string.Empty);
        }

        label.TextChanged += (_, _) => Sync();
        label.SizeChanged += (_, _) => Sync();
    }

    private void LoadConfig()
    {
        _config = AppConfig.LoadOrDefault(_applicationDirectory);
        _delayBox.Value = Math.Clamp(_config.DelaySeconds, (int)_delayBox.Minimum, (int)_delayBox.Maximum);
        _session.Delay = _config.Delay;
        ApplyRecordingSettings();
        _obs.Configure(_config.Obs);
        ApplyConnectionLimits();
        SetAutoAdvanceChecked(_config.AutoAdvanceByTime);
        Log($"Config loaded from {_config.LoadedFromPath ?? "built-in defaults"}.");
        ReloadCameraProfiles();
    }

    private void ReloadCameraProfiles()
    {
        var folder = CameraProfileCatalog.FolderFor(_config.LoadedFromPath, _applicationDirectory);
        CameraProfileCatalog.Active = CameraProfileCatalog.Load(folder);
        foreach (var error in CameraProfileCatalog.Active.LoadErrors)
        {
            Log("Camera profile: " + error);
        }
    }

    private void SaveConfig() => TrySaveConfig(showDialog: true);

    private bool TrySaveConfig(bool showDialog)
    {
        try
        {
            var path = _config.SavePreferred(_applicationDirectory);
            Log("Saved settings to " + path);
            return true;
        }
        catch (Exception ex)
        {
            Log("Could not save settings: " + ex.Message);
            if (showDialog)
            {
                MessageBox.Show(this, "Could not save settings: " + ex.Message, "CueScript",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            return false;
        }
    }

    private void LoadStartupCues()
    {
        if (!string.IsNullOrWhiteSpace(_config.CueListPath) && File.Exists(_config.CueListPath))
        {
            LoadCueFile(_config.CueListPath, rememberPath: true);
            return;
        }

        var sample = Path.Combine(_applicationDirectory, "cue-list.json");
        if (File.Exists(sample))
        {
            LoadCueFile(sample, rememberPath: false);
            return;
        }

        ApplyCueList(new CueList("Cue list", "not loaded", Array.Empty<CueItem>()));
        SetStatus("Load a cue list (.json) or paste text.");
    }

    private async Task ReloadAsync()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_reloadPath) && File.Exists(_reloadPath))
            {
                LoadCueFile(_reloadPath, rememberPath: true);
                return;
            }

            if (!string.IsNullOrWhiteSpace(_reloadWebUrl))
            {
                await ImportWebPageAsync(_reloadWebUrl);
                return;
            }

            if (_reloadPaste is not null)
            {
                ApplyCueList(CueListParser.Parse(_reloadPaste, "pasted text"));
                Log("Reloaded pasted text.");
                return;
            }

            if (!string.IsNullOrWhiteSpace(_config.CueListPath) && File.Exists(_config.CueListPath))
            {
                LoadCueFile(_config.CueListPath, rememberPath: true);
                return;
            }

            SetStatus("Nothing to reload. Use Load file or Paste text.");
        }
        catch (Exception ex)
        {
            Log("Could not reload: " + ex.Message);
            MessageBox.Show(this, ex.Message, "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ApplyCueList(CueList cues)
    {
        _loadedCues = cues;
        _lastAutoIndex = null;
        _session.LoadCues(cues.Items, _config.Triggers, includeBookends: true, _config.Begin, _config.End);
        _titleLabel.Text = string.IsNullOrWhiteSpace(cues.Title) ? "Cue list" : cues.Title;
        _sourceLabel.Text = cues.Items.Count == 0
            ? "No cues loaded"
            : $"{cues.Items.Count} cues · {cues.Source}";
        RefreshLineList();
        SetStatus("Loaded. Click a cue or use the arrow keys. Steps run after the delay.");
        SyncRecordingHighlight();
    }

    private void LoadCueFile(string path, bool rememberPath)
    {
        var cues = CueListParser.Parse(File.ReadAllText(path), path);
        _reloadPath = path;
        _reloadPaste = null;
        _reloadWebUrl = null;
        if (rememberPath)
        {
            _config.CueListPath = path;
        }

        ApplyCueList(cues);
        _cueListDirty = false;
        Log("Loaded from file: " + path);
    }

    private void LoadFromFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Load cue list",
            Filter = "Cue list (*.json;*.txt)|*.json;*.txt|Web page (*.html;*.htm)|*.html;*.htm|All files (*.*)|*.*",
            CheckFileExists = true
        };

        var sample = Path.Combine(_applicationDirectory, "cue-list.json");
        if (File.Exists(sample))
        {
            dialog.InitialDirectory = _applicationDirectory;
            dialog.FileName = "cue-list.json";
        }

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            LoadCueFile(dialog.FileName, rememberPath: true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void PasteText()
    {
        using var dialog = new PasteForm();
        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.PastedText))
        {
            return;
        }

        try
        {
            _reloadPaste = dialog.PastedText;
            _reloadPath = null;
            _reloadWebUrl = null;
            _config.CueListPath = null;
            ApplyCueList(CueListParser.Parse(dialog.PastedText, "pasted text"));
            _cueListDirty = false;
            Log("Loaded pasted text.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void NewCueList()
    {
        if (CueListNeedsConfirm() &&
            MessageBox.Show(
                this,
                "Start a blank cue list? Unsaved cues will be discarded.",
                "New cue list",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        var result = NewScriptForMcp("Cue list", confirm: true);
        if (!result.Ok)
        {
            MessageBox.Show(this, result.Message, "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void AddCueByHand()
    {
        using var dialog = new AddCueForm();
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var result = AddCueForMcp(dialog.CueText, at: null, dialog.CueTime, dialog.CueDuration);
        if (!result.Ok)
        {
            MessageBox.Show(this, result.Message, "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SaveCueList()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Save cue list",
            Filter = "Cue list (*.json)|*.json|All files (*.*)|*.*",
            DefaultExt = "json",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = string.IsNullOrWhiteSpace(_reloadPath)
                ? SafeFileName((_loadedCues?.Title ?? "cue-list") + ".json")
                : Path.GetFileName(_reloadPath)
        };
        if (!string.IsNullOrWhiteSpace(_reloadPath))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(_reloadPath);
        }

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var result = SaveScriptForMcp(dialog.FileName, confirm: true);
        if (!result.Ok)
        {
            MessageBox.Show(this, result.Message, "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static string SafeFileName(string name)
    {
        foreach (var ch in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(ch, '-');
        }

        return string.IsNullOrWhiteSpace(name) ? "cue-list.json" : name;
    }

    private async Task ImportWebPageAsync(string? url)
    {
        url = string.IsNullOrWhiteSpace(url) ? _config.EffectiveWebPageUrl : url.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            MessageBox.Show(
                this,
                "Set a web page URL in Settings before importing a page.",
                "CueScript",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        SetStatus("Importing " + url + "…");
        try
        {
            using var client = new BulletinClient(TimeSpan.FromSeconds(_config.Timeouts.BulletinFetchSeconds));
            var document = await client.FetchAsync(url);
            _reloadWebUrl = url;
            _reloadPath = null;
            _reloadPaste = null;
            ApplyCueList(CueList.FromLines(document.Title, document.Lines, url));
            _cueListDirty = false;
            Log($"Imported {document.Lines.Count} cues from {url}.");
        }
        catch (Exception ex)
        {
            Log("Could not import " + url + ": " + ex.Message);
            SetStatus("Page import failed. Use Load file or Paste text.");
            MessageBox.Show(
                this,
                "Could not import cues from " + url + ".\n\n" + ex.Message,
                "CueScript",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void ApplyConnectionLimits()
    {
        var limits = _config.Timeouts ?? new TimeoutSettings();
        _obs.RequestTimeout = TimeSpan.FromSeconds(limits.ObsRequestSeconds);
        _obs.ReconnectInitialDelay = TimeSpan.FromMilliseconds(limits.ObsReconnectInitialMilliseconds);
        _obs.ReconnectMaxDelay = TimeSpan.FromMilliseconds(limits.ObsReconnectMaxMilliseconds);
        _obs.CloseTimeout = TimeSpan.FromSeconds(limits.ObsCloseSeconds);
    }

    private void SetAutoAdvanceChecked(bool value)
    {
        _syncingAutoAdvance = true;
        try
        {
            _autoAdvanceBox.Checked = value;
        }
        finally
        {
            _syncingAutoAdvance = false;
        }
    }

    private void OpenSettings()
    {
        using var dialog = new SettingsForm(_config, _obs);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _config = dialog.Result;
        _delayBox.Value = Math.Clamp(_config.DelaySeconds, (int)_delayBox.Minimum, (int)_delayBox.Maximum);
        _session.Delay = _config.Delay;
        SetAutoAdvanceChecked(_config.AutoAdvanceByTime);
        _lastAutoIndex = null;
        _session.ApplyTriggers(_config.Triggers, _config.Begin, _config.End);
        _obs.Configure(_config.Obs);
        ApplyConnectionLimits();
        ApplyRecordingSettings();
        SaveConfig();
        ReloadCameraProfiles();
        RefreshLineList();
        RefreshBoardScripts();
        _boardView.Reconfigure();
        RestartMcpHost();
    }

    private void RefreshLineList()
    {
        _syncingSelection = true;
        try
        {
            _lineList.BeginUpdate();
            _lineList.Items.Clear();
            foreach (var line in _session.Lines)
            {
                _lineList.Items.Add(line);
            }

            _lineList.SelectedIndex = _session.CurrentIndex ?? -1;
        }
        finally
        {
            _lineList.EndUpdate();
            _syncingSelection = false;
            _lineList.Invalidate();
        }
    }

    private void LineListOnSelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_syncingSelection)
        {
            return;
        }

        var index = _lineList.SelectedIndex;
        if (index < 0)
        {
            return;
        }

        _session.Select(index, DateTime.UtcNow);
        _lineList.Invalidate();
        UpdateCurrentStatus();
    }

    private void MainFormOnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_page == NavPage.Board)
        {
            return;
        }

        HandleListKeys(e);
    }

    private void LineListOnKeyDown(object? sender, KeyEventArgs e) => HandleListKeys(e);

    private void HandleListKeys(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && _page == NavPage.Service)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            RunNow();
            return;
        }

        if (e.KeyCode is Keys.Up or Keys.Down)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            MoveHighlight(e.KeyCode == Keys.Down ? 1 : -1);
        }
        else if (e.KeyCode is Keys.Left or Keys.Right)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            MoveOption(e.KeyCode == Keys.Right ? 1 : -1);
        }
    }

    private void MoveHighlight(int delta)
    {
        if (!_session.MoveBy(delta, DateTime.UtcNow))
        {
            return;
        }

        ShowCurrentRow();
    }

    private void MoveOption(int delta)
    {
        if (!_session.MoveOption(delta, DateTime.UtcNow))
        {
            return;
        }

        _lineList.Invalidate();
        UpdateCurrentStatus();
    }

    private void LineListOnMouseDown(object? sender, MouseEventArgs e)
    {
        var index = _lineList.IndexFromPoint(e.Location);
        if (index < 0 || index >= _session.Lines.Count)
        {
            return;
        }

        var option = LineOption.Main;
        if (_session.Lines[index].HasAlt && IsInAltCell(_lineList.GetItemRectangle(index), e.X))
        {
            option = LineOption.Alt;
        }

        _syncingSelection = true;
        try
        {
            _session.Select(index, option, DateTime.UtcNow);
            _lineList.SelectedIndex = index;
        }
        finally
        {
            _syncingSelection = false;
        }

        _lineList.Invalidate();
        UpdateCurrentStatus();
    }

    private static bool IsInAltCell(Rectangle bounds, int x)
    {
        var card = Rectangle.Inflate(bounds, -6, 0);
        var altRight = card.Right - 14;
        return x >= altRight - AltCellWidth - 6 && x < altRight + 6;
    }

    private void MaybeAutoAdvance()
    {
        if (!_config.AutoAdvanceByTime || _session.Lines.Count == 0)
        {
            return;
        }

        var index = CueAutoAdvance.IndexAt(_session.Lines, DateTimeOffset.Now);
        if (index is null || index == _lastAutoIndex)
        {
            return;
        }

        _lastAutoIndex = index;
        var utc = DateTime.UtcNow;
        // Select signals leave when the highlighted line changes, so a Delay that
        // opted in ends and the rest of that sequence runs immediately.
        _session.Select(index.Value, LineOption.Main, utc);
        _syncingSelection = true;
        try
        {
            if (index.Value >= 0 && index.Value < _lineList.Items.Count)
            {
                _lineList.SelectedIndex = index.Value;
            }
        }
        finally
        {
            _syncingSelection = false;
        }

        _lineList.Invalidate();
        UpdateCurrentStatus();
    }

    private void OnTick()
    {
        MaybeAutoAdvance();
        var now = DateTime.UtcNow;
        TickRecordingWatch(now);
        if (_session.Tick(now))
        {
            _lineList.Invalidate();
            var line = _session.CurrentLine;
            if (line is not null)
            {
                var option = line.SelectedOption;
                if (option == LineOption.Alt)
                {
                    if (line.HasAlt)
                    {
                        SetStatus($"Running Alt for: {line.Text}");
                        _ = RunCommittedAsync(line, LineOption.Alt);
                    }
                    else
                    {
                        SetStatus("Committed Alt (no action): " + line.Text);
                        Log("No Alt action for this line; marked visited.");
                    }
                }
                else if (line.HasAction)
                {
                    SetStatus($"Running action for: {line.Text}");
                    _ = RunCommittedAsync(line, LineOption.Main);
                }
                else if (line.ScriptSuppressed)
                {
                    SetStatus("Committed (grouped, no action): " + line.Text);
                    Log($"First of series: skipped later “{line.Trigger!.Word}” line; marked visited.");
                }
                else
                {
                    SetStatus("Committed (no action): " + line.Text);
                    Log("No action for this line; marked visited.");
                }
            }
        }
        else if (_session.IsPendingCommit && _session.CurrentLine is ServiceLine pending)
        {
            var remaining = _session.RemainingDelay(now);
            var seconds = Math.Ceiling(remaining.TotalSeconds);
            SetStatus(seconds <= 0
                ? "Committing…"
                : $"Holding {OptionLabel(pending)} — action in {seconds:0}s");
            _lineList.Invalidate();
        }
    }

    private void UpdateCurrentStatus()
    {
        if (_session.CurrentLine is not ServiceLine line)
        {
            SetStatus("No line selected.");
            SyncRecordingHighlight();
            return;
        }

        string script;
        if (line.SelectedOption == LineOption.Alt)
        {
            script = line.HasAlt
                ? $"Alt of “{line.Trigger!.Word}”"
                : "Alt (no script)";
        }
        else if (line.HasAction)
        {
            script = DescribeAction(line);
        }
        else if (line.ScriptSuppressed)
        {
            script = $"“{line.Trigger!.Word}” grouped — no action";
        }
        else
        {
            script = "no action";
        }

        SetStatus($"Current: {line.Text}  ({script})");
        SyncRecordingHighlight();
    }

    private static Rectangle AltRect(Rectangle b) =>
        new(b.Right - 14 - AltCellWidth, b.Y + 14, AltCellWidth, b.Height - 28);

    private void LineListOnDrawItem(object? sender, DrawItemEventArgs e)
    {
        var theme = Theme.Current;
        var g = e.Graphics;
        using (var bg = new SolidBrush(theme.Background))
        {
            g.FillRectangle(bg, e.Bounds);
        }

        if (e.Index < 0 || e.Index >= _session.Lines.Count)
        {
            return;
        }

        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var line = _session.Lines[e.Index];
        var scale = DeviceDpi / 96f;
        var card = new RectangleF(e.Bounds.X + 6, e.Bounds.Y + 5, e.Bounds.Width - 12, e.Bounds.Height - 10);
        var radius = 14 * scale;
        var altSelected = line.IsCurrent && line.SelectedOption == LineOption.Alt;
        var mainSelected = line.IsCurrent && !altSelected;
        var pulse = (Math.Sin(Environment.TickCount64 / 450.0) + 1) / 2; // 0..1

        Color fill = line.IsVisited ? theme.CardVisited : theme.Card;
        Color border = theme.CardBorder;
        Color text = line.IsVisited ? theme.VisitedText : theme.Text;
        if (line.IsBookend && !line.IsCurrent)
        {
            fill = Theme.Blend(theme.Background, theme.Card, 0.35);
            text = theme.MutedText;
        }

        if (line.IsCurrent)
        {
            var glow = altSelected ? theme.AccentAlt : theme.Accent;
            fill = Theme.Blend(theme.Card, glow, theme.IsDark ? 0.16 : 0.12);
            border = Theme.Blend(glow, Color.White, theme.IsDark ? 0.0 : 0.0);
            text = theme.Text;
            // Soft glow: a few widening translucent strokes, pulsing slowly.
            for (var i = 4; i >= 1; i--)
            {
                var alpha = (int)((10 + 16 * pulse) * (5 - i) / 4.0);
                using var glowPen = new Pen(Theme.WithAlpha(glow, alpha), i * 2.4f * scale);
                using var glowPath = Theme.RoundedRect(card, radius);
                g.DrawPath(glowPen, glowPath);
            }
        }

        using (var cardPath = Theme.RoundedRect(card, radius))
        {
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, cardPath);
            using var pen = new Pen(border, line.IsCurrent ? 1.8f * scale : 1f);
            g.DrawPath(pen, cardPath);
        }

        if (line.IsCurrent)
        {
            var accent = altSelected ? theme.AccentAlt : theme.Accent;
            var strip = new RectangleF(card.X + 1, card.Y + card.Height * 0.2f, 5 * scale, card.Height * 0.6f);
            using var stripPath = Theme.RoundedRect(strip, 2.5f * scale);
            using var stripBrush = new SolidBrush(accent);
            g.FillPath(stripBrush, stripPath);
        }

        var bounds = Rectangle.Round(card);
        var right = bounds.Right - 14;
        Rectangle altRect = Rectangle.Empty;
        if (line.HasAlt)
        {
            altRect = new Rectangle(right - AltCellWidth, bounds.Y + 12, AltCellWidth, bounds.Height - 24);
            right = altRect.X - 10;
            var altFill = altSelected ? theme.AccentAlt : (line.AltVisited ? theme.CardVisited : theme.Button);
            var altText = altSelected ? theme.AccentText : theme.MutedText;
            using var altPath = Theme.RoundedRect(altRect, altRect.Height / 2f);
            using var altBrush = new SolidBrush(altFill);
            g.FillPath(altBrush, altPath);
            if (!altSelected)
            {
                using var altPen = new Pen(theme.CardBorder);
                g.DrawPath(altPen, altPath);
            }

            TextRenderer.DrawText(g, AltBadge(line), _badgeFont, altRect, altText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        // Status indicator: dwell ring, spinner while steps run, or a check once they have run.
        var indicator = new Rectangle(right - 40, bounds.Y + (bounds.Height - 40) / 2, 40, 40);
        var pending = line.IsCurrent && _session.IsPendingCommit;
        var option = line.SelectedOption;
        bool running;
        lock (_running)
        {
            running = _running.Contains(line);
        }
        if (pending)
        {
            DrawDwellRing(g, indicator, line, option, theme, altSelected);
            right = indicator.X - 8;
        }
        else if (running)
        {
            DrawSpinner(g, indicator, altSelected ? theme.AccentAlt : theme.Accent);
            right = indicator.X - 8;
        }
        else if (line.IsCurrent && _session.CurrentIsLastRun)
        {
            DrawCheck(g, indicator, altSelected ? theme.AccentAlt : theme.Accent);
            right = indicator.X - 8;
        }
        else if (line.RunCount > 0 || line.AltRunCount > 0)
        {
            DrawCheck(g, indicator, line.IsCurrent ? (altSelected ? theme.AccentAlt : theme.Accent) : theme.MutedText);
            right = indicator.X - 8;
        }

        var badge = MainBadge(line, includeCountdown: false);
        if (badge is not null)
        {
            var badgeRect = new Rectangle(right - 76, bounds.Y, 76, bounds.Height);
            TextRenderer.DrawText(g, badge, _badgeFont, badgeRect, theme.MutedText,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            right = badgeRect.X - 4;
        }

        var font = line.IsBookend ? _cardBookendFont : _cardFont;
        var textRect = new Rectangle(bounds.X + 24, bounds.Y, Math.Max(40, right - bounds.X - 28), bounds.Height);
        if (!string.IsNullOrWhiteSpace(line.TimeLabel))
        {
            var timeWidth = Math.Min(168, Math.Max(72, textRect.Width / 3));
            var timeRect = new Rectangle(textRect.X, textRect.Y, timeWidth, textRect.Height);
            TextRenderer.DrawText(g, line.TimeLabel, _badgeFont, timeRect, theme.MutedText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            textRect = new Rectangle(timeRect.Right + 8, textRect.Y, Math.Max(40, textRect.Right - timeRect.Right - 8), textRect.Height);
        }

        TextRenderer.DrawText(g, line.Text, font, textRect, text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (e.State.HasFlag(DrawItemState.Focus) && !line.IsCurrent)
        {
            using var focusPen = new Pen(theme.MutedText) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            using var focusPath = Theme.RoundedRect(card, radius);
            g.DrawPath(focusPen, focusPath);
        }
    }

    private void DrawDwellRing(Graphics g, Rectangle rect, ServiceLine line, LineOption option, Theme theme, bool alt)
    {
        var now = DateTime.UtcNow;
        var total = Math.Max(0.1, _session.Delay.TotalSeconds);
        var remaining = _session.RemainingDelay(now).TotalSeconds;
        var progress = _session.Delay <= TimeSpan.Zero ? 1 : Math.Clamp(1 - remaining / total, 0, 1);
        var accent = alt ? theme.AccentAlt : theme.Accent;
        var inner = Rectangle.Inflate(rect, -4, -4);
        using (var track = new Pen(Theme.WithAlpha(theme.MutedText, 70), 4f))
        {
            g.DrawEllipse(track, inner);
        }

        using (var arc = new Pen(accent, 4f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
        {
            if (progress > 0.001)
            {
                g.DrawArc(arc, inner, -90, (float)(360 * progress));
            }
        }

        var seconds = Math.Ceiling(remaining);
        if (seconds > 0)
        {
            using var small = Theme.UiFont(10f, FontStyle.Bold);
            TextRenderer.DrawText(g, seconds.ToString("0"), small, rect, theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    private static void DrawSpinner(Graphics g, Rectangle rect, Color color)
    {
        var inner = Rectangle.Inflate(rect, -6, -6);
        var angle = (Environment.TickCount64 / 3) % 360;
        using var track = new Pen(Theme.WithAlpha(color, 50), 4f);
        g.DrawEllipse(track, inner);
        using var arc = new Pen(color, 4f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        g.DrawArc(arc, inner, angle, 100);
    }

    private static void DrawCheck(Graphics g, Rectangle rect, Color color)
    {
        var inner = Rectangle.Inflate(rect, -6, -6);
        using var fill = new SolidBrush(Theme.WithAlpha(color, 38));
        g.FillEllipse(fill, inner);
        using var pen = new Pen(color, 3f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
        var cx = inner.X + inner.Width / 2f;
        var cy = inner.Y + inner.Height / 2f;
        g.DrawLines(pen, [new PointF(cx - 6, cy), new PointF(cx - 1.5f, cy + 5), new PointF(cx + 7, cy - 5)]);
    }

    private string? MainBadge(ServiceLine line, bool includeCountdown = true)
    {
        if (includeCountdown && line.IsCurrent && line.SelectedOption == LineOption.Main && _session.IsPendingCommit)
        {
            var seconds = Math.Ceiling(_session.RemainingDelay(DateTime.UtcNow).TotalSeconds);
            if (seconds > 0)
            {
                return seconds.ToString("0") + "s";
            }
        }

        if (line.ShowCount)
        {
            return "×" + line.RunCount;
        }

        return line.ScriptSuppressed && !line.HasAlt ? "grouped" : null;
    }

    private string AltBadge(ServiceLine line)
    {
        if (line.ShowAltCount)
        {
            return "Alt ×" + line.AltRunCount;
        }

        return "Alt";
    }

    private void Log(string message)
    {
        var stamp = DateTime.Now.ToString("h:mm:ss tt");
        _logBox.AppendText($"[{stamp}] {message}{Environment.NewLine}");
    }

    private void SetStatus(string text) => _statusLabel.Text = text;

    private void LogFromRun(string message)
    {
        if (IsHandleCreated && !IsDisposed)
        {
            BeginInvoke(() => Log(message));
        }
    }

    private async Task RunCommittedAsync(ServiceLine line, LineOption option)
    {
        // Each committed run has its own leave token. The session signals it when
        // the highlight settles on a different line. Main/Alt on this line does not,
        // and selecting this line again does not clear it. Dispose with the run.
        // Runs continue on the thread pool; the session tracker is safe to signal
        // from the UI thread while this method is still awaiting.
        using var leave = _session.LeaveSignals.BeginRun(line.Index);
        lock (_running)
        {
            _running.Add(line);
        }

        try
        {
            var mapping = line.Trigger?.Mapping;
            if (mapping is null)
            {
                return;
            }

            var steps = option == LineOption.Alt
                ? mapping.GetEffectiveAltSteps()
                : mapping.GetEffectiveSteps();
            if (steps.Count == 0)
            {
                return;
            }

            await ExecuteStepsAsync(steps, line, option, leave.Token);
        }
        finally
        {
            lock (_running)
            {
                _running.Remove(line);
            }

            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(() => _lineList.Invalidate());
            }
        }
    }

    private async Task ExecuteStepsAsync(IReadOnlyList<ActionStep> steps, ServiceLine line, LineOption option, CancellationToken leaveToken)
    {
        try
        {
            var executor = new AppActionStepExecutor(_obs, _runner, _applicationDirectory, ConfigDirectory(), LogFromRun, () => _config);
            var runner = new ActionSequenceRunner(executor);
            // Let a running sequence finish even if the operator moves to another
            // line or option, matching Stream Deck multi-actions. A Delay step with
            // EndEarlyOnLeave is the exception: leave ends that wait and the rest
            // of this sequence runs immediately.
            await runner.RunAsync(
                steps,
                line,
                option,
                LogFromRun,
                leaveToken: leaveToken,
                afterStep: (step, remaining) => NoteRecordingStep(line, step, remaining));
        }
        catch (Exception ex)
        {
            LogFromRun("Action failed: " + ex.Message);
        }
    }

    private void AnimateCurrentCard()
    {
        if (_page != NavPage.Service || _session.CurrentIndex is not int index || index < 0 || index >= _lineList.Items.Count)
        {
            return;
        }

        _lineList.Invalidate(_lineList.GetItemRectangle(index));
    }

    private static string DescribeAction(ServiceLine line)
    {
        var mapping = line.Trigger!.Mapping;
        var steps = mapping.GetEffectiveSteps();
        var parts = new List<string>();
        if (steps.Count == 1)
        {
            parts.Add(steps[0].Describe());
        }
        else if (steps.Count > 1)
        {
            parts.Add(steps.Count + "-step sequence");
        }

        if (line.HasAlt)
        {
            var altCount = mapping.GetEffectiveAltSteps().Count;
            parts.Add(altCount > 0 ? "Alt: " + altCount + " step" + (altCount == 1 ? "" : "s") : "Alt available");
        }

        return parts.Count == 0
            ? $"trigger “{line.Trigger.Word}”"
            : $"trigger “{line.Trigger.Word}” — {string.Join("; ", parts)}";
    }

    private static string OptionLabel(ServiceLine line)
    {
        var text = TrimForStatus(line.Text);
        return line.SelectedOption == LineOption.Alt ? $"Alt on “{text}”" : $"“{text}”";
    }

    private static string TrimForStatus(string text) =>
        text.Length <= 60 ? text : text[..57] + "…";
}
