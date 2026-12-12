using System.Text;
using CueScript;

namespace CueScript.App;

/// <summary>Builds camera and mixer actions and saves them as a standalone .bat or .ps1.</summary>
internal sealed class ScriptMakerForm : Form
{
    private readonly IReadOnlyList<CameraDevice> _cameras;
    private readonly string _mixerIp;
    private readonly int _mixerPort;
    private readonly int _cameraHttpSeconds;
    private readonly StepListEditor _steps;
    private readonly ComboBox _format = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly CheckBox _includeLogin = new() { Text = "Include login in script", AutoSize = true };
    private readonly TextBox _preview = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false,
        Font = new Font("Consolas", 10F)
    };

    public ScriptMakerForm(
        IReadOnlyList<CameraDevice> cameras,
        string mixerIp,
        Func<ActionStep, Task> testRunner,
        int mixerPort = MixerSettings.DefaultPort,
        int cameraHttpSeconds = TimeoutSettings.DefaultCameraHttpSeconds)
    {
        Load += (_, _) => { Theme.Apply(this); DialogChrome.Apply(this); };
        _cameras = cameras;
        _mixerIp = mixerIp;
        _mixerPort = mixerPort is >= 1 and <= 65535 ? mixerPort : MixerSettings.DefaultPort;
        _cameraHttpSeconds = cameraHttpSeconds < 1 ? TimeoutSettings.DefaultCameraHttpSeconds : cameraHttpSeconds;
        Text = "Script Maker";
        Width = 1100;
        Height = 700;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10.5F);
        MinimizeBox = false;

        _format.Items.AddRange([".bat (curl)", ".ps1 (PowerShell)"]);
        _format.SelectedIndex = 0;
        _format.SelectedIndexChanged += (_, _) => RefreshPreview();
        _includeLogin.CheckedChanged += (_, _) =>
        {
            if (_includeLogin.Checked)
            {
                var answer = MessageBox.Show(
                    this,
                    "The script will contain the camera user name and password in plain text. Anyone who opens the file can read them. Include the login?",
                    "Include login",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (answer != DialogResult.Yes)
                {
                    _includeLogin.Checked = false;
                    return;
                }
            }

            RefreshPreview();
        };

        _steps = new StepListEditor("Steps (cameras, mixer, delays)", () => [], () => [], () => _cameras, testRunner)
        {
            Dock = DockStyle.Fill
        };
        _steps.Changed += (_, _) => RefreshPreview();

        var options = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
        options.Controls.Add(new Label { Text = "Save as:", AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
        options.Controls.Add(_format);
        options.Controls.Add(_includeLogin);
        options.Controls.Add(new Label
        {
            Text = "Off by default. Mixer scripts and VISCA cameras use PowerShell. Mixer control is untested on a real Ui16.",
            AutoSize = true,
            ForeColor = Color.FromArgb(80, 80, 80),
            Margin = new Padding(12, 6, 0, 0)
        });

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 420 };
        split.Panel1.Controls.Add(_steps);
        var previewPanel = new Panel { Dock = DockStyle.Fill };
        previewPanel.Controls.Add(_preview);
        previewPanel.Controls.Add(new Label { Dock = DockStyle.Top, Height = 22, Text = "Preview" });
        split.Panel2.Controls.Add(previewPanel);

        var save = new FlatButton { Text = "Save script…", AutoSize = true };
        save.Click += (_, _) => SaveScript();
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

        Load += (_, _) => split.SplitterDistance = Math.Max(300, ClientSize.Width / 2 - 40);
        Controls.Add(split);
        Controls.Add(options);
        Controls.Add(buttons);
        RefreshPreview();
    }

    private ScriptFormat CurrentFormat() => _format.SelectedIndex == 1 ? ScriptFormat.PowerShell : ScriptFormat.Batch;

    private string BuildPreview()
    {
        try
        {
            return ScriptExporter.Build(
                _steps.Steps,
                _cameras,
                new MixerSettings { Ip = _mixerIp, Port = _mixerPort },
                CurrentFormat(),
                _includeLogin.Checked,
                _cameraHttpSeconds);
        }
        catch (Exception ex)
        {
            return "Cannot build the script yet: " + ex.Message;
        }
    }

    private void RefreshPreview() => _preview.Text = BuildPreview();

    private void SaveScript()
    {
        var format = CurrentFormat();
        using var dialog = new SaveFileDialog
        {
            Title = "Save camera script",
            Filter = format == ScriptFormat.Batch ? "Batch file (*.bat)|*.bat" : "PowerShell (*.ps1)|*.ps1",
            FileName = format == ScriptFormat.Batch ? "camera.bat" : "camera.ps1"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var text = BuildPreview();
        if (text.StartsWith("Cannot build", StringComparison.Ordinal))
        {
            MessageBox.Show(this, text, "Script Maker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        File.WriteAllText(dialog.FileName, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        MessageBox.Show(this, "Saved " + dialog.FileName, "Script Maker", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
