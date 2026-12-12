using CueScript;

namespace CueScript.App;

internal sealed partial class StepEditForm : Form
{
    private readonly ActionStep _step;
    private readonly ComboBox? _obsActionBox;
    private readonly ComboBox? _sceneBox;
    private readonly ComboBox? _sourceBox;
    private readonly TextBox? _pathBox;
    private readonly TextBox? _argumentsBox;
    private readonly NumericUpDown? _secondsBox;
    private readonly CheckBox? _endEarlyBox;
    private readonly TextBox? _scriptBox;
    private readonly TextBox? _commandBox;
    private readonly Func<IReadOnlyList<CameraDevice>>? _cameras;
    private readonly CheckedListBox? _cameraChecks;
    private readonly ComboBox? _cameraActionBox;
    private readonly NumericUpDown? _presetBox;
    private readonly ComboBox? _directionBox;
    private readonly NumericUpDown? _panSpeedBox;
    private readonly NumericUpDown? _tiltSpeedBox;
    private readonly NumericUpDown? _zoomSpeedBox;
    private readonly NumericUpDown? _moveSecondsBox;
    private readonly TextBox? _panPosBox;
    private readonly TextBox? _tiltPosBox;
    private readonly ComboBox? _mixerActionBox;
    private readonly NumericUpDown? _mixerChannelBox;
    private readonly NumericUpDown? _mixerLevelBox;
    private readonly NumericUpDown? _mixerGroupBox;
    private readonly NumericUpDown? _fadeSecondsBox;
    private readonly TextBox? _showBox;
    private readonly TextBox? _snapshotBox;
    private readonly Dictionary<Control, Label> _rowLabels = new();
    private readonly ToolTip _tip = new();

    public ActionStep Result { get; private set; }

