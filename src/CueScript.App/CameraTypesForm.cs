using CueScript;

namespace CueScript.App;

/// <summary>Lists built-in and user camera profiles, edits the user files, and sends one action to a configured camera.</summary>
internal sealed class CameraTypesForm : Form
{
    private readonly string _folder;
    private readonly IReadOnlyList<CameraDevice> _cameras;
    private readonly TimeSpan _timeout;
    private readonly List<CameraProfile> _profiles = new();
    private readonly ListBox _list = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly TextBox _name = new() { Width = 220 };
    private readonly ComboBox _protocol = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
    private readonly ComboBox _transport = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly NumericUpDown _port = new() { Width = 80, Minimum = 1, Maximum = 65535 };
    private readonly ComboBox _auth = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
    private readonly NumericUpDown _address = new() { Width = 60, Minimum = 1, Maximum = 7 };
    private readonly TextBox _notes = new() { Width = 460, Height = 44, Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly NumericUpDown _presetMin = new() { Width = 64, Minimum = 0, Maximum = 10000 };
    private readonly NumericUpDown _presetMax = new() { Width = 64, Minimum = 0, Maximum = 10000 };
    private readonly NumericUpDown _panMin = new() { Width = 64, Minimum = 0, Maximum = 10000 };
    private readonly NumericUpDown _panMax = new() { Width = 64, Minimum = 0, Maximum = 10000 };
    private readonly NumericUpDown _tiltMin = new() { Width = 64, Minimum = 0, Maximum = 10000 };
    private readonly NumericUpDown _tiltMax = new() { Width = 64, Minimum = 0, Maximum = 10000 };
    private readonly NumericUpDown _zoomMin = new() { Width = 64, Minimum = 0, Maximum = 10000 };
    private readonly NumericUpDown _zoomMax = new() { Width = 64, Minimum = 0, Maximum = 10000 };
    private readonly DataGridView _actions = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = true,
        AllowUserToDeleteRows = true,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        RowHeadersVisible = false
    };

    private readonly ComboBox _testCamera = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox _testAction = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly NumericUpDown _testPreset = new() { Width = 60, Minimum = 0, Maximum = 10000 };
    private readonly NumericUpDown _testPan = new() { Width = 60, Minimum = 0, Maximum = 10000, Value = 5 };
    private readonly NumericUpDown _testTilt = new() { Width = 60, Minimum = 0, Maximum = 10000, Value = 5 };
    private readonly NumericUpDown _testZoom = new() { Width = 60, Minimum = 0, Maximum = 10000, Value = 1 };
    private readonly NumericUpDown _testSeconds = new() { Width = 60, Minimum = 0, Maximum = 30, DecimalPlaces = 1 };
    private readonly Button _send = new FlatButton { Text = "Send", AutoSize = true };

    private bool _loadingList;
    private bool _loadingEditor;
    private bool _reverting;
    private bool _dirty;
    private int _shownIndex = -1;

    public CameraTypesForm(string folder, IReadOnlyList<CameraDevice> cameras, TimeSpan timeout)
    {
        _folder = folder;
        _cameras = cameras;
        _timeout = timeout;
        Text = "Camera types";
        Width = 1100;
        Height = 760;
        MinimumSize = new Size(900, 640);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10.5F);
        MinimizeBox = false;
        ShowInTaskbar = false;

        _protocol.Items.AddRange(["http", "visca"]);
        _transport.Items.AddRange(["udp-sony", "tcp-raw"]);
        _auth.Items.AddRange(["none", "digest"]);
        _protocol.SelectedIndexChanged += (_, _) =>
        {
            UpdateProtocolFields(adjustPort: !_loadingEditor);
            MarkDirty();
        };
        _transport.SelectedIndexChanged += (_, _) =>
        {
            UpdateProtocolFields(adjustPort: !_loadingEditor);
            MarkDirty();
        };
        _auth.SelectedIndexChanged += (_, _) => MarkDirty();
        _name.TextChanged += (_, _) => MarkDirty();
        _notes.TextChanged += (_, _) => MarkDirty();
        foreach (var box in new[] { _port, _address, _presetMin, _presetMax, _panMin, _panMax, _tiltMin, _tiltMax, _zoomMin, _zoomMax })
        {
            box.ValueChanged += (_, _) => MarkDirty();
        }

