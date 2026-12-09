namespace CueScript.App;

internal sealed class PasteForm : Form
{
    private readonly TextBox _text;

    public string PastedText => _text.Text;

    public PasteForm()
    {
        Load += (_, _) => { Theme.Apply(this); DialogChrome.Apply(this); };
        Text = "Paste cues";
        Width = 640;
        Height = 480;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10.5F);
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        var intro = new Label
        {
            Dock = DockStyle.Top,
            Height = 56,
            Padding = new Padding(12, 10, 12, 4),
            Text = "Paste a cue list as JSON, or one cue per line. Lines starting with # are ignored. " +
                   "Optional first line: TITLE: Sample show. JSON may be an object with items, or a bare array."
        };

        _text = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            AcceptsReturn = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 11F)
        };

        var ok = new FlatButton { Text = "Load", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new FlatButton { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        AcceptButton = ok;
        CancelButton = cancel;

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(12)
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 12, 0) };
        host.Controls.Add(_text);

        Controls.Add(host);
        Controls.Add(buttons);
        Controls.Add(intro);
    }
}
