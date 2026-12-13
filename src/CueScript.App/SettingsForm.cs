using CueScript;

namespace CueScript.App;

internal sealed partial class SettingsForm : Form
{
    private readonly TextBox _urlBox;
    private readonly NumericUpDown _delayBox;
    private readonly TextBox _obsHostBox;
    private readonly NumericUpDown _obsPortBox;
    private readonly TextBox _obsPasswordBox;
    private readonly Label _obsStatus;
    private readonly ListBox _triggerList;
    private readonly TextBox _wordBox;
    private readonly CheckBox _firstOfSeries;
    private readonly StepListEditor _mainEditor;
    private readonly StepListEditor _altEditor;
    private readonly AppConfig _original;
    private readonly ObsClient _obs;
    private readonly List<TriggerMapping> _triggers = new();
    private readonly TriggerMapping _begin;
    private readonly TriggerMapping _end;
    private readonly List<string> _scenes = new();
    private readonly List<string> _sources = new();
    private bool _syncing;
    private int _currentIndex = -1;
    private List<CameraDevice> _cameras = new();
    private readonly TextBox _mixerIpBox;
    private int _mixerPort = MixerSettings.DefaultPort;
    private readonly ComboBox _themeBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly CheckBox _autoAdvanceBox = new() { Text = "Auto-advance by time", AutoSize = true };
    private readonly CheckBox _mcpEnabledBox = new() { Text = "Enabled", AutoSize = false };
    private readonly NumericUpDown _mcpPortBox = new() { Minimum = 1, Maximum = 65535, Width = 80 };
    private readonly TextBox _mcpTokenBox = new() { UseSystemPasswordChar = true, Width = 180 };
    private CheckBox _nameRecordingsBox = new();
    private TextBox _recordingFormatBox = new();
    private readonly NumericUpDown _recordingStopWarningBox = new();
    private ToolTip tip0 = new();

    public AppConfig Result { get; private set; }

    public SettingsForm(AppConfig current, ObsClient obs)
    {
        Load += (_, _) => { Theme.Apply(this); DialogChrome.Apply(this); };
        _original = current;
        Result = current;
        _obs = obs;

        _begin = CloneTrigger(AppConfig.EnsureBookend(current.Begin, "Begin"));
        _end = CloneTrigger(AppConfig.EnsureBookend(current.End, "End"));
        foreach (var trigger in current.Triggers)
        {
            trigger.Steps ??= new List<ActionStep>();
            trigger.AltSteps ??= new List<ActionStep>();
            trigger.MigrateLegacyActions();
            _triggers.Add(CloneTrigger(trigger));
        }

        CollectNamesFromTriggers();

        Text = "CueScript settings";
        Width = 1100;
        Height = 800;
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10.5F);
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = true;
        ShowInTaskbar = false;