        _actions.Columns.Add(new DataGridViewTextBoxColumn { Name = "key", HeaderText = "Action key", FillWeight = 70 });
        _actions.Columns.Add(new DataGridViewTextBoxColumn { Name = "method", HeaderText = "Method", FillWeight = 40 });
        _actions.Columns.Add(new DataGridViewTextBoxColumn { Name = "template", HeaderText = "Command template", FillWeight = 220 });
        _actions.Columns.Add(new DataGridViewTextBoxColumn { Name = "stop", HeaderText = "Stop action", FillWeight = 70 });
        _actions.DataError += (_, e) => e.ThrowException = false;
        _actions.CellValueChanged += (_, _) =>
        {
            MarkDirty();
            RefreshTestActions();
        };
        _actions.UserDeletedRow += (_, _) =>
        {
            MarkDirty();
            RefreshTestActions();
        };
        _actions.RowsAdded += (_, _) =>
        {
            if (_loadingEditor)
            {
                return;
            }

            MarkDirty();
            RefreshTestActions();
        };

        var fields = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(8, 4, 8, 0)
        };
        fields.Controls.Add(Labeled("Name", _name));
        fields.Controls.Add(Labeled("Protocol", _protocol));
        fields.Controls.Add(Labeled("Transport", _transport));
        fields.Controls.Add(Labeled("Default port", _port));
        fields.Controls.Add(Labeled("Auth", _auth));
        fields.Controls.Add(Labeled("VISCA address", _address));
        fields.Controls.Add(Labeled("Notes", _notes));
        fields.Controls.Add(Labeled("Preset", RangePair(_presetMin, _presetMax)));
        fields.Controls.Add(Labeled("Pan speed", RangePair(_panMin, _panMax)));
        fields.Controls.Add(Labeled("Tilt speed", RangePair(_tiltMin, _tiltMax)));
        fields.Controls.Add(Labeled("Zoom speed", RangePair(_zoomMin, _zoomMax)));

        var help = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 62,
            Padding = new Padding(8, 4, 8, 4),
            Text = "One row per command. Leave the action key blank to add another command to the same action. " +
                   "Stop is the action that runs when a move has a duration. " +
                   "HTTP placeholders: {ip} {port} {host} {preset} {panSpeed} {tiltSpeed} {zoomSpeed} {user} {password} {panPosition} {tiltPosition} {address}. " +
                   "VISCA byte placeholders: {address} {preset} {panSpeed} {tiltSpeed} {zoomSpeed} {zoomTele} {zoomWide}."
        };

        var right = new Panel { Dock = DockStyle.Fill };
        right.Controls.Add(_actions);
        right.Controls.Add(help);
        right.Controls.Add(fields);

        var add = new FlatButton { Text = "Add", AutoSize = true };
        add.Click += (_, _) => AddProfile();
        var duplicate = new FlatButton { Text = "Duplicate", AutoSize = true };
        duplicate.Click += (_, _) => Duplicate();
        var delete = new FlatButton { Text = "Delete", AutoSize = true };
        delete.Click += (_, _) => DeleteCurrent();
        var listButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        listButtons.Controls.Add(add);
        listButtons.Controls.Add(duplicate);
        listButtons.Controls.Add(delete);

        var folderLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(8, 8, 8, 0),
            Text = "User profiles are files in " + _folder + ". Saving a built-in writes a file that replaces it. Delete that file to restore the built-in."
        };

        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(_list);
        left.Controls.Add(listButtons);
        left.Controls.Add(folderLabel);
        _list.SelectedIndexChanged += (_, _) => OnListSelected();

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);

        var test = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8), WrapContents = true };
        test.Controls.Add(new Label { Text = "Test", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 8, 12, 0) });
        test.Controls.Add(Labeled("Camera", _testCamera));
        test.Controls.Add(Labeled("Action", _testAction));
        test.Controls.Add(Labeled("Preset", _testPreset));
        test.Controls.Add(Labeled("Pan", _testPan));
        test.Controls.Add(Labeled("Tilt", _testTilt));
        test.Controls.Add(Labeled("Zoom", _testZoom));
        test.Controls.Add(Labeled("Seconds", _testSeconds));
        _send.Click += (_, _) => _ = SendTestAsync();
        test.Controls.Add(_send);
        if (_cameras.Count == 0)
        {
            _testCamera.Items.Add("Add a camera under Cameras and mixer first");
            _testCamera.SelectedIndex = 0;
            _testCamera.Enabled = false;
            _send.Enabled = false;
        }
        else
        {
            foreach (var camera in _cameras)
            {
                _testCamera.Items.Add(camera.Name + "  (" + camera.Type + ", " + camera.Ip + ")");
            }

            _testCamera.SelectedIndex = 0;
        }

        var save = new FlatButton { Text = "Save profile", AutoSize = true };
        save.Click += (_, _) => TrySaveCurrent();
        var import = new FlatButton { Text = "Import…", AutoSize = true };
        import.Click += (_, _) => Import();
        var export = new FlatButton { Text = "Export…", AutoSize = true };
        export.Click += (_, _) => Export();
        var close = new FlatButton { Text = "Close", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(8)
        };
        buttons.Controls.Add(close);
        buttons.Controls.Add(save);
        buttons.Controls.Add(export);
        buttons.Controls.Add(import);
        CancelButton = close;

        Controls.Add(split);
        Controls.Add(test);
        Controls.Add(buttons);
        Load += (_, _) =>
        {
            Theme.Apply(this);
            DialogChrome.Apply(this);
            split.SplitterDistance = Math.Min(300, Math.Max(220, ClientSize.Width / 4));
        };
        FormClosing += (_, e) =>
        {
            if (!_dirty)
            {
                return;
            }

            var answer = MessageBox.Show(this, "Save changes to this camera profile?", "Camera types", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel || (answer == DialogResult.Yes && !TrySaveCurrent()))
            {
                e.Cancel = true;
            }
        };

        Reload(null);
    }

    private void OnListSelected()
    {
        if (_loadingList || _reverting)
        {
            return;
        }

        var next = _list.SelectedIndex;
        if (next == _shownIndex)
        {
            return;
        }

        var previous = _shownIndex;
        var nextName = next >= 0 && next < _profiles.Count ? _profiles[next].Name : null;
        if (_dirty)
        {
            var answer = MessageBox.Show(this, "Save changes to this camera profile?", "Camera types", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel || (answer == DialogResult.Yes && !TrySaveCurrent()))
            {
                Revert(previous);
                return;
            }

            if (answer == DialogResult.No)
            {
                _dirty = false;
            }
        }

        if (nextName is null)
        {
            return;
        }

        var index = IndexOf(nextName);
        if (index < 0)
        {
            return;
        }

        if (_list.SelectedIndex != index)
        {
            _list.SelectedIndex = index;
            return;
        }

        Show(index, dirty: false);
    }

    private void Revert(int index)
    {
        if (index < 0 || index >= _list.Items.Count)
        {
            return;
        }

        _reverting = true;
        _list.SelectedIndex = index;
        _reverting = false;
    }

    private void AddProfile()
    {
        if (!ConfirmLeave())
        {
            return;
        }

        var profile = Blank();
        _profiles.Add(profile);
        _loadingList = true;
        _list.Items.Add(Caption(profile));
        _list.SelectedIndex = _profiles.Count - 1;
        _loadingList = false;
        Show(_profiles.Count - 1, dirty: true);
    }

    private void Duplicate()
    {
        if (_shownIndex < 0)
        {
            return;
        }

        if (!ConfirmLeave())
        {
            return;
        }

        var source = _profiles[Math.Clamp(_shownIndex, 0, _profiles.Count - 1)];
        var copy = source.Clone();
        copy.Name = Unique(Shorten(source.Name + " copy"));
        _profiles.Add(copy);
        _loadingList = true;
        _list.Items.Add(Caption(copy));
        _list.SelectedIndex = _profiles.Count - 1;
        _loadingList = false;
        Show(_profiles.Count - 1, dirty: true);
    }

    private void DeleteCurrent()
    {
        if (_shownIndex < 0 || _shownIndex >= _profiles.Count)
        {
            return;
        }

        var profile = _profiles[_shownIndex];
        if (profile.BuiltIn && string.IsNullOrWhiteSpace(profile.SourcePath))
        {
            MessageBox.Show(this, "Built-in profiles stay in the app. Duplicate one to make a copy you can delete.", "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (MessageBox.Show(this, "Delete camera profile \"" + profile.Name + "\"?", "Camera types", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(profile.SourcePath))
            {
                CameraProfileCatalog.Delete(profile);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var name = profile.Name;
        _dirty = false;
        if (!string.IsNullOrWhiteSpace(profile.SourcePath))
        {
            Reload(name);
            return;
        }

        _profiles.RemoveAt(_shownIndex);
        FillList(_profiles.Count == 0 ? null : _profiles[Math.Clamp(_shownIndex, 0, _profiles.Count - 1)].Name);
    }

    private void Import()
    {
        if (!ConfirmLeave())
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "Import camera profile",
            Filter = "Camera profile (*.json)|*.json"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        CameraProfile profile;
        try
        {
            profile = CameraProfile.Parse(File.ReadAllText(dialog.FileName));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var existing = _profiles.FirstOrDefault(item => string.Equals(item.Name, profile.Name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            var replacesBuiltIn = existing.BuiltIn && string.IsNullOrWhiteSpace(existing.SourcePath);
            var question = replacesBuiltIn
                ? "This replaces the built-in profile \"" + profile.Name + "\". A camera-types file will override it. Continue?"
                : "Replace the existing profile \"" + profile.Name + "\"?";
            if (MessageBox.Show(this, question, "Camera types", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
        }

        if (!WriteProfile(profile, existing?.SourcePath))
        {
            return;
        }

        _dirty = false;
        Reload(profile.Name);
    }

    private void Export()
    {
        var profile = ReadEditor();
        if (profile is null)
        {
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "Export camera profile",
            Filter = "Camera profile (*.json)|*.json",
            FileName = CameraProfileCatalog.FileNameFor(profile.Name),
            InitialDirectory = Directory.Exists(_folder) ? _folder : Environment.GetFolderPath(Environment.SpecialFolder.Personal)
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, profile.ToJson());
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        MessageBox.Show(this, "Saved " + dialog.FileName, "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private bool ConfirmLeave()
    {
        if (!_dirty)
        {
            return true;
        }

        var answer = MessageBox.Show(this, "Save changes to this camera profile?", "Camera types", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (answer == DialogResult.Cancel)
        {
            return false;
        }

        if (answer == DialogResult.No)
        {
            _dirty = false;
            return true;
        }

        return TrySaveCurrent();
    }

    private bool TrySaveCurrent()
    {
        if (_shownIndex < 0 || _shownIndex >= _profiles.Count)
        {
            return false;
        }

        var profile = ReadEditor();
        if (profile is null)
        {
            return false;
        }

        if (!WriteProfile(profile, _profiles[_shownIndex].SourcePath))
        {
            return false;
        }

        var name = profile.Name;
        _dirty = false;
        Reload(name);
        return true;
    }

    private bool WriteProfile(CameraProfile profile, string? previousPath)
    {
        try
        {
            var path = CameraProfileCatalog.Save(_folder, profile);
            if (!string.IsNullOrWhiteSpace(previousPath)
                && !string.Equals(Path.GetFullPath(previousPath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)
                && File.Exists(previousPath))
            {
                File.Delete(previousPath);
            }

            RemoveOtherDefinitions(path, profile.Name);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    private void RemoveOtherDefinitions(string keptPath, string profileName)
    {
        if (!Directory.Exists(_folder))
        {
            return;
        }

        var kept = Path.GetFullPath(keptPath);
        foreach (var file in Directory.GetFiles(_folder, "*.json"))
        {
            if (string.Equals(Path.GetFullPath(file), kept, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var other = CameraProfile.Parse(File.ReadAllText(file));
                if (string.Equals(other.Name, profileName, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(file);
                }
            }
            catch (CameraProfileException)
            {
            }
            catch (IOException)
            {
            }
        }
    }

    private void Reload(string? selectName)
    {
        var catalog = CameraProfileCatalog.Load(_folder);
        CameraProfileCatalog.Active = catalog;
        _profiles.Clear();
        foreach (var profile in catalog.Profiles)
        {
            _profiles.Add(Snapshot(profile));
        }

        _dirty = false;
        FillList(selectName);
    }

    private void FillList(string? selectName)
    {
        _loadingList = true;
        _list.Items.Clear();
        var index = 0;
        for (var i = 0; i < _profiles.Count; i++)
        {
            _list.Items.Add(Caption(_profiles[i]));
            if (selectName is not null && string.Equals(_profiles[i].Name, selectName, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
            }
        }

        _loadingList = false;
        if (_list.Items.Count == 0)
        {
            _shownIndex = -1;
            return;
        }

        if (_list.SelectedIndex == index)
        {
            Show(index, dirty: false);
        }
        else
        {
            _list.SelectedIndex = index;
        }
    }

    private void Show(int index, bool dirty)
    {
        if (index < 0 || index >= _profiles.Count)
        {
            return;
        }

        _shownIndex = index;
        LoadEditor(_profiles[index]);
        _dirty = dirty;
    }

    private void LoadEditor(CameraProfile profile)
    {
        _loadingEditor = true;
        _name.Text = profile.Name;
        SelectItem(_protocol, profile.Protocol, 0);
        SelectItem(_transport, profile.Transport, 0);
        _port.Value = profile.DefaultPort is >= 1 and <= 65535 ? profile.DefaultPort : 80;
        SelectItem(_auth, profile.Auth, 0);
        _address.Value = profile.CameraAddress is >= 1 and <= 7 ? profile.CameraAddress : 1;
        _notes.Text = profile.Notes ?? string.Empty;
        SetNumber(_presetMin, profile.Ranges.PresetMin);
        SetNumber(_presetMax, profile.Ranges.PresetMax);
        SetNumber(_panMin, profile.Ranges.PanSpeedMin);
        SetNumber(_panMax, profile.Ranges.PanSpeedMax);
        SetNumber(_tiltMin, profile.Ranges.TiltSpeedMin);
        SetNumber(_tiltMax, profile.Ranges.TiltSpeedMax);
        SetNumber(_zoomMin, profile.Ranges.ZoomSpeedMin);
        SetNumber(_zoomMax, profile.Ranges.ZoomSpeedMax);
        _actions.Rows.Clear();
        foreach (var pair in profile.Actions)
        {
            if (pair.Value.Commands.Count == 0)
            {
                _actions.Rows.Add(pair.Key, "GET", "", pair.Value.Stop ?? "");
                continue;
            }

            var first = true;
            foreach (var command in pair.Value.Commands)
            {
                _actions.Rows.Add(
                    first ? pair.Key : "",
                    string.IsNullOrWhiteSpace(command.Method) ? "GET" : command.Method,
                    command.Template,
                    first ? pair.Value.Stop ?? "" : "");
                first = false;
            }
        }

        UpdateProtocolFields(adjustPort: false);
        FitTestRanges(profile);
        _loadingEditor = false;
        RefreshTestActions();
    }

    private CameraProfile? ReadEditor()
    {
        _actions.EndEdit();
        var protocol = Convert.ToString(_protocol.SelectedItem) ?? "http";
        var visca = string.Equals(protocol, "visca", StringComparison.OrdinalIgnoreCase);
        var profile = new CameraProfile
        {
            Name = _name.Text,
            Protocol = protocol,
            Transport = visca ? Convert.ToString(_transport.SelectedItem) : null,
            DefaultPort = (int)_port.Value,
            Auth = visca ? "none" : Convert.ToString(_auth.SelectedItem) ?? "none",
            CameraAddress = (int)_address.Value,
            Notes = string.IsNullOrWhiteSpace(_notes.Text) ? null : _notes.Text.Trim(),
            Ranges = new CameraRanges
            {
                PresetMin = (int)_presetMin.Value,
                PresetMax = (int)_presetMax.Value,
                PanSpeedMin = (int)_panMin.Value,
                PanSpeedMax = (int)_panMax.Value,
                TiltSpeedMin = (int)_tiltMin.Value,
                TiltSpeedMax = (int)_tiltMax.Value,
                ZoomSpeedMin = (int)_zoomMin.Value,
                ZoomSpeedMax = (int)_zoomMax.Value
            },
            Actions = ReadActions()
        };
        var errors = CameraProfileValidator.Validate(profile);
        if (errors.Count > 0)
        {
            MessageBox.Show(this, string.Join(Environment.NewLine, errors), "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }

        return profile;
    }

    private Dictionary<string, CameraActionDefinition> ReadActions()
    {
        var actions = new Dictionary<string, CameraActionDefinition>(StringComparer.OrdinalIgnoreCase);
        string? currentKey = null;
        foreach (DataGridViewRow row in _actions.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var key = Convert.ToString(row.Cells["key"].Value)?.Trim() ?? "";
            var method = Convert.ToString(row.Cells["method"].Value)?.Trim() ?? "";
            var template = Convert.ToString(row.Cells["template"].Value)?.Trim() ?? "";
            var stop = Convert.ToString(row.Cells["stop"].Value)?.Trim() ?? "";
            if (key.Length == 0 && template.Length == 0 && stop.Length == 0)
            {
                continue;
            }

            var continues = key.Length == 0 || (currentKey is not null && key.Equals(currentKey, StringComparison.OrdinalIgnoreCase));
            if (continues && currentKey is not null && actions.TryGetValue(currentKey, out var existing))
            {
                existing.Commands.Add(new CameraCommandTemplate { Method = method.Length == 0 ? "GET" : method, Template = template });
                if (existing.Stop is null && stop.Length > 0)
                {
                    existing.Stop = stop;
                }

                continue;
            }

            currentKey = key.Length == 0 ? "action" : key;
            actions[currentKey] = new CameraActionDefinition
            {
                Stop = stop.Length == 0 ? null : stop,
                Commands = [new CameraCommandTemplate { Method = method.Length == 0 ? "GET" : method, Template = template }]
            };
        }

        return actions;
    }

    private async Task SendTestAsync()
    {
        var profile = ReadEditor();
        if (profile is null)
        {
            return;
        }

        if (_cameras.Count == 0 || _testCamera.SelectedIndex < 0 || _testCamera.SelectedIndex >= _cameras.Count)
        {
            MessageBox.Show(this, "Add a camera under Cameras and mixer, then pick it here.", "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var key = Convert.ToString(_testAction.SelectedItem);
        if (string.IsNullOrWhiteSpace(key))
        {
            MessageBox.Show(this, "Choose an action to send.", "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var camera = _cameras[_testCamera.SelectedIndex].Clone();
        camera.Type = profile.Name;
        if (string.IsNullOrWhiteSpace(camera.Ip))
        {
            MessageBox.Show(this, "Camera \"" + camera.Name + "\" has no IP address.", "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var step = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = camera.Name,
            CameraAction = string.Equals(key, "absolute", StringComparison.OrdinalIgnoreCase) ? CameraAction.Absolute : CameraAction.PresetCall,
            Preset = (int)_testPreset.Value,
            PanSpeed = (int)_testPan.Value,
            TiltSpeed = (int)_testTilt.Value,
            ZoomSpeed = (int)_testZoom.Value,
            Seconds = (double)_testSeconds.Value,
            PanPositionHex = "0000",
            TiltPositionHex = "0000"
        };

        try
        {
            UseWaitCursor = true;
            _send.Enabled = false;
            var lines = new List<string>();
            await CameraClient.ExecuteProfileActionAsync(key, step, camera, profile, lines.Add, CancellationToken.None, _timeout);
            MessageBox.Show(this, string.Join(Environment.NewLine, lines), "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Camera types", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _send.Enabled = _cameras.Count > 0;
            UseWaitCursor = false;
        }
    }

    private void RefreshTestActions()
    {
        if (_loadingEditor)
        {
            return;
        }

        var selected = Convert.ToString(_testAction.SelectedItem);
        var keys = new List<string>();
        foreach (DataGridViewRow row in _actions.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var key = Convert.ToString(row.Cells["key"].Value)?.Trim();
            if (!string.IsNullOrEmpty(key) && !keys.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                keys.Add(key);
            }
        }

        _testAction.Items.Clear();
        foreach (var key in keys)
        {
            _testAction.Items.Add(key);
        }

        var index = selected is null ? -1 : _testAction.FindStringExact(selected);
        _testAction.SelectedIndex = index >= 0 ? index : _testAction.Items.Count > 0 ? 0 : -1;
    }

    private void UpdateProtocolFields(bool adjustPort)
    {
        var visca = string.Equals(Convert.ToString(_protocol.SelectedItem), "visca", StringComparison.OrdinalIgnoreCase);
        _transport.Enabled = visca;
        _auth.Enabled = !visca;
        if (!visca)
        {
            return;
        }

        if (_auth.SelectedIndex != 0)
        {
            _auth.SelectedIndex = 0;
        }

        if (!adjustPort)
        {
            return;
        }

        var udp = !string.Equals(Convert.ToString(_transport.SelectedItem), "tcp-raw", StringComparison.OrdinalIgnoreCase);
        var port = (int)_port.Value;
        if (port is 80 or 52381 or 5678 or 1259)
        {
            _port.Value = udp ? 52381 : 5678;
        }
    }

    private void FitTestRanges(CameraProfile profile)
    {
        Fit(_testPreset, profile.Ranges.PresetMin, profile.Ranges.PresetMax);
        Fit(_testPan, profile.Ranges.PanSpeedMin, profile.Ranges.PanSpeedMax);
        Fit(_testTilt, profile.Ranges.TiltSpeedMin, profile.Ranges.TiltSpeedMax);
        Fit(_testZoom, profile.Ranges.ZoomSpeedMin, profile.Ranges.ZoomSpeedMax);
    }

    private static void Fit(NumericUpDown box, int min, int max)
    {
        if (min > max)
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

    private void MarkDirty()
    {
        if (!_loadingEditor)
        {
            _dirty = true;
        }
    }

    private int IndexOf(string name)
    {
        for (var i = 0; i < _profiles.Count; i++)
        {
            if (string.Equals(_profiles[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private string Unique(string seed)
    {
        var name = Shorten(seed);
        var n = 2;
        while (IndexOf(name) >= 0)
        {
            var suffix = " " + n.ToString();
            var room = CameraProfile.NameMaxLength - suffix.Length;
            var basis = Shorten(seed);
            if (basis.Length > room)
            {
                basis = basis.Substring(0, Math.Max(1, room)).TrimEnd();
            }

            name = basis + suffix;
            n++;
        }

        return name;
    }

    private static string Shorten(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length <= CameraProfile.NameMaxLength
            ? trimmed
            : trimmed.Substring(0, CameraProfile.NameMaxLength).TrimEnd();
    }

    private CameraProfile Blank()
    {
        var profile = new CameraProfile
        {
            Name = Unique("New camera"),
            Protocol = "http",
            DefaultPort = 80,
            Auth = "none",
            CameraAddress = 1,
            Actions = new Dictionary<string, CameraActionDefinition>(StringComparer.OrdinalIgnoreCase)
            {
                ["presetRecall"] = new()
                {
                    Commands = [new CameraCommandTemplate { Method = "GET", Template = "http://{host}/preset?n={preset}" }]
                }
            }
        };
        return profile;
    }

    private static CameraProfile Snapshot(CameraProfile profile)
    {
        var copy = profile.Clone();
        copy.BuiltIn = profile.BuiltIn;
        copy.SourcePath = profile.SourcePath;
        copy.OverridesBuiltIn = profile.OverridesBuiltIn;
        return copy;
    }

    private static string Caption(CameraProfile profile)
    {
        var kind = profile.BuiltIn && string.IsNullOrWhiteSpace(profile.SourcePath)
            ? "built-in"
            : profile.OverridesBuiltIn ? "overrides built-in" : "user";
        return profile.Name + "  (" + kind + ", " + profile.Protocol + ")";
    }

    private static Control Labeled(string text, Control control)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 16, 4) };
        panel.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
        panel.Controls.Add(control);
        return panel;
    }

    private static Control RangePair(NumericUpDown min, NumericUpDown max)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        panel.Controls.Add(min);
        panel.Controls.Add(new Label { Text = "to", AutoSize = true, Margin = new Padding(4, 6, 4, 0) });
        panel.Controls.Add(max);
        return panel;
    }

    private static void SelectItem(ComboBox box, string? value, int fallback)
    {
        var index = value is null ? -1 : box.Items.IndexOf(value);
        box.SelectedIndex = index >= 0 ? index : box.Items.Count == 0 ? -1 : fallback;
    }

    private static void SetNumber(NumericUpDown box, int value)
    {
        box.Value = Math.Clamp(value, (int)box.Minimum, (int)box.Maximum);
    }
}
