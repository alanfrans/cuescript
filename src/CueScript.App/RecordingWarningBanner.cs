namespace CueScript.App;

/// <summary>Non-blocking leave-recording warning with a countdown and Keep recording.</summary>
internal sealed class RecordingWarningBanner : Panel
{
    private readonly Label _message;
    private readonly FlatButton _keep;
    private readonly FlatButton _stop;

    public event EventHandler? KeepRecording;

    public event EventHandler? StopNow;

    public RecordingWarningBanner()
    {
        Dock = DockStyle.Top;
        Height = 56;
        Padding = new Padding(12, 8, 12, 8);
        Visible = false;

        _stop = new FlatButton
        {
            Text = "Stop now",
            Width = 110,
            Height = 36,
            Dock = DockStyle.Right,
            Margin = new Padding(8, 0, 0, 0)
        };
        _stop.Click += (_, _) => StopNow?.Invoke(this, EventArgs.Empty);

        _keep = new FlatButton
        {
            Text = "Keep recording",
            Accent = true,
            Width = 168,
            Height = 36,
            Dock = DockStyle.Right
        };
        _keep.Click += (_, _) => KeepRecording?.Invoke(this, EventArgs.Empty);

        _message = new Label
        {
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.UiFont(12F, FontStyle.Bold)
        };

        Controls.Add(_message);
        Controls.Add(_keep);
        Controls.Add(_stop);
        ApplyTheme();
    }

    public void ApplyTheme()
    {
        var theme = Theme.Current;
        BackColor = Theme.Blend(theme.Surface, theme.Danger, theme.IsDark ? 0.22 : 0.12);
        _message.ForeColor = theme.Text;
        _message.BackColor = BackColor;
        _keep.BackColor = BackColor;
        _stop.BackColor = BackColor;
        Invalidate();
    }

    public void ShowWarning(string message, bool canStop)
    {
        _message.Text = message;
        _keep.Visible = true;
        _stop.Visible = canStop;
        if (!Visible)
        {
            Visible = true;
        }

        Invalidate();
    }

    public void HideWarning()
    {
        if (Visible)
        {
            Visible = false;
        }
    }
}