        var urlLabel = SettingsUi.FieldLabel("Web page URL (optional):");
        _urlBox = new TextBox { Dock = DockStyle.Fill, Text = current.EffectiveWebPageUrl };
        var delayLabel = SettingsUi.FieldLabel("Delay (seconds):");
        _delayBox = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 600,
            Value = Math.Clamp(current.DelaySeconds, 0, 600),
            Width = 90,
            Anchor = AnchorStyles.Left
        };
        var themeLabel = SettingsUi.FieldLabel("Theme:");
        _themeBox.Items.Clear();
        _themeBox.Items.AddRange(["Dark (default)", "Light"]);
        _themeBox.SelectedIndex = current.IsLightTheme ? 1 : 0;
        _themeBox.Width = 150;

        var hostLabel = SettingsUi.FieldLabel("OBS host:");
        _obsHostBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Text = string.IsNullOrWhiteSpace(current.Obs.Host) ? ObsConnectionOptions.DefaultHost : current.Obs.Host
        };
        var portLabel = SettingsUi.FieldLabel("Port:");
        _obsPortBox = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 65535,
            Value = current.Obs.Port is >= 1 and <= 65535 ? current.Obs.Port : ObsConnectionOptions.DefaultPort,
            Width = 90,
            Anchor = AnchorStyles.Left
        };
        var passwordLabel = SettingsUi.FieldLabel("Password:");
        _obsPasswordBox = new TextBox
        {
            Dock = DockStyle.Fill,
            UseSystemPasswordChar = true,
            Text = current.Obs.Password ?? string.Empty
        };
        var testButton = SettingsUi.ActionButton("Test connection");
        testButton.Click += async (_, _) => await TestConnectionAsync();
        _obsStatus = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 26,
            Tag = "muted",
            Text = "OBS WebSocket defaults to localhost:4455. Test the connection to fill scene and source lists."
        };

        _autoAdvanceBox.Checked = current.AutoAdvanceByTime;
        _autoAdvanceBox.AutoSize = true;
        _mcpEnabledBox.Checked = current.McpEnabled;
        _mcpEnabledBox.AutoSize = false;
        _mcpPortBox.Value = current.McpPort is >= 1 and <= 65535 ? current.McpPort : AppConfig.DefaultMcpPort;
        _mcpPortBox.Width = 80;
        _mcpTokenBox.Text = current.McpToken ?? string.Empty;
        _mcpTokenBox.UseSystemPasswordChar = true;
        _mcpTokenBox.PlaceholderText = "Optional bearer token";
        _mcpTokenBox.Width = 180;

        // ---- Top: one card with two rows ----
        urlLabel.Text = "Web page URL (optional):";
        var pageLabel2 = SettingsUi.FieldLabel("Auto-advance:");
        var mcpLabel = SettingsUi.FieldLabel("MCP:");
        var mcpPortLabel = SettingsUi.FieldLabel("Port:");
        var mcpTokenLabel = SettingsUi.FieldLabel("Token:");
        _urlBox.PlaceholderText = "Leave blank for no web page";
        _nameRecordingsBox = _nameRecordingsBox ?? new CheckBox();
        _nameRecordingsBox.Text = "Name recordings after item";
        _nameRecordingsBox.AutoSize = false;
        _nameRecordingsBox.Checked = current.NameRecordings;
        _recordingFormatBox.Dock = DockStyle.None;
        _recordingFormatBox.Width = 170;
        _recordingFormatBox.Text = string.IsNullOrWhiteSpace(current.RecordingNameFormat) ? RecordingNaming.DefaultFormat : current.RecordingNameFormat;
        _recordingFormatBox.PlaceholderText = RecordingNaming.DefaultFormat;
        var recordingStopLabel = SettingsUi.FieldLabel("Stop warning (s):");
        _recordingStopWarningBox.Minimum = 0;
        _recordingStopWarningBox.Maximum = RecordingLeaveWatch.MaxWarningSeconds;
        _recordingStopWarningBox.DecimalPlaces = 0;
        _recordingStopWarningBox.Width = 70;
        _recordingStopWarningBox.Value = Math.Clamp(
            current.RecordingStopWarningSeconds,
            0,
            RecordingLeaveWatch.MaxWarningSeconds);
        _themeBox.Dock = DockStyle.None;
        _themeBox.Width = 140;
        _obsPortBox.Dock = DockStyle.None;
        _obsPortBox.Width = 80;
        _delayBox.Width = 70;

        // Manual five-row layout (label + control positions computed on resize).
        var topCard = new SettingsCard(null) { MinimumSize = new Size(0, 100) };
        var area = topCard.Body;
        var canvas = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        area.Controls.Add(canvas);

        foreach (var c in new Control[] { urlLabel, _urlBox, pageLabel2, _autoAdvanceBox, hostLabel, _obsHostBox, portLabel, _obsPortBox,
                     passwordLabel, _obsPasswordBox, testButton, delayLabel, _delayBox, themeLabel, _themeBox, _nameRecordingsBox, _recordingFormatBox,
                     recordingStopLabel, _recordingStopWarningBox,
                     mcpLabel, _mcpEnabledBox, mcpPortLabel, _mcpPortBox, mcpTokenLabel, _mcpTokenBox })
        {
            c.Dock = DockStyle.None;
            c.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            canvas.Controls.Add(c);
        }
        _obsHostBox.Width = 170;
        _obsPortBox.Width = 80;
        _obsPasswordBox.Width = 150;
        _delayBox.Width = 70;
        _themeBox.Width = 150;
        _recordingFormatBox.Width = 300;
        testButton.AutoSize = false;
        testButton.Size = new Size(140, 30);

        void PlaceLabel(Label l, int x, int rowTop, int rowH)
        {
            l.AutoSize = true;
            l.Location = new Point(x, rowTop + (rowH - l.Height) / 2);
        }

        void PlaceBox(Control c, int x, int rowTop, int rowH, int width)
        {
            c.SetBounds(x, rowTop + (rowH - c.Height) / 2, width, c.Height);
        }

        void LayoutTop()
        {
            var w = canvas.ClientSize.Width;
            var rowH = Math.Max(28, canvas.ClientSize.Height / 5);
            const int gap = 8;
            const int group = 24;

            // Row 0: optional web page, and auto-advance.
            var half = w / 2;
            PlaceLabel(urlLabel, 0, 0, rowH);
            var x = urlLabel.Right + gap;
            PlaceBox(_urlBox, x, 0, rowH, Math.Max(80, half - group - x));
            PlaceLabel(pageLabel2, half, 0, rowH);
            x = pageLabel2.Right + gap;
            PlaceBox(_autoAdvanceBox, x, 0, rowH, Math.Max(180, Math.Min(260, w - x)));

            // Row 1: OBS connection.
            var r1 = rowH;
            PlaceLabel(hostLabel, 0, r1, rowH);
            x = urlLabel.Width + gap; // align with the source box above
            PlaceBox(_obsHostBox, x, r1, rowH, _obsHostBox.Width);
            x = _obsHostBox.Right + group;
            PlaceLabel(portLabel, x, r1, rowH);
            x = portLabel.Right + gap;
            PlaceBox(_obsPortBox, x, r1, rowH, _obsPortBox.Width);
            x = _obsPortBox.Right + group;
            PlaceLabel(passwordLabel, x, r1, rowH);
            x = passwordLabel.Right + gap;
            PlaceBox(_obsPasswordBox, x, r1, rowH, _obsPasswordBox.Width);
            x = _obsPasswordBox.Right + 12;
            PlaceBox(testButton, x, r1, rowH, testButton.Width);

            // Row 2: delay, theme, recordings.
            var r2 = rowH * 2;
            PlaceLabel(delayLabel, 0, r2, rowH);
            x = delayLabel.Right + gap;
            PlaceBox(_delayBox, x, r2, rowH, _delayBox.Width);
            x = _delayBox.Right + group;
            PlaceLabel(themeLabel, x, r2, rowH);
            x = themeLabel.Right + gap;
            PlaceBox(_themeBox, x, r2, rowH, _themeBox.Width);
            x = _themeBox.Right + group + 8;
            _nameRecordingsBox.AutoSize = false;
            var checkW = TextRenderer.MeasureText(_nameRecordingsBox.Text, _nameRecordingsBox.Font).Width + 40;
            PlaceBox(_nameRecordingsBox, x, r2, rowH, checkW);
            x = _nameRecordingsBox.Right + gap;
            PlaceBox(_recordingFormatBox, x, r2, rowH, Math.Max(120, Math.Min(220, w - x)));

            // Row 3: leave-recording auto-stop warning.
            var rWarn = rowH * 3;
            PlaceLabel(recordingStopLabel, 0, rWarn, rowH);
            x = recordingStopLabel.Right + gap;
            PlaceBox(_recordingStopWarningBox, x, rWarn, rowH, _recordingStopWarningBox.Width);

            // Row 4: loopback MCP server. The token is never written to the log.
            var r3 = rowH * 4;
            PlaceLabel(mcpLabel, 0, r3, rowH);
            x = mcpLabel.Right + gap;
            var mcpCheckW = TextRenderer.MeasureText(_mcpEnabledBox.Text, _mcpEnabledBox.Font).Width + 28;
            PlaceBox(_mcpEnabledBox, x, r3, rowH, mcpCheckW);
            x = _mcpEnabledBox.Right + group;
            PlaceLabel(mcpPortLabel, x, r3, rowH);
            x = mcpPortLabel.Right + gap;
            PlaceBox(_mcpPortBox, x, r3, rowH, _mcpPortBox.Width);
            x = _mcpPortBox.Right + group;
            PlaceLabel(mcpTokenLabel, x, r3, rowH);
            x = mcpTokenLabel.Right + gap;
            PlaceBox(_mcpTokenBox, x, r3, rowH, Math.Max(140, Math.Min(240, w - x)));
        }

        canvas.Resize += (_, _) => LayoutTop();
        canvas.HandleCreated += (_, _) => LayoutTop();
        tip0 = new ToolTip { AutoPopDelay = 30000, InitialDelay = 300 };
        tip0.SetToolTip(_recordingFormatBox, "Recording name format. Tokens: {date} yyyy-MM-dd, {time} HHmm, {item}, {option} Main/Alt, {trigger}.");
        tip0.SetToolTip(_recordingStopWarningBox, "After you leave a cue that started an OBS recording, wait this many seconds before auto-stopping. Keep recording cancels that stop. 0 stops as soon as you leave. Default 10.");
        tip0.SetToolTip(_mcpEnabledBox, "Listen on http://127.0.0.1:<port>/mcp so an assistant can read and drive the cue list. Off by default.");
        tip0.SetToolTip(_mcpPortBox, "Loopback port. The URL is http://127.0.0.1:<port>/mcp.");
        tip0.SetToolTip(_mcpTokenBox, "Optional. When set, clients must send Authorization: Bearer and this value. It is saved in config.json and is never written to the log. CueScript.exe --mcp-stdio reads it from that file.");

        var top = new Panel { Dock = DockStyle.Top, Height = 248, Padding = new Padding(12, 8, 12, 4) };
        top.Controls.Add(topCard);

        // ---- Help line with ? tooltip ----
        var help = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 26,
            Padding = new Padding(16, 2, 12, 0),
            Tag = "muted",
            AutoEllipsis = true,
            Text = "Each trigger runs its Main steps after the highlight delay. Alt is a second sequence (click Alt or press Right). Begin and End are always shown.    ? Help"
        };
        var helpText =
            "Each trigger is a word or phrase in a cue. After the highlight delay, its Main steps run in order\n" +
            "(switch an OBS scene, open a file or .bat, wait, run PowerShell, move a camera, or control the mixer).\n\n" +
            "Add an Alt step list for a second sequence (click Alt or press Right).\n" +
            "The first matching trigger wins. Check First of series to run only on the first of a consecutive group.\n" +
            "Begin and End at the top of the trigger list are always shown; give them steps to run something when they are held.\n\n" +
            "Use Import from Stream Deck to copy Multi Actions, or add steps with Add.\n" +
            "Pick scene and source names from the dropdown after Test connection, or type them.";
        var tip = new ToolTip { AutoPopDelay = 30000, InitialDelay = 300, ReshowDelay = 100, ShowAlways = true };
        tip.SetToolTip(help, helpText);

        // ---- Triggers list (left ~35%) ----
        _triggerList = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None };
        _triggerList.SelectedIndexChanged += (_, _) => OnTriggerSelected();
        var addTrigger = SettingsUi.ActionButton("Add trigger");
        addTrigger.Click += (_, _) => AddTrigger();
        var removeTrigger = SettingsUi.ActionButton("Remove trigger");
        removeTrigger.Click += (_, _) => RemoveTrigger();
        var triggerButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 6, 0, 0)
        };
        triggerButtons.Controls.Add(addTrigger);
        triggerButtons.Controls.Add(removeTrigger);
        var triggerCard = new SettingsCard("Triggers");
        triggerCard.Body.Controls.Add(_triggerList);
        triggerCard.Body.Controls.Add(triggerButtons);
        triggerCard.Margin = new Padding(0, 0, 8, 0);

        // ---- Right: trigger word + Main / Alt cards ----
        _wordBox = new TextBox { Dock = DockStyle.Fill };
        _wordBox.TextChanged += (_, _) =>
        {
            if (!_syncing && Current is { } trigger && !IsBookendIndex(_currentIndex))
            {
                trigger.Word = _wordBox.Text.Trim();
                RefreshTriggerList(keepSelection: true);
            }
        };
        _firstOfSeries = new CheckBox { AutoSize = true, Text = "First of series", Anchor = AnchorStyles.Left, Margin = new Padding(12, 6, 0, 0) };
        _firstOfSeries.CheckedChanged += (_, _) =>
        {
            if (!_syncing && Current is { } trigger && !IsBookendIndex(_currentIndex))
            {
                trigger.FirstOfSeries = _firstOfSeries.Checked;
                RefreshTriggerList(keepSelection: true);
            }
        };

        _cameras = current.Cameras.Select(camera => camera.Clone()).ToList();
        _mixerIpBox = new TextBox { Text = current.Mixer?.Ip ?? string.Empty };
        _mixerPort = current.Mixer?.Port is >= 1 and <= 65535 ? current.Mixer.Port : MixerSettings.DefaultPort;

        _mainEditor = new StepListEditor("Main actions", () => _scenes, () => _sources, () => _cameras, TestDeviceStepAsync) { Dock = DockStyle.Fill };
        _altEditor = new StepListEditor("Alt actions (optional)", () => _scenes, () => _sources, () => _cameras, TestDeviceStepAsync) { Dock = DockStyle.Fill };
        _mainEditor.Changed += (_, _) =>
        {
            if (!_syncing && Current is { } trigger)
            {
                trigger.Steps = _mainEditor.Steps;
                RefreshTriggerList(keepSelection: true);
            }
        };
        _altEditor.Changed += (_, _) =>
        {
            if (!_syncing && Current is { } trigger)
            {
                trigger.AltSteps = _altEditor.Steps;
                RefreshTriggerList(keepSelection: true);
            }
        };

        var wordRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 3,
            RowCount = 1,
            Height = 40,
            Padding = new Padding(4, 2, 4, 6)
        };
        wordRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        wordRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        wordRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        wordRow.Controls.Add(SettingsUi.FieldLabel("Trigger word:"), 0, 0);
        wordRow.Controls.Add(_wordBox, 1, 0);
        wordRow.Controls.Add(_firstOfSeries, 2, 0);

        var stepsSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = 8
        };
        var mainCard = new SettingsCard(null);
        mainCard.Body.Controls.Add(_mainEditor);
        mainCard.Margin = new Padding(0, 0, 0, 0);
        var altCard = new SettingsCard(null);
        altCard.Body.Controls.Add(_altEditor);
        stepsSplit.Panel1.Controls.Add(mainCard);
        stepsSplit.Panel2.Controls.Add(altCard);

        var editor = new Panel { Dock = DockStyle.Fill };
        editor.Controls.Add(stepsSplit);
        editor.Controls.Add(wordRow);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(12, 4, 12, 4)
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.Controls.Add(triggerCard, 0, 0);
        body.Controls.Add(editor, 1, 0);
        Shown += (_, _) =>
        {
            try
            {
                stepsSplit.SplitterDistance = Math.Max(120, stepsSplit.Height / 2);
            }
            catch (InvalidOperationException)
            {
            }
        };

        var save = SettingsUi.ActionButton("Save");
        save.Click += (_, _) => TryAccept();
        var cancel = SettingsUi.ActionButton("Cancel");
        cancel.DialogResult = DialogResult.Cancel;
        var import = SettingsUi.ActionButton("Import from Stream Deck…");
        import.Click += (_, _) => ImportFromStreamDeck();
        AcceptButton = save;
        CancelButton = cancel;
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 12)
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        buttons.Controls.Add(import);
        var devices = SettingsUi.ActionButton("Cameras and mixer…");
        devices.Click += (_, _) => EditDevices();
        var maker = SettingsUi.ActionButton("Script Maker…");
        maker.Click += (_, _) => OpenScriptMaker();
        var cameraTypes = SettingsUi.ActionButton("Camera types…");
        cameraTypes.Click += (_, _) => OpenCameraTypes();
        buttons.Controls.Add(devices);
        buttons.Controls.Add(maker);
        buttons.Controls.Add(cameraTypes);

        Controls.Add(body);
        Controls.Add(buttons);
        Controls.Add(help);
        Controls.Add(top);

        RefreshTriggerList(keepSelection: false);
        if (_triggers.Count > 0)
        {
            _triggerList.SelectedIndex = 0;
        }
        else
        {
            ShowTrigger(-1);
        }
    }

    private bool IsBookendIndex(int index) => index is 0 or 1;

    private TriggerMapping? Current => MappingAt(_currentIndex);

    private TriggerMapping? MappingAt(int index)
    {
        return index switch
        {
            0 => _begin,
            1 => _end,
            >= 2 when index - 2 < _triggers.Count => _triggers[index - 2],
            _ => null
        };
    }

    private int ListCount => 2 + _triggers.Count;

    private void RefreshTriggerList(bool keepSelection)
    {
        var index = keepSelection ? _triggerList.SelectedIndex : 0;
        _syncing = true;
        _triggerList.BeginUpdate();
        _triggerList.Items.Clear();
        _triggerList.Items.Add(DescribeTrigger(_begin, "Begin (top of the order)"));
        _triggerList.Items.Add(DescribeTrigger(_end, "End (bottom of the order)"));
        foreach (var trigger in _triggers)
        {
            _triggerList.Items.Add(DescribeTrigger(trigger));
        }

        _triggerList.EndUpdate();
        if (ListCount > 0)
        {
            _triggerList.SelectedIndex = Math.Clamp(index, 0, ListCount - 1);
        }

        _syncing = false;
    }

    private static string DescribeTrigger(TriggerMapping trigger, string? label = null)
    {
        var word = label ?? (string.IsNullOrWhiteSpace(trigger.Word) ? "(new trigger)" : trigger.Word);
        var main = trigger.Steps.Count(step => step.IsRunnable);
        var alt = trigger.AltSteps.Count(step => step.IsRunnable);
        var text = word + "  —  " + main + " step" + (main == 1 ? "" : "s");
        if (alt > 0)
        {
            text += ", Alt: " + alt;
        }

        if (trigger.FirstOfSeries)
        {
            text += "  (first of series)";
        }

        return text;
    }

    private void OnTriggerSelected()
    {
        if (_syncing)
        {
            return;
        }

        SaveCurrentEditor();
        ShowTrigger(_triggerList.SelectedIndex);
    }

    private void SaveCurrentEditor()
    {
        if (Current is null)
        {
            return;
        }

        if (!IsBookendIndex(_currentIndex))
        {
            Current.Word = _wordBox.Text.Trim();
            Current.FirstOfSeries = _firstOfSeries.Checked;
        }

        Current.Steps = _mainEditor.Steps;
        Current.AltSteps = _altEditor.Steps;
    }

    private void ShowTrigger(int index)
    {
        _currentIndex = index;
        _syncing = true;
        if (Current is { } trigger)
        {
            var bookend = IsBookendIndex(index);
            _wordBox.Enabled = !bookend;
            _firstOfSeries.Enabled = !bookend;
            _wordBox.Text = trigger.Word;
            _firstOfSeries.Checked = bookend ? false : trigger.FirstOfSeries;
            _mainEditor.LoadSteps(trigger.Steps);
            _altEditor.LoadSteps(trigger.AltSteps);
            _mainEditor.Enabled = true;
            _altEditor.Enabled = true;
        }
        else
        {
            _wordBox.Enabled = false;
            _firstOfSeries.Enabled = false;
            _wordBox.Text = string.Empty;
            _firstOfSeries.Checked = false;
            _mainEditor.LoadSteps(new List<ActionStep>());
            _altEditor.LoadSteps(new List<ActionStep>());
            _mainEditor.Enabled = false;
            _altEditor.Enabled = false;
        }

        _syncing = false;
    }

    private void AddTrigger()
    {
        SaveCurrentEditor();
        _triggers.Add(new TriggerMapping { Word = "New trigger" });
        RefreshTriggerList(keepSelection: false);
        _triggerList.SelectedIndex = ListCount - 1;
        _wordBox.Focus();
        _wordBox.SelectAll();
    }

    private void RemoveTrigger()
    {
        if (IsBookendIndex(_currentIndex) || _currentIndex < 2)
        {
            return;
        }

        var triggerIndex = _currentIndex - 2;
        if (triggerIndex < 0 || triggerIndex >= _triggers.Count)
        {
            return;
        }

        _triggers.RemoveAt(triggerIndex);
        _currentIndex = -1;
        RefreshTriggerList(keepSelection: false);
        ShowTrigger(_triggerList.SelectedIndex);
    }

    private void CollectNamesFromTriggers()
    {
        foreach (var trigger in new[] { _begin, _end }.Concat(_triggers))
        {
            foreach (var step in trigger.Steps.Concat(trigger.AltSteps))
            {
                if (!string.IsNullOrWhiteSpace(step.ObsScene) && !_scenes.Contains(step.ObsScene, StringComparer.OrdinalIgnoreCase))
                {
                    _scenes.Add(step.ObsScene);
                }

                if (!string.IsNullOrWhiteSpace(step.ObsSource) && !_sources.Contains(step.ObsSource, StringComparer.OrdinalIgnoreCase))
                {
                    _sources.Add(step.ObsSource);
                }
            }
        }
    }

    private ObsConnectionOptions ReadObsOptions()
    {
        return new ObsConnectionOptions
        {
            Host = string.IsNullOrWhiteSpace(_obsHostBox.Text) ? ObsConnectionOptions.DefaultHost : _obsHostBox.Text.Trim(),
            Port = (int)_obsPortBox.Value,
            Password = string.IsNullOrEmpty(_obsPasswordBox.Text) ? null : _obsPasswordBox.Text
        };
    }

    private async Task TestConnectionAsync()
    {
        _obsStatus.Text = "Connecting to OBS…";
        try
        {
            _obs.Configure(ReadObsOptions());
            var info = await _obs.TestConnectionAsync();
            _scenes.Clear();
            _scenes.AddRange(info.Scenes);
            _sources.Clear();
            _sources.AddRange(info.Sources);
            CollectNamesFromTriggers();
            _obsStatus.ForeColor = Color.FromArgb(20, 90, 40);
            _obsStatus.Text = info.Summary;
        }
        catch (Exception ex)
        {
            _obsStatus.ForeColor = Color.FromArgb(140, 40, 40);
            _obsStatus.Text = ObsClient.FriendlyError(ex, ReadObsOptions().WebSocketUrl);
        }
    }

    private void ImportFromStreamDeck()
    {
        SaveCurrentEditor();
        using var sourceDialog = new StreamDeckImportSourceForm();
        if (sourceDialog.ShowDialog(this) != DialogResult.OK
            || sourceDialog.Kind == StreamDeckImportSourceKind.Cancel)
        {
            return;
        }

        StreamDeckImportResult result;
        switch (sourceDialog.Kind)
        {
            case StreamDeckImportSourceKind.ChooseFile:
                using (var file = new OpenFileDialog
                {
                    Title = "Choose a Stream Deck profile",
                    Filter = "Stream Deck profiles (*.streamDeckProfile;*.zip)|*.streamDeckProfile;*.zip|All files (*.*)|*.*"
                })
                {
                    if (file.ShowDialog(this) != DialogResult.OK)
                    {
                        return;
                    }

                    result = StreamDeckProfileImporter.ImportFromPath(file.FileName);
                }
                break;
            case StreamDeckImportSourceKind.ChooseFolder:
                using (var folder = new FolderBrowserDialog
                {
                    Description = "Choose a Stream Deck profile folder (for example a .sdProfile directory, or ProfilesV2)",
                    UseDescriptionForTitle = true
                })
                {
                    if (folder.ShowDialog(this) != DialogResult.OK)
                    {
                        return;
                    }

                    result = StreamDeckProfileImporter.ImportFromFolder(folder.SelectedPath);
                }
                break;
            default:
                result = StreamDeckProfileImporter.ImportFromDefaultLocations();
                break;
        }

        if (result.MultiActions.Count == 0)
        {
            var dump = MessageBox.Show(
                this,
                "No multi-actions were found. Save a diagnostic text dump that you can send back so the mapping can be checked?",
                "CueScript",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (dump == DialogResult.Yes)
            {
                SaveDiagnostic(result);
            }

            return;
        }

        using var dialog = new StreamDeckImportForm(result);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        foreach (var pick in dialog.Picks.Where(item => item.Selected))
        {
            var word = pick.TriggerWord.Trim();
            var trigger = _triggers.FirstOrDefault(item =>
                string.Equals(item.Word, word, StringComparison.OrdinalIgnoreCase));
            if (trigger is null)
            {
                trigger = new TriggerMapping { Word = word };
                _triggers.Add(trigger);
            }

            if (pick.AssignToAlt)
            {
                trigger.AltSteps = pick.Action.ToActionSteps();
            }
            else
            {
                trigger.Steps = pick.Action.ToActionSteps();
                if (pick.Action.AltSteps.Count > 0)
                {
                    trigger.AltSteps = pick.Action.ToAltActionSteps();
                }
            }

            trigger.ClearLegacyActionFields();
        }

        CollectNamesFromTriggers();
        RefreshTriggerList(keepSelection: false);
        var importedWord = dialog.Picks.FirstOrDefault(item => item.Selected)?.TriggerWord;
        if (!string.IsNullOrWhiteSpace(importedWord))
        {
            var index = _triggers.FindIndex(item =>
                string.Equals(item.Word, importedWord, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                _triggerList.SelectedIndex = index;
            }
        }
    }

    private void SaveDiagnostic(StreamDeckImportResult result)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Export what I found",
            Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
            FileName = "CueScript-streamdeck-import.txt"
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            File.WriteAllText(dialog.FileName, result.FormatDiagnosticDump());
        }
    }

    private void TryAccept()
    {
        SaveCurrentEditor();
        var triggers = new List<TriggerMapping>();
        foreach (var trigger in _triggers)
        {
            var word = trigger.Word.Trim();
            if (string.IsNullOrWhiteSpace(word)
                && trigger.Steps.Count == 0
                && trigger.AltSteps.Count == 0)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(word))
            {
                MessageBox.Show(this, "Every trigger needs a word or phrase.", "CueScript",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            trigger.Word = word;
            trigger.ClearLegacyActionFields();
            triggers.Add(trigger);
        }

        _begin.Word = "Begin";
        _begin.FirstOfSeries = false;
        _begin.ClearLegacyActionFields();
        _end.Word = "End";
        _end.FirstOfSeries = false;
        _end.ClearLegacyActionFields();

        Result = new AppConfig
        {
            WebPageUrl = string.IsNullOrWhiteSpace(_urlBox.Text) ? null : _urlBox.Text.Trim(),
            BulletinUrl = null,
            BulletinPageUrl = null,
            AutoAdvanceByTime = _autoAdvanceBox.Checked,
            CueListPath = _original.CueListPath,
            ImageBoardPath = _original.ImageBoardPath,
            Board = _original.Board,
            DelaySeconds = (int)_delayBox.Value,
            Obs = ReadObsOptions(),
            Triggers = triggers,
            Begin = _begin,
            End = _end,
            LoadedFromPath = _original.LoadedFromPath,
            Cameras = _cameras.Select(camera => camera.Clone()).ToList(),
            Mixer = new MixerSettings { Ip = _mixerIpBox.Text.Trim(), Port = _mixerPort },
            Timeouts = (_original.Timeouts ?? new TimeoutSettings()).Clone(),
            Theme = _themeBox.SelectedIndex == 1 ? "light" : "dark",
            Window = _original.Window,
            NameRecordings = _nameRecordingsBox.Checked,
            RecordingNameFormat = string.IsNullOrWhiteSpace(_recordingFormatBox.Text) ? RecordingNaming.DefaultFormat : _recordingFormatBox.Text.Trim(),
            RecordingStopWarningSeconds = (int)_recordingStopWarningBox.Value,
            McpEnabled = _mcpEnabledBox.Checked,
            McpPort = (int)_mcpPortBox.Value,
            McpToken = string.IsNullOrWhiteSpace(_mcpTokenBox.Text) ? null : _mcpTokenBox.Text.Trim()
        };
        DialogResult = DialogResult.OK;
        Close();
    }

    private static TriggerMapping CloneTrigger(TriggerMapping trigger)
    {
        return new TriggerMapping
        {
            Word = trigger.Word,
            FirstOfSeries = trigger.FirstOfSeries,
            Steps = trigger.Steps.Select(step => step.Clone()).ToList(),
            AltSteps = trigger.AltSteps.Select(step => step.Clone()).ToList()
        };
    }
}

