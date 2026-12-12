using CueScript;

namespace CueScript.App;

/// <summary>Camera list (name, type, IP, login) and the mixer IP.</summary>
internal sealed class DevicesForm : Form
{
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        RowHeadersVisible = false
    };

    private readonly TextBox _mixerIp = new() { Width = 180 };
    private readonly NumericUpDown _mixerPort = new() { Width = 70, Minimum = 1, Maximum = 65535 };

    public List<CameraDevice> Cameras { get; private set; } = new();

    public string MixerIp { get; private set; } = string.Empty;

    public int MixerPort { get; private set; } = MixerSettings.DefaultPort;

    public DevicesForm(IReadOnlyList<CameraDevice> cameras, string mixerIp, int mixerPort = MixerSettings.DefaultPort)
    {
        Load += (_, _) => { Theme.Apply(this); DialogChrome.Apply(this); };
        Text = "Cameras and mixer";
        Width = 980;
        Height = 500;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10.5F);
        MinimizeBox = false;
        ShowInTaskbar = false;

        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = "Name" });
        var type = new DataGridViewComboBoxColumn { Name = "type", HeaderText = "Type", DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton };
        foreach (var profile in CameraProfileCatalog.Active.Profiles)
        {
            type.Items.Add(profile.Name);
        }

        foreach (var camera in cameras)
        {
            var shown = CameraType.Canonical(camera.Type);
            if (shown.Length > 0 && !type.Items.Contains(shown))
            {
                type.Items.Add(shown);
            }
        }

        _grid.Columns.Add(type);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ip", HeaderText = "IP address" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "port", HeaderText = "Port" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "address", HeaderText = "Address" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "user", HeaderText = "User" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "password", HeaderText = "Password" });
        _grid.DataError += (_, e) => e.ThrowException = false;

        foreach (var camera in cameras)
        {
            var port = camera.Port is >= 1 and <= 65535 ? camera.Port : CameraDevice.DefaultHttpPort;
            var shown = CameraType.Canonical(camera.Type);
            _grid.Rows.Add(
                camera.Name,
                shown.Length == 0 ? CameraType.PTZOptics : shown,
                camera.Ip,
                port.ToString(),
                camera.Address?.ToString() ?? "",
                camera.User ?? "",
                camera.Password ?? "");
        }

        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty)
            {
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _grid.CellValueChanged += (_, e) => ApplyProfilePort(e.RowIndex, e.ColumnIndex);

        _mixerIp.Text = mixerIp;
        _mixerPort.Value = mixerPort is >= 1 and <= 65535 ? mixerPort : MixerSettings.DefaultPort;

        var add = new FlatButton { Text = "Add camera", AutoSize = true };
        add.Click += (_, _) => _grid.Rows.Add("New camera", CameraType.PTZOptics, "", CameraDevice.DefaultHttpPort.ToString(), "", "", "");
        var remove = new FlatButton { Text = "Remove camera", AutoSize = true };
        remove.Click += (_, _) =>
        {
            if (_grid.CurrentRow is { IsNewRow: false } row)
            {
                _grid.Rows.Remove(row);
            }
        };
        var rowButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        rowButtons.Controls.Add(add);
        rowButtons.Controls.Add(remove);

        var mixerRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
        mixerRow.Controls.Add(new Label { Text = "Soundcraft Ui mixer IP:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
        mixerRow.Controls.Add(_mixerIp);
        mixerRow.Controls.Add(new Label { Text = "Port:", AutoSize = true, Margin = new Padding(12, 6, 8, 0) });
        mixerRow.Controls.Add(_mixerPort);
        mixerRow.Controls.Add(new Label
        {
            Text = "Mixer control is untested on a real Ui16.",
            AutoSize = true,
            ForeColor = Color.FromArgb(140, 70, 0),
            Margin = new Padding(12, 6, 0, 0)
        });

        var note = new Label
        {
            Dock = DockStyle.Top,
            Height = 120,
            AutoSize = false,
            Padding = new Padding(8),
            Text = "Logins are saved in config.json next to the app, the same way as the OBS password. " +
                   "Fomaku cameras do not use a login. Digest profiles, such as PTZOptics, send the user and password on this row. " +
                   "VISCA does not use a login. Port 80 is left off an HTTP URL. " +
                   "VISCA over IP defaults to UDP port 52381, and VISCA TCP defaults to port 5678. " +
                   "Address is the VISCA camera number from 1 to 7. Leave it blank to use the profile default."
        };

        var ok = new FlatButton { Text = "OK", AutoSize = true };
        ok.Click += (_, _) => Accept();
        var cancel = new FlatButton { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(8)
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        Controls.Add(_grid);
        Controls.Add(rowButtons);
        Controls.Add(mixerRow);
        Controls.Add(buttons);
        Controls.Add(note);
    }

    private void Accept()
    {
        _grid.EndEdit();
        var cameras = new List<CameraDevice>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            var name = Convert.ToString(row.Cells["name"].Value)?.Trim() ?? "";
            if (name.Length == 0)
            {
                continue;
            }

            var typeText = CameraType.Canonical(Convert.ToString(row.Cells["type"].Value));
            if (!TryParseAddress(row.Cells["address"].Value, out var address, out var addressError))
            {
                MessageBox.Show(this, "Camera \"" + name + "\": " + addressError, "Cameras and mixer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var profile = CameraProfileCatalog.Active.Find(typeText);
            if (address is < 1 or > 7 && profile is { IsVisca: true })
            {
                MessageBox.Show(this, "Camera \"" + name + "\": VISCA camera address must be from 1 to 7.", "Cameras and mixer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            cameras.Add(new CameraDevice
            {
                Name = name,
                Type = typeText.Length == 0 ? CameraType.PTZOptics : typeText,
                Ip = Convert.ToString(row.Cells["ip"].Value)?.Trim() ?? "",
                Port = ParsePort(row.Cells["port"].Value, profile?.DefaultPort ?? CameraDevice.DefaultHttpPort),
                User = NullIfEmpty(Convert.ToString(row.Cells["user"].Value)),
                Password = NullIfEmpty(Convert.ToString(row.Cells["password"].Value)),
                Address = address
            });
        }

        Cameras = cameras;
        MixerIp = _mixerIp.Text.Trim();
        MixerPort = (int)_mixerPort.Value;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void ApplyProfilePort(int rowIndex, int columnIndex)
    {
        if (rowIndex < 0 || columnIndex < 0 || _grid.Columns[columnIndex].Name != "type")
        {
            return;
        }

        var row = _grid.Rows[rowIndex];
        var profile = CameraProfileCatalog.Active.Find(Convert.ToString(row.Cells["type"].Value));
        if (profile is null)
        {
            return;
        }

        var portText = Convert.ToString(row.Cells["port"].Value)?.Trim();
        if (string.IsNullOrEmpty(portText) || IsKnownDefaultPort(portText))
        {
            row.Cells["port"].Value = profile.DefaultPort.ToString();
        }
    }

    private static bool IsKnownDefaultPort(string text)
    {
        if (!int.TryParse(text, out var port))
        {
            return true;
        }

        if (port is 80 or 52381 or 5678 or 1259)
        {
            return true;
        }

        foreach (var profile in CameraProfileCatalog.Active.Profiles)
        {
            if (profile.DefaultPort == port)
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryParseAddress(object? value, out int? address, out string error)
    {
        address = null;
        error = string.Empty;
        var text = Convert.ToString(value)?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (!int.TryParse(text, out var number))
        {
            error = "Address must be a whole number, or blank.";
            return false;
        }

        address = number;
        return true;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static int ParsePort(object? value, int fallback)
    {
        var text = Convert.ToString(value)?.Trim();
        return int.TryParse(text, out var port) && port is >= 1 and <= 65535 ? port : fallback;
    }
}
