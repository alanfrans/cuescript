using System.Drawing.Drawing2D;

namespace ObsScript.App;

/// <summary>Custom title bar: app icon and name on the left, minimize / maximize / close on the right.</summary>
internal sealed class TitleBar : Panel
{
    private enum CaptionButton
    {
        None,
        Minimize,
        Maximize,
        Close
    }

    private readonly Form _owner;
    private CaptionButton _hover;

    public TitleBar(Form owner)
    {
        _owner = owner;
        Dock = DockStyle.Top;
        Height = 44;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    private int ButtonWidth => (int)(46 * DeviceDpi / 96f);

    private Rectangle ButtonRect(int indexFromRight)
    {
        var w = ButtonWidth;
        return new Rectangle(Width - w * indexFromRight, 0, w, Height);
    }

    private CaptionButton HitButton(Point p)
    {
        if (ButtonRect(1).Contains(p)) return CaptionButton.Close;
        if (ButtonRect(2).Contains(p)) return CaptionButton.Maximize;
        if (ButtonRect(3).Contains(p)) return CaptionButton.Minimize;
        return CaptionButton.None;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hit = HitButton(e.Location);
        if (hit != _hover)
        {
            _hover = hit;
            Invalidate();
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = CaptionButton.None;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && HitButton(e.Location) == CaptionButton.None)
        {
            WindowChrome.StartCaptionDrag(_owner);
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            switch (HitButton(e.Location))
            {
                case CaptionButton.Close:
                    _owner.Close();
                    break;
                case CaptionButton.Maximize:
                    _owner.WindowState = _owner.WindowState == FormWindowState.Maximized
                        ? FormWindowState.Normal
                        : FormWindowState.Maximized;
                    Invalidate();
                    break;
                case CaptionButton.Minimize:
                    _owner.WindowState = FormWindowState.Minimized;
                    break;
            }
        }

        base.OnMouseUp(e);
    }

    protected override void OnDoubleClick(EventArgs e)
    {
        if (HitButton(PointToClient(MousePosition)) == CaptionButton.None)
        {
            _owner.WindowState = _owner.WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal
                : FormWindowState.Maximized;
        }

        base.OnDoubleClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var theme = Theme.Current;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(theme.Surface);

        var scale = DeviceDpi / 96f;
        var iconSize = 22 * scale;
        var iconRect = new RectangleF(16 * scale, (Height - iconSize) / 2f, iconSize, iconSize);
        using (var path = Theme.RoundedRect(iconRect, 6 * scale))
        using (var brush = new SolidBrush(theme.Accent))
        {
            g.FillPath(brush, path);
        }

        using (var tri = new SolidBrush(theme.AccentText))
        {
            var tcx = iconRect.X + iconRect.Width / 2f + 1.5f * scale;
            var tcy = iconRect.Y + iconRect.Height / 2f;
            g.FillPolygon(tri, [new PointF(tcx - 4 * scale, tcy - 5.5f * scale), new PointF(tcx - 4 * scale, tcy + 5.5f * scale), new PointF(tcx + 5.5f * scale, tcy)]);
        }

        using (var titleFont = Theme.UiFont(11f, FontStyle.Bold))
        {
            var titleRect = new Rectangle((int)(iconRect.Right + 10 * scale), 0, Width / 2, Height);
            TextRenderer.DrawText(g, "obsscript", titleFont, titleRect, theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            var nameWidth = TextRenderer.MeasureText(g, "obsscript", titleFont).Width;
            using var subFont = Theme.UiFont(9.5f);
            var subRect = new Rectangle(titleRect.X + nameWidth + (int)(6 * scale), 0, Width / 2, Height);
            TextRenderer.DrawText(g, "·  LPCC balcony", subFont, subRect, theme.MutedText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        DrawCaption(g, ButtonRect(3), CaptionButton.Minimize, theme);
        DrawCaption(g, ButtonRect(2), CaptionButton.Maximize, theme);
        DrawCaption(g, ButtonRect(1), CaptionButton.Close, theme);

        using var line = new Pen(theme.CardBorder);
        g.DrawLine(line, 0, Height - 1, Width, Height - 1);
    }

    private void DrawCaption(Graphics g, Rectangle rect, CaptionButton kind, Theme theme)
    {
        if (_hover == kind)
        {
            using var hover = new SolidBrush(kind == CaptionButton.Close ? Color.FromArgb(232, 17, 35) : theme.NavHover);
            g.FillRectangle(hover, rect);
        }

        var color = _hover == kind && kind == CaptionButton.Close ? Color.White : theme.Text;
        using var pen = new Pen(color, 1.2f * DeviceDpi / 96f);
        var s = 10f * DeviceDpi / 96f;
        var cx = rect.X + rect.Width / 2f;
        var cy = rect.Y + rect.Height / 2f;
        switch (kind)
        {
            case CaptionButton.Minimize:
                g.DrawLine(pen, cx - s / 2, cy, cx + s / 2, cy);
                break;
            case CaptionButton.Maximize:
                if (_owner.WindowState == FormWindowState.Maximized)
                {
                    g.DrawRectangle(pen, cx - s / 2 + 2, cy - s / 2, s - 2, s - 2);
                    g.DrawLine(pen, cx - s / 2, cy - s / 2 + 2, cx - s / 2, cy + s / 2);
                    g.DrawLine(pen, cx - s / 2, cy + s / 2, cx + s / 2 - 2, cy + s / 2);
                }
                else
                {
                    g.DrawRectangle(pen, cx - s / 2, cy - s / 2, s, s);
                }

                break;
            case CaptionButton.Close:
                g.DrawLine(pen, cx - s / 2, cy - s / 2, cx + s / 2, cy + s / 2);
                g.DrawLine(pen, cx + s / 2, cy - s / 2, cx - s / 2, cy + s / 2);
                break;
        }
    }
}