internal sealed class StepListEditor : Panel
{
    private readonly ListBox _list = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Func<IReadOnlyList<string>> _scenes;
    private readonly Func<IReadOnlyList<string>> _sources;
    private List<ActionStep> _steps = new();
    private readonly Func<IReadOnlyList<CameraDevice>>? _cameras;
    private readonly Func<ActionStep, Task>? _testRunner;

    public event EventHandler? Changed;

    public List<ActionStep> Steps => _steps.Select(step => step.Clone()).ToList();

    public StepListEditor(
        string title,
        Func<IReadOnlyList<string>> scenes,
        Func<IReadOnlyList<string>> sources,
        Func<IReadOnlyList<CameraDevice>>? cameras = null,
        Func<ActionStep, Task>? testRunner = null)
    {
        _scenes = scenes;
        _sources = sources;
        _cameras = cameras;
        _testRunner = testRunner;
        var label = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 26, Text = title, Font = Theme.UiFont(10.5f, FontStyle.Bold), Tag = "card-title" };
        var add = new FlatButton { Text = "Add", AutoSize = true };
        var menu = BuildAddMenu();
        add.Click += (_, _) => menu.Show(add, new Point(0, add.Height));
        var edit = new FlatButton { Text = "Edit", AutoSize = true };
        edit.Click += (_, _) => EditSelected();
        var remove = new FlatButton { Text = "Remove", AutoSize = true };
        remove.Click += (_, _) => RemoveSelected();
        var up = new FlatButton { Text = "Up", AutoSize = true };
        up.Click += (_, _) => MoveSelected(-1);
        var down = new FlatButton { Text = "Down", AutoSize = true };
        down.Click += (_, _) => MoveSelected(1);
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(0, 6, 0, 0)
        };
        buttons.Controls.Add(add);
        buttons.Controls.Add(edit);
        buttons.Controls.Add(remove);
        buttons.Controls.Add(up);
        buttons.Controls.Add(down);

        _list.DoubleClick += (_, _) => EditSelected();
        Controls.Add(_list);
        Controls.Add(buttons);
        Controls.Add(label);
    }

    public void LoadSteps(IEnumerable<ActionStep> steps)
    {
        _steps = steps.Select(step => step.Clone()).ToList();
        RebuildList();
    }

    private void RebuildList(int selected = -1)
    {
        var index = selected >= 0 ? selected : _list.SelectedIndex;
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var step in _steps)
        {
            _list.Items.Add(step.Describe());
        }

        _list.EndUpdate();
        if (_steps.Count > 0)
        {
            _list.SelectedIndex = Math.Clamp(index, 0, _steps.Count - 1);
        }
    }

    private ContextMenuStrip BuildAddMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Switch OBS program scene…", null, (_, _) => AddAndEdit(new ActionStep
        {
            Type = ActionStepType.Obs,
            ObsAction = ObsActionType.SetCurrentProgramScene
        }));
        menu.Items.Add("Switch OBS preview scene…", null, (_, _) => AddAndEdit(new ActionStep
        {
            Type = ActionStepType.Obs,
            ObsAction = ObsActionType.SetCurrentPreviewScene
        }));
        menu.Items.Add("Studio mode transition", null, (_, _) => AddReady(new ActionStep
        {
            Type = ActionStepType.Obs,
            ObsAction = ObsActionType.TriggerStudioModeTransition
        }));
        menu.Items.Add("Show OBS source…", null, (_, _) => AddAndEdit(new ActionStep
        {
            Type = ActionStepType.Obs,
            ObsAction = ObsActionType.ShowSource
        }));
        menu.Items.Add("Hide OBS source…", null, (_, _) => AddAndEdit(new ActionStep
        {
            Type = ActionStepType.Obs,
            ObsAction = ObsActionType.HideSource
        }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Start streaming", null, (_, _) => AddReady(new ActionStep
        {
            Type = ActionStepType.Obs,
            ObsAction = ObsActionType.StartStream
        }));
        menu.Items.Add("Stop streaming", null, (_, _) => AddReady(new ActionStep
        {
            Type = ActionStepType.Obs,
            ObsAction = ObsActionType.StopStream
        }));
        menu.Items.Add("Start recording", null, (_, _) => AddReady(new ActionStep
        {
            Type = ActionStepType.Obs,
            ObsAction = ObsActionType.StartRecord
        }));
        menu.Items.Add("Stop recording", null, (_, _) => AddReady(new ActionStep
        {
            Type = ActionStepType.Obs,
            ObsAction = ObsActionType.StopRecord
        }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open a file, program, or URL…", null, (_, _) => AddAndEdit(new ActionStep
        {
            Type = ActionStepType.Open
        }));
        menu.Items.Add("Delay…", null, (_, _) => AddAndEdit(new ActionStep
        {
            Type = ActionStepType.Delay,
            Seconds = 1
        }));
        menu.Items.Add("PowerShell script…", null, (_, _) => AddAndEdit(new ActionStep
        {
            Type = ActionStepType.PowerShell
        }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Camera…", null, (_, _) => AddAndEdit(new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraAction = CameraAction.PresetCall
        }));
        menu.Items.Add("Mixer…", null, (_, _) => AddAndEdit(new ActionStep
        {
            Type = ActionStepType.Mixer,
            MixerChannel = 1,
            MixerMuteGroup = 1
        }));
        return menu;
    }

    private StepEditForm CreateStepDialog(ActionStep step)
    {
        return new StepEditForm(step, _scenes(), _sources(), _cameras) { TestRunner = _testRunner };
    }

    private void AddAndEdit(ActionStep step)
    {
        using var dialog = CreateStepDialog(step);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            _steps.Add(dialog.Result);
            RebuildList(_steps.Count - 1);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void AddReady(ActionStep step)
    {
        _steps.Add(step);
        RebuildList(_steps.Count - 1);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void EditSelected()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _steps.Count)
        {
            return;
        }

        using var dialog = CreateStepDialog(_steps[_list.SelectedIndex]);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            _steps[_list.SelectedIndex] = dialog.Result;
            RebuildList(_list.SelectedIndex);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RemoveSelected()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _steps.Count)
        {
            return;
        }

        _steps.RemoveAt(_list.SelectedIndex);
        RebuildList();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void MoveSelected(int delta)
    {
        var index = _list.SelectedIndex;
        var next = index + delta;
        if (index < 0 || next < 0 || next >= _steps.Count)
        {
            return;
        }

        (_steps[index], _steps[next]) = (_steps[next], _steps[index]);
        RebuildList(next);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed partial class SettingsForm
{
    private async Task TestDeviceStepAsync(ActionStep step)
    {
        if (step.Type == ActionStepType.Camera)
        {
            await CameraClient.ExecuteAsync(
                step,
                _cameras,
                _ => { },
                CancellationToken.None,
                TimeSpan.FromSeconds((_original.Timeouts ?? new TimeoutSettings()).CameraHttpSeconds));
            return;
        }

        if (step.Type == ActionStepType.Mixer)
        {
            await MixerClient.ExecuteAsync(
                step,
                new MixerSettings { Ip = _mixerIpBox.Text.Trim(), Port = _mixerPort },
                _ => { },
                CancellationToken.None,
                _original.Timeouts);
        }
    }

    private void EditDevices()
    {
        SaveCurrentEditor();
        using var dialog = new DevicesForm(_cameras, _mixerIpBox.Text, _mixerPort);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _cameras = dialog.Cameras;
            _mixerIpBox.Text = dialog.MixerIp;
            _mixerPort = dialog.MixerPort;
        }
    }

    private void OpenScriptMaker()
    {
        SaveCurrentEditor();
        var seconds = (_original.Timeouts ?? new TimeoutSettings()).CameraHttpSeconds;
        using var dialog = new ScriptMakerForm(_cameras, _mixerIpBox.Text.Trim(), TestDeviceStepAsync, _mixerPort, seconds);
        dialog.ShowDialog(this);
    }

    private void OpenCameraTypes()
    {
        SaveCurrentEditor();
        var seconds = (_original.Timeouts ?? new TimeoutSettings()).CameraHttpSeconds;
        var folder = CameraProfileCatalog.FolderFor(_original.LoadedFromPath, AppContext.BaseDirectory);
        using var dialog = new CameraTypesForm(folder, _cameras, TimeSpan.FromSeconds(seconds < 1 ? TimeoutSettings.DefaultCameraHttpSeconds : seconds));
        dialog.ShowDialog(this);
    }
}
