namespace CueScript.App;

internal sealed class AddCueForm : Form
{
    private readonly TextBox _text;
    private readonly TextBox _time;
    private readonly TextBox _duration;

    public string CueText => _text.Text.Trim();

    public string? CueTime => string.IsNullOrWhiteSpace(_time.Text) ? null : _time.Text.Trim();

    public string? CueDuration => string.IsNullOrWhiteSpace(_duration.Text) ? null : _duration.Text.Trim();

    public AddCueForm()
    {
        Load += (_, _) => { Theme.Apply(this); DialogChrome.Apply(this); };
        Text = "Add cue";
        Width = 480;
        Height = 320;
        StartPosition = FormStartPosition.CenterParent;
        Font = Theme.UiFont(10.5F);
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        var intro = new Label
        {
            Dock = DockStyle.Top,
            Height = 44,
            Padding = new Padding(12, 10, 12, 4),
            Text = "Add one cue by wording. Time and duration are optional. Steps can be assigned in Settings, or inline with MCP add_step."
        };

        _text = new TextBox { Dock = DockStyle.Fill };
        _time = new TextBox { Dock = DockStyle.Fill };
        _duration = new TextBox { Dock = DockStyle.Fill };

        var fields = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            Padding = new Padding(12, 4, 12, 0)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fields.Controls.Add(new Label { Text = "Text:", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 8, 8, 0) }, 0, 0);
        fields.Controls.Add(_text, 1, 0);
        fields.Controls.Add(new Label { Text = "Time:", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 8, 8, 0) }, 0, 1);
        fields.Controls.Add(_time, 1, 1);
        fields.Controls.Add(new Label { Text = "Duration:", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 8, 8, 0) }, 0, 2);
        fields.Controls.Add(_duration, 1, 2);

        var ok = new FlatButton { Text = "Add", AutoSize = true };
        var cancel = new FlatButton { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        AcceptButton = ok;
        CancelButton = cancel;
        ok.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_text.Text))
            {
                MessageBox.Show(this, "Enter the cue wording.", "Add cue", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(12)
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        Controls.Add(fields);
        Controls.Add(buttons);
        Controls.Add(intro);
    }
}
