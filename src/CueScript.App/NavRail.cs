using System.Drawing.Drawing2D;

namespace CueScript.App;

internal enum NavPage
{
    Service,
    Board,
    WebPage,
    Log,
    Settings
}

/// <summary>Left navigation rail: Cues, Board, Web page, Log, and a Settings shortcut.</summary>
internal sealed class NavRail : Panel
{
    private static readonly (NavPage Page, string Glyph, string Label)[] Items =
    [
        (NavPage.Service, "☰", "Cues"),
        (NavPage.Board, "▦", "Board"),
        (NavPage.WebPage, "▤", "Web page"),
        (NavPage.Log, "≡", "Log"),
        (NavPage.Settings, "⚙", "Settings")
    ];

    private NavPage _selected = NavPage.Service;
    private NavPage? _hover;

    public event EventHandler<NavPage>? PageChosen;

    public NavRail()
    {
        Dock = DockStyle.Left;
        Width = 96;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
    }

    public NavPage Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Invalidate();
        }
    }

    private Rectangle ItemRect(int index)
    {
        var scale = DeviceDpi / 96f;
        var h = (int)(76 * scale);
        var gap = (int)(6 * scale);
        return new Rectangle((int)(8 * scale), (int)(12 * scale) + index * (h + gap), Width - (int)(16 * scale), h);
    }

    private int? HitIndex(Point p)
    {
        for (var i = 0; i < Items.Length; i++)
        {
            if (ItemRect(i).Contains(p))
            {
                return i;
            }
        }

        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var index = HitIndex(e.Location);
        var hover = index is int i ? Items[i].Page : (NavPage?)null;
        if (hover != _hover)
        {
            _hover = hover;
            Invalidate();
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = null;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && HitIndex(e.Location) is int i)
        {
            PageChosen?.Invoke(this, Items[i].Page);
        }

        base.OnMouseUp(e);
    }

    private static void DrawIcon(Graphics g, NavPage page, RectangleF box, Color color, float scale)
    {
        using var pen = new Pen(color, 2f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var cx = box.X + box.Width / 2f;
        var cy = box.Y + box.Height / 2f;
        switch (page)
        {
            case NavPage.Service:
                for (var i = 0; i < 3; i++)
                {
                    var y = box.Y + 5 * scale + i * 8 * scale;
                    g.DrawLine(pen, box.X + 8 * scale, y, box.Right, y);
                    using var dot = new SolidBrush(color);
                    g.FillEllipse(dot, box.X, y - 2 * scale, 4 * scale, 4 * scale);
                }

                break;
            case NavPage.Board:
                using (var frame = Theme.RoundedRect(new RectangleF(box.X + 1 * scale, box.Y + 3 * scale, box.Width - 2 * scale, box.Height - 6 * scale), 3 * scale))
                {
                    g.DrawPath(pen, frame);
                }

                g.DrawRectangle(pen, box.X + 6 * scale, box.Y + 8 * scale, 8 * scale, 6 * scale);
                break;
            case NavPage.WebPage:
                g.DrawEllipse(pen, box.X + 1 * scale, box.Y + 1 * scale, box.Width - 2 * scale, box.Height - 2 * scale);
                g.DrawEllipse(pen, cx - 5 * scale, box.Y + 1 * scale, 10 * scale, box.Height - 2 * scale);
                g.DrawLine(pen, box.X + 1 * scale, cy, box.Right - 1 * scale, cy);
                break;
            case NavPage.Log:
                using (var path = Theme.RoundedRect(new RectangleF(box.X, box.Y + 2 * scale, box.Width, box.Height - 4 * scale), 4 * scale))
                {
                    g.DrawPath(pen, path);
                }

                g.DrawLines(pen, [new PointF(box.X + 6 * scale, cy - 4 * scale), new PointF(box.X + 11 * scale, cy), new PointF(box.X + 6 * scale, cy + 4 * scale)]);
                g.DrawLine(pen, box.X + 14 * scale, cy + 4 * scale, box.Right - 5 * scale, cy + 4 * scale);
                break;
            case NavPage.Settings:
                for (var i = 0; i < 8; i++)
                {
                    var angle = i * Math.PI / 4;
                    var x1 = cx + (float)Math.Cos(angle) * 8 * scale;
                    var y1 = cy + (float)Math.Sin(angle) * 8 * scale;
                    var x2 = cx + (float)Math.Cos(angle) * 12 * scale;
                    var y2 = cy + (float)Math.Sin(angle) * 12 * scale;
                    g.DrawLine(pen, x1, y1, x2, y2);
                }

                g.DrawEllipse(pen, cx - 8 * scale, cy - 8 * scale, 16 * scale, 16 * scale);
                g.DrawEllipse(pen, cx - 3.5f * scale, cy - 3.5f * scale, 7 * scale, 7 * scale);
                break;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var theme = Theme.Current;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(theme.Surface);
        var scale = DeviceDpi / 96f;

        for (var i = 0; i < Items.Length; i++)
        {
            var (page, glyph, label) = Items[i];
            var rect = ItemRect(i);
            var selected = page == _selected && page != NavPage.Settings;
            using var path = Theme.RoundedRect(rect, 12 * scale);
            if (selected)
            {
                using var brush = new SolidBrush(Theme.WithAlpha(theme.Accent, theme.IsDark ? 40 : 32));
                g.FillPath(brush, path);
            }
            else if (_hover == page)
            {
                using var brush = new SolidBrush(theme.NavHover);
                g.FillPath(brush, path);
            }

            if (selected)
            {
                var bar = new RectangleF(0, rect.Y + rect.Height * 0.28f, 4 * scale, rect.Height * 0.44f);
                using var barPath = Theme.RoundedRect(bar, 2 * scale);
                using var barBrush = new SolidBrush(theme.Accent);
                g.FillPath(barBrush, barPath);
            }

            var color = selected ? theme.Accent : theme.MutedText;
            var iconBox = new RectangleF(rect.X + rect.Width / 2f - 13 * scale, rect.Y + 12 * scale, 26 * scale, 26 * scale);
            DrawIcon(g, page, iconBox, color, scale);

            var labelRect = new Rectangle(rect.X, rect.Y + rect.Height / 2 + (int)(4 * scale), rect.Width, rect.Height / 2 - (int)(6 * scale));
            using (var labelFont = Theme.UiFont(9.5f, selected ? FontStyle.Bold : FontStyle.Regular))
            {
                TextRenderer.DrawText(g, label, labelFont, labelRect, selected ? theme.Text : theme.MutedText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top);
            }
        }

        using var edge = new Pen(theme.CardBorder);
        g.DrawLine(edge, Width - 1, 0, Width - 1, Height);
    }
}