    public StepEditForm(
        ActionStep step,
        IReadOnlyList<string> scenes,
        IReadOnlyList<string> sources,
        Func<IReadOnlyList<CameraDevice>>? cameras = null)
    {
        Load += (_, _) => { Theme.Apply(this); DialogChrome.Apply(this); };
        _cameras = cameras;
        _step = step.Clone();
        Result = _step;
        Text = "Edit step";
        Width = 640;
        Height = 320;
        MinimumSize = new Size(520, 260);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10.5F);
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(12),
            AutoSize = true
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var row = 0;
        void AddRow(string label, Control control)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 8, 0) }, 0, row);
            control.Dock = DockStyle.Fill;
            control.Margin = new Padding(0, 4, 0, 4);
            layout.Controls.Add(control, 1, row);
            _rowLabels[control] = (Label)layout.GetControlFromPosition(0, row)!;
            row++;
        }

        switch (step.Type)
        {
            case ActionStepType.Obs:
                _obsActionBox = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    DisplayMember = "Label",
                    ValueMember = "Value",
                    DataSource = ObsActionNames.All
                        .Where(item => item.Value != ObsActionType.None)
                        .Select(item => new Choice(item.Value, item.Label))
                        .ToList()
                };
                _obsActionBox.SelectedValue = step.ObsAction == ObsActionType.None
                    ? ObsActionType.SetCurrentProgramScene
                    : step.ObsAction;
                _sceneBox = EditableCombo(scenes, step.ObsScene);
                _sourceBox = EditableCombo(sources, step.ObsSource);
                AddRow("OBS action:", _obsActionBox);
                AddRow("Scene:", _sceneBox);
                AddRow("Source (show/hide):", _sourceBox);
                break;
            case ActionStepType.Open:
                _pathBox = new TextBox { Text = step.Path ?? string.Empty };
                _argumentsBox = new TextBox { Text = step.Arguments ?? string.Empty };
                var pathRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true };
                pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                pathRow.Controls.Add(_pathBox, 0, 0);
                var browse = new FlatButton { Text = "Browse…", AutoSize = true };
                browse.Click += (_, _) => BrowseOpenPath();
                pathRow.Controls.Add(browse, 1, 0);
                AddRow("File, program, or URL:", pathRow);
                AddRow("Arguments (optional):", _argumentsBox);
                layout.Controls.Add(new Label
                {
                    Text = "For a .bat file, the working folder is the bat’s folder, and the window is hidden.",
                    AutoSize = true,
                    ForeColor = Color.FromArgb(80, 80, 80)
                }, 1, row);
                row++;
                break;
            case ActionStepType.Delay:
                Width = 760;
                MinimumSize = new Size(720, 260);
                _secondsBox = new NumericUpDown
                {
                    DecimalPlaces = 2,
                    Minimum = 0,
                    Maximum = 3600,
                    Increment = 0.25M,
                    Width = 110,
                    Anchor = AnchorStyles.Left,
                    Value = (decimal)Math.Clamp(step.Seconds, 0, 3600)
                };
                _endEarlyBox = new CheckBox
                {
                    Text = "End early if I move to another item",
                    AutoSize = true,
                    Anchor = AnchorStyles.Left,
                    Checked = step.EndEarlyOnLeave,
                    Margin = new Padding(12, 6, 0, 0)
                };
                _tip.SetToolTip(_endEarlyBox,
                    "If you move the highlight to a different item while this delay is waiting, the wait stops and the next steps run immediately. Switching Main and Alt on this same item does not count. Exported .bat and .ps1 scripts still wait the full time.");
                var delayRow = new TableLayoutPanel
                {
                    ColumnCount = 2,
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Dock = DockStyle.Fill,
                    MinimumSize = new Size(200, 34),
                    Margin = new Padding(0)
                };
                delayRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
                delayRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                delayRow.Controls.Add(_secondsBox, 0, 0);
                delayRow.Controls.Add(_endEarlyBox, 1, 0);
                AddRow("Delay (seconds):", delayRow);
                break;
            case ActionStepType.PowerShell:
                _scriptBox = new TextBox { Text = step.ScriptPath ?? string.Empty };
                _commandBox = new TextBox { Text = step.Command ?? string.Empty, Multiline = true, Height = 80 };
                var scriptRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true };
                scriptRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                scriptRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                scriptRow.Controls.Add(_scriptBox, 0, 0);
                var browseScript = new FlatButton { Text = "Browse…", AutoSize = true };
                browseScript.Click += (_, _) => BrowseScript();
                scriptRow.Controls.Add(browseScript, 1, 0);
                AddRow("Script path (.ps1):", scriptRow);
                AddRow("Or inline command:", _commandBox);
                break;
            case ActionStepType.Camera:
                Height = 560;
        AutoScroll = true;
                _cameraChecks = new CheckedListBox { Height = 80, CheckOnClick = true };
                foreach (var camera in Cameras())
                {
                    var selected = IsSelectedCamera(step, camera.Name);
                    _cameraChecks.Items.Add(camera.Name + "  (" + camera.Type + ", " + camera.Ip + ")", selected);
                }

                _cameraActionBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                _presetBox = Num(step.Preset, CameraProtocol.PresetMinimum, CameraProtocol.PresetMaximum, 0);
                _directionBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                foreach (var direction in Enum.GetValues<PanTiltDirection>())
                {
                    _directionBox.Items.Add(new DirectionChoice(direction, CameraProtocol.DirectionLabel(direction)));
                }

                _directionBox.SelectedIndex = (int)step.Direction;
                _panSpeedBox = Num(step.PanSpeed == 0 ? 5 : step.PanSpeed, CameraProtocol.FomakuSpeedMinimum, CameraProtocol.FomakuPanSpeedMaximum, 0);
                _tiltSpeedBox = Num(step.TiltSpeed == 0 ? 5 : step.TiltSpeed, CameraProtocol.PtzTiltSpeedMinimum, CameraProtocol.PtzTiltSpeedMaximum, 0);
                _zoomSpeedBox = Num(step.ZoomSpeed, CameraProtocol.FomakuSpeedMinimum, CameraProtocol.FomakuZoomSpeedMaximum, 0);
                _moveSecondsBox = Num((decimal)step.Seconds, 0, 600, 1);
                _panPosBox = new TextBox { Text = step.PanPositionHex ?? "0000" };
                _tiltPosBox = new TextBox { Text = step.TiltPositionHex ?? "0000" };
                AddRow("Cameras (tick one or more):", _cameraChecks);
                AddRow("Action:", _cameraActionBox);
                AddRow("Preset number:", _presetBox);
                AddRow("Direction:", _directionBox);
                AddRow("Pan speed:", _panSpeedBox);
                AddRow("Tilt speed:", _tiltSpeedBox);
                AddRow("Zoom speed:", _zoomSpeedBox);
                AddRow("Move for (seconds), then stop:", _moveSecondsBox);
                AddRow("Pan position (4 hex digits):", _panPosBox);
                AddRow("Tilt position (4 hex digits):", _tiltPosBox);
                _cameraChecks.ItemCheck += (_, _) => BeginInvoke(UpdateCameraActionChoices);
                _cameraActionBox.SelectedIndexChanged += (_, _) => UpdateCameraRows();
                FillCameraActions(step.CameraAction);
                UpdateCameraRows();
                _tip.SetToolTip(_cameraActionBox, CameraProtocol.FomakuUntestedNote);
                break;
            case ActionStepType.Mixer:
                Height = 460;
                _mixerActionBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                foreach (var item in MixerChoices())
                {
                    _mixerActionBox.Items.Add(item);
                }

                SelectMixerAction(step.MixerAction);
                _mixerChannelBox = Num(step.MixerChannel < 1 ? 1 : step.MixerChannel, 1, 24, 0);
                _mixerLevelBox = Num((decimal)Math.Clamp(step.MixerLevel, 0, 1), 0, 1, 2);
                _mixerGroupBox = Num(step.MixerMuteGroup < 1 ? 1 : step.MixerMuteGroup, 1, 6, 0);
                _fadeSecondsBox = Num((decimal)step.Seconds, 0, 600, 1);
                _showBox = new TextBox { Text = step.MixerShow ?? string.Empty };
                _snapshotBox = new TextBox { Text = step.MixerSnapshot ?? string.Empty };
                AddRow("Mixer action:", _mixerActionBox);
                AddRow("Input channel (1 = first channel):", _mixerChannelBox);
                AddRow("Level (0 to 1):", _mixerLevelBox);
                AddRow("Fade over (seconds):", _fadeSecondsBox);
                AddRow("Mute group (1-6):", _mixerGroupBox);
                AddRow("Show name:", _showBox);
                AddRow("Snapshot name:", _snapshotBox);
                layout.Controls.Add(new Label
                {
                    Text = "Mixer control is untested on a real Ui16. Channel 1 is sent as i.0.",
                    AutoSize = true,
                    ForeColor = Color.FromArgb(140, 70, 0)
                }, 1, row);
                row++;
                _mixerActionBox.SelectedIndexChanged += (_, _) => UpdateMixerRows();
                UpdateMixerRows();
                break;
            default:
                layout.Controls.Add(new Label
                {
                    Text = step.Describe(),
                    AutoSize = true,
                    Dock = DockStyle.Fill
                }, 0, 0);
                layout.SetColumnSpan(layout.GetControlFromPosition(0, 0)!, 2);
                break;
        }

        var ok = new FlatButton { Text = "OK", AutoSize = true };
        ok.Click += (_, _) => Accept();
        var cancel = new FlatButton { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        AcceptButton = ok;
        CancelButton = cancel;
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 12)
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        if (step.Type is ActionStepType.Camera or ActionStepType.Mixer)
        {
            var test = new FlatButton { Text = "Test now", AutoSize = true };
            test.Click += async (_, _) => await TestNowAsync();
            buttons.Controls.Add(test);
        }

        Controls.Add(layout);
        Controls.Add(buttons);
    }

    private static ComboBox EditableCombo(IReadOnlyList<string> items, string? current)
    {
        var combo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            AutoCompleteMode = AutoCompleteMode.SuggestAppend,
            AutoCompleteSource = AutoCompleteSource.ListItems
        };
        foreach (var item in items.Where(name => !string.IsNullOrWhiteSpace(name))
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
        {
            combo.Items.Add(item);
        }

        if (!string.IsNullOrWhiteSpace(current) && !combo.Items.Cast<string>().Contains(current, StringComparer.OrdinalIgnoreCase))
        {
            combo.Items.Add(current);
        }

        combo.Text = current ?? string.Empty;
        return combo;
    }

    private void BrowseOpenPath()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose a file or program to open",
            Filter = "Programs and files (*.bat;*.cmd;*.exe;*.lnk;*.*)|*.bat;*.cmd;*.exe;*.lnk;*.*|All files (*.*)|*.*",
            FileName = _pathBox?.Text
        };
        if (dialog.ShowDialog(this) == DialogResult.OK && _pathBox is not null)
        {
            _pathBox.Text = dialog.FileName;
        }
    }

    private void BrowseScript()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose a PowerShell script",
            Filter = "PowerShell (*.ps1)|*.ps1|All files (*.*)|*.*",
            FileName = _scriptBox?.Text
        };
        if (dialog.ShowDialog(this) == DialogResult.OK && _scriptBox is not null)
        {
            _scriptBox.Text = dialog.FileName;
        }
    }

    private void Accept()
    {
        switch (_step.Type)
        {
            case ActionStepType.Obs:
                _step.ObsAction = _obsActionBox?.SelectedValue is ObsActionType action
                    ? action
                    : ObsActionType.SetCurrentProgramScene;
                _step.ObsScene = NullIfEmpty(_sceneBox?.Text);
                _step.ObsSource = NullIfEmpty(_sourceBox?.Text);
                if (_step.ObsAction is ObsActionType.SetCurrentProgramScene or ObsActionType.SetCurrentPreviewScene
                    && string.IsNullOrWhiteSpace(_step.ObsScene))
                {
                    MessageBox.Show(this, "Enter or pick an OBS scene name.", "CueScript",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (_step.ObsAction is ObsActionType.ShowSource or ObsActionType.HideSource
                    && (string.IsNullOrWhiteSpace(_step.ObsScene) || string.IsNullOrWhiteSpace(_step.ObsSource)))
                {
                    MessageBox.Show(this, "Show/hide source needs both a scene and a source name.", "CueScript",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                break;
            case ActionStepType.Open:
                _step.Path = NullIfEmpty(_pathBox?.Text);
                _step.Arguments = NullIfEmpty(_argumentsBox?.Text);
                if (string.IsNullOrWhiteSpace(_step.Path))
                {
                    MessageBox.Show(this, "Enter a file, program, or URL to open.", "CueScript",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                break;
            case ActionStepType.Delay:
                _step.Seconds = _secondsBox is null ? 0 : (double)_secondsBox.Value;
                _step.EndEarlyOnLeave = _endEarlyBox?.Checked == true;
                break;
            case ActionStepType.PowerShell:
                _step.ScriptPath = NullIfEmpty(_scriptBox?.Text);
                _step.Command = NullIfEmpty(_commandBox?.Text);
                if (string.IsNullOrWhiteSpace(_step.ScriptPath) && string.IsNullOrWhiteSpace(_step.Command))
                {
                    MessageBox.Show(this, "Enter a script path or an inline PowerShell command.", "CueScript",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                break;
            case ActionStepType.Camera:
                if (!ReadCamera())
                {
                    return;
                }

                break;
            case ActionStepType.Mixer:
                ReadMixer();
                break;
        }

        Result = _step;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record Choice(ObsActionType Value, string Label);
}

internal sealed partial class StepEditForm
{
    /// <summary>Optional: set by the caller so Test now can run the step against the devices in Settings.</summary>
    public Func<ActionStep, Task>? TestRunner { get; set; }

    private IReadOnlyList<CameraDevice> Cameras() => _cameras?.Invoke() ?? Array.Empty<CameraDevice>();

    private static bool IsSelectedCamera(ActionStep step, string name)
    {
        if (step.CameraNames is { Count: > 0 })
        {
            return step.CameraNames.Contains(name, StringComparer.OrdinalIgnoreCase);
        }

        return string.Equals(step.CameraName, name, StringComparison.OrdinalIgnoreCase);
    }

    private static NumericUpDown Num(decimal value, decimal min, decimal max, int decimals) => new()
    {
        DecimalPlaces = decimals,
        Minimum = min,
        Maximum = max,
        Increment = decimals > 0 ? 0.05M : 1M,
        Value = Math.Clamp(value, min, max)
    };

    private IEnumerable<string> SelectedCameraTypes()
    {
        if (_cameraChecks is null)
        {
            yield break;
        }

        var cameras = Cameras();
        foreach (int index in _cameraChecks.CheckedIndices)
        {
            if (index < cameras.Count)
            {
                yield return cameras[index].Type;
            }
        }
    }

    private void UpdateCameraActionChoices()
    {
        var current = _cameraActionBox?.SelectedItem is CameraChoice choice ? choice.Value : _step.CameraAction;
        FillCameraActions(current);
        UpdateCameraRows();
    }

    private void FillCameraActions(CameraAction current)
    {
        if (_cameraActionBox is null)
        {
            return;
        }

        var profiles = SelectedProfiles();
        var hideAbsolute = profiles.Count > 0 && profiles.All(profile => !profile.TryGetAction("absolute", out _));
        _cameraActionBox.Items.Clear();
        _cameraActionBox.Items.Add(new CameraChoice(CameraAction.PresetCall, "Go to preset"));
        _cameraActionBox.Items.Add(new CameraChoice(CameraAction.PresetSet, "Save current position as preset"));
        _cameraActionBox.Items.Add(new CameraChoice(CameraAction.PanTilt, "Pan/tilt for a time, then stop"));
        _cameraActionBox.Items.Add(new CameraChoice(CameraAction.ZoomIn, "Zoom in for a time, then stop"));
        _cameraActionBox.Items.Add(new CameraChoice(CameraAction.ZoomOut, "Zoom out for a time, then stop"));
        if (!hideAbsolute)
        {
            _cameraActionBox.Items.Add(new CameraChoice(CameraAction.Absolute, "Absolute position"));
        }

        _cameraActionBox.Items.Add(new CameraChoice(CameraAction.Home, "Home"));
        _cameraActionBox.Items.Add(new CameraChoice(CameraAction.Stop, "Stop"));

        var index = 0;
        for (var i = 0; i < _cameraActionBox.Items.Count; i++)
        {
            if (_cameraActionBox.Items[i] is CameraChoice item && item.Value == current)
            {
                index = i;
            }
        }

        _cameraActionBox.SelectedIndex = _cameraActionBox.Items.Count == 0 ? -1 : index;
    }

    private CameraAction CurrentCameraAction() =>
        _cameraActionBox?.SelectedItem is CameraChoice choice ? choice.Value : CameraAction.PresetCall;

    private void SetRowVisible(Control? control, bool visible)
    {
        if (control is null)
        {
            return;
        }

        control.Visible = visible;
        if (_rowLabels.TryGetValue(control, out var label))
        {
            label.Visible = visible;
        }
    }

    private void UpdateCameraRows()
    {
        var action = CurrentCameraAction();
        var profiles = SelectedProfiles();
        var hideTilt = profiles.Count > 0 && profiles.Any(profile => !profile.UsesPlaceholder("tiltSpeed"));
        var preset = action is CameraAction.PresetCall or CameraAction.PresetSet;
        var pan = action == CameraAction.PanTilt;
        var zoom = action is CameraAction.ZoomIn or CameraAction.ZoomOut;
        var abs = action == CameraAction.Absolute;
        SetRowVisible(_presetBox, preset);
        SetRowVisible(_directionBox, pan);
        SetRowVisible(_panSpeedBox, pan || abs);
        SetRowVisible(_tiltSpeedBox, (pan || abs) && !hideTilt);
        SetRowVisible(_zoomSpeedBox, zoom);
        SetRowVisible(_moveSecondsBox, pan || zoom);
        SetRowVisible(_panPosBox, abs);
        SetRowVisible(_tiltPosBox, abs);
        ApplySpeedLimits(profiles);
        if (_cameraActionBox is not null)
        {
            var note = profiles.FirstOrDefault(profile => profile.Name == CameraType.Fomaku)?.Notes
                ?? profiles.FirstOrDefault()?.Notes
                ?? CameraProtocol.FomakuUntestedNote;
            _tip.SetToolTip(_cameraActionBox, note);
        }
    }

    private List<CameraProfile> SelectedProfiles()
    {
        var profiles = new List<CameraProfile>();
        foreach (var type in SelectedCameraTypes().Distinct())
        {
            var profile = CameraProfileCatalog.Active.Find(type);
            if (profile is not null)
            {
                profiles.Add(profile);
            }
        }

        return profiles;
    }

    private void ApplySpeedLimits(List<CameraProfile> profiles)
    {
        if (profiles.Count == 0)
        {
            return;
        }

        FitRange(_presetBox, profiles.Max(profile => profile.Ranges.PresetMin), profiles.Min(profile => profile.Ranges.PresetMax));
        FitRange(_panSpeedBox, profiles.Max(profile => profile.Ranges.PanSpeedMin), profiles.Min(profile => profile.Ranges.PanSpeedMax));
        FitRange(_tiltSpeedBox, profiles.Max(profile => profile.Ranges.TiltSpeedMin), profiles.Min(profile => profile.Ranges.TiltSpeedMax));
        FitRange(_zoomSpeedBox, profiles.Max(profile => profile.Ranges.ZoomSpeedMin), profiles.Min(profile => profile.Ranges.ZoomSpeedMax));
    }

    private static void FitRange(NumericUpDown? box, int min, int max)
    {
        if (box is null || min > max)
        {
            return;
        }

        var low = (decimal)min;
        var high = (decimal)max;
        var value = Math.Clamp(box.Value, low, high);
        if (high > box.Maximum)
        {
            box.Maximum = high;
        }

        if (low < box.Minimum)
        {
            box.Minimum = low;
        }

        box.Value = value;
        box.Minimum = low;
        box.Maximum = high;
        box.Value = Math.Clamp(value, box.Minimum, box.Maximum);
    }

    private void UpdateMixerRows()
    {
        var action = CurrentMixerAction();
        var channel = action is MixerAction.MuteChannel or MixerAction.UnmuteChannel or MixerAction.SetChannelLevel or MixerAction.FadeChannel;
        var level = action is MixerAction.SetChannelLevel or MixerAction.FadeChannel or MixerAction.SetMasterLevel;
        SetRowVisible(_mixerChannelBox, channel);
        SetRowVisible(_mixerLevelBox, level);
        SetRowVisible(_fadeSecondsBox, action == MixerAction.FadeChannel);
        SetRowVisible(_mixerGroupBox, action is MixerAction.MuteGroupOn or MixerAction.MuteGroupOff);
        SetRowVisible(_showBox, action is MixerAction.LoadShow or MixerAction.LoadSnapshot);
        SetRowVisible(_snapshotBox, action == MixerAction.LoadSnapshot);
    }

    private MixerAction CurrentMixerAction() =>
        _mixerActionBox?.SelectedItem is MixerChoice choice ? choice.Value : MixerAction.MuteChannel;

    private void SelectMixerAction(MixerAction action)
    {
        if (_mixerActionBox is null)
        {
            return;
        }

        for (var i = 0; i < _mixerActionBox.Items.Count; i++)
        {
            if (_mixerActionBox.Items[i] is MixerChoice choice && choice.Value == action)
            {
                _mixerActionBox.SelectedIndex = i;
                return;
            }
        }

        if (_mixerActionBox.Items.Count > 0)
        {
            _mixerActionBox.SelectedIndex = 0;
        }
    }

    private static IEnumerable<MixerChoice> MixerChoices()
    {
        yield return new MixerChoice(MixerAction.MuteChannel, "Mute input channel");
        yield return new MixerChoice(MixerAction.UnmuteChannel, "Unmute input channel");
        yield return new MixerChoice(MixerAction.SetChannelLevel, "Set channel fader level");
        yield return new MixerChoice(MixerAction.FadeChannel, "Fade channel to a level");
        yield return new MixerChoice(MixerAction.SetMasterLevel, "Set master level");
        yield return new MixerChoice(MixerAction.MuteGroupOn, "Turn mute group on");
        yield return new MixerChoice(MixerAction.MuteGroupOff, "Turn mute group off");
        yield return new MixerChoice(MixerAction.LoadShow, "Load show");
        yield return new MixerChoice(MixerAction.LoadSnapshot, "Load snapshot");
    }

    private async Task TestNowAsync()
    {
        if (TestRunner is null)
        {
            MessageBox.Show(this, "Test is not available here.", "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var before = _step.Clone();
        if (_step.Type == ActionStepType.Camera)
        {
            if (!ReadCamera())
            {
                return;
            }
        }
        else
        {
            ReadMixer();
        }

        var testStep = _step.Clone();
        try
        {
            UseWaitCursor = true;
            await TestRunner(testStep);
            MessageBox.Show(this, "Test sent: " + testStep.Describe(), "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Test failed: " + ex.Message, "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private bool ReadCamera()
    {
        var names = new List<string>();
        var cameras = Cameras();
        if (_cameraChecks is not null)
        {
            foreach (int index in _cameraChecks.CheckedIndices)
            {
                if (index < cameras.Count)
                {
                    names.Add(cameras[index].Name);
                }
            }
        }

        if (names.Count == 0)
        {
            MessageBox.Show(this, "Tick at least one camera.", "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        _step.CameraNames = names;
        _step.CameraName = names[0];
        _step.CameraAction = CurrentCameraAction();
        _step.Preset = _presetBox is null ? 0 : (int)_presetBox.Value;
        _step.Direction = _directionBox?.SelectedItem is DirectionChoice direction ? direction.Value : PanTiltDirection.Left;
        _step.PanSpeed = _panSpeedBox is null ? 0 : (int)_panSpeedBox.Value;
        _step.TiltSpeed = _tiltSpeedBox is null ? 0 : (int)_tiltSpeedBox.Value;
        _step.ZoomSpeed = _zoomSpeedBox is null ? 0 : (int)_zoomSpeedBox.Value;
        if (_step.CameraAction is CameraAction.PanTilt or CameraAction.ZoomIn or CameraAction.ZoomOut)
        {
            _step.Seconds = _moveSecondsBox is null ? 0 : (double)_moveSecondsBox.Value;
        }

        if (_step.CameraAction == CameraAction.Absolute)
        {
            try
            {
                _step.PanPositionHex = CameraProtocol.NormalizeHex(_panPosBox?.Text);
                _step.TiltPositionHex = CameraProtocol.NormalizeHex(_tiltPosBox?.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "CueScript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        if (_step.CameraAction == CameraAction.PresetSet)
        {
            var answer = MessageBox.Show(
                this,
                "Saving preset " + _step.Preset + " replaces the position stored in that preset on the camera. Continue?",
                "Save preset",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
            {
                return false;
            }
        }

        return true;
    }

    private void ReadMixer()
    {
        _step.MixerAction = CurrentMixerAction();
        _step.MixerChannel = _mixerChannelBox is null ? 1 : (int)_mixerChannelBox.Value;
        _step.MixerLevel = _mixerLevelBox is null ? 0 : (double)_mixerLevelBox.Value;
        _step.MixerMuteGroup = _mixerGroupBox is null ? 1 : (int)_mixerGroupBox.Value;
        if (_step.MixerAction == MixerAction.FadeChannel)
        {
            _step.Seconds = _fadeSecondsBox is null ? 0 : (double)_fadeSecondsBox.Value;
        }

        _step.MixerShow = NullIfEmpty(_showBox?.Text);
        _step.MixerSnapshot = NullIfEmpty(_snapshotBox?.Text);
    }

    private sealed record CameraChoice(CameraAction Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record DirectionChoice(PanTiltDirection Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record MixerChoice(MixerAction Value, string Label)
    {
        public override string ToString() => Label;
    }
}
