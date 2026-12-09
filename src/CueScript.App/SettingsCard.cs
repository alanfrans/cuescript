using System.Drawing.Drawing2D;

namespace CueScript.App;

/// <summary>Rounded card with an optional title, used to group settings.</summary>
internal sealed class SettingsCard : Panel
{
    private readonly Label? _title;

    public Panel Body { get; } = new() { Dock = DockStyle.Fill };

    public SettingsCard(string? title)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Fill;
        Padding = new Padding(12, title is null ? 10 : 34, 12, 10);
        if (title is not null)
        {
            MinimumSize = new Size(0, 128);
        }
        if (title is not null)
        {
            _title = new Label
            {
                Text = title,
                AutoSize = true,
                Font = Theme.UiFont(10.5f, FontStyle.Bold),
                Location = new Point(14, 8),
                Tag = "card-title"
            };
            Controls.Add(_title);
        }

        Controls.Add(Body);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var theme = Theme.Current;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? theme.Background);
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Theme.RoundedRect(rect, 12 * DeviceDpi / 96f);
        using var fill = new SolidBrush(theme.Surface);
        g.FillPath(fill, path);
        using var pen = new Pen(theme.CardBorder);
        g.DrawPath(pen, path);
        base.OnPaint(e);
    }
}

internal static class SettingsUi
{
    public static Label FieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 8, 8, 4)
    };

    public static FlatButton ActionButton(string text) => new()
    {
        Text = text,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MinimumSize = new Size(84, 32),
        Padding = new Padding(12, 4, 12, 4),
        Margin = new Padding(4, 2, 0, 2)
    };

    public static TableLayoutPanel Grid(int columns, int rows)
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = columns,
            RowCount = rows,
            AutoSize = true,
            Margin = new Padding(0)
        };
        for (var i = 0; i < columns; i++)
        {
            grid.ColumnStyles.Add(new ColumnStyle(i % 2 == 0 ? SizeType.AutoSize : SizeType.Percent, 100f / columns));
        }

        for (var i = 0; i < rows; i++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        return grid;
    }
}
