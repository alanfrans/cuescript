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
        Width = 860;
        Height = 460;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10.5F);
        MinimizeBox = false;
        ShowInTaskbar = false;

        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = "Name" });
        var type = new DataGridViewComboBoxColumn { Name = "type", HeaderText = "Type" };
        type.Items.AddRange("Fomaku", "PTZOptics");
        _grid.Columns.Add(type);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ip", HeaderText = "IP address" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "port", HeaderText = "HTTP port" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "user", HeaderText = "User (PTZOptics)" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "password", HeaderText = "Password (PTZOptics)" });

        foreach (var camera in cameras)
        {
            var port = camera.Port is >= 1 and <= 65535 ? camera.Port : CameraDevice.DefaultHttpPort;
            _grid.Rows.Add(camera.Name, camera.Type.ToString(), camera.Ip, port.ToString(), camera.User ?? "", camera.Password ?? "");
        }

        _mixerIp.Text = mixerIp;
        _mixerPort.Value = mixerPort is >= 1 and <= 65535 ? mixerPort : MixerSettings.DefaultPort;

        var add = new FlatButton { Text = "Add camera", AutoSize = true };
        add.Click += (_, _) => _grid.Rows.Add("New camera", "PTZOptics", "", CameraDevice.DefaultHttpPort.ToString(), "", "");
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
            Height = 88,
            AutoSize = false,
            Padding = new Padding(8),
            Text = "Logins are saved in config.json next to the app, the same way as the OBS password. " +
                   "Fomako cameras do not use a login. Leave user and password blank unless a camera asks for them. " +
                   "HTTP port 80 is left off the camera URL. Mixer port 80 is left off the websocket URL."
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

            var typeText = Convert.ToString(row.Cells["type"].Value) ?? "PTZOptics";
            cameras.Add(new CameraDevice
            {
                Name = name,
                Type = string.Equals(typeText, "Fomaku", StringComparison.OrdinalIgnoreCase) ? CameraType.Fomaku : CameraType.PTZOptics,
                Ip = Convert.ToString(row.Cells["ip"].Value)?.Trim() ?? "",
                Port = ParsePort(row.Cells["port"].Value, CameraDevice.DefaultHttpPort),
                User = NullIfEmpty(Convert.ToString(row.Cells["user"].Value)),
                Password = NullIfEmpty(Convert.ToString(row.Cells["password"].Value))
            });
        }

        Cameras = cameras;
        MixerIp = _mixerIp.Text.Trim();
        MixerPort = (int)_mixerPort.Value;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static int ParsePort(object? value, int fallback)
    {
        var text = Convert.ToString(value)?.Trim();
        return int.TryParse(text, out var port) && port is >= 1 and <= 65535 ? port : fallback;
    }
}
