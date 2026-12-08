using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace CueScript.App;

/// <summary>Slim custom title bar for dialogs: title text and a close button, drag to move.</summary>
internal sealed class DialogTitleBar : Panel
{
    private readonly Form _owner;
    private bool _hoverClose;

    public DialogTitleBar(Form owner)
    {
        _owner = owner;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    private Rectangle CloseRect => new(Width - (int)(46 * DeviceDpi / 96f), 0, (int)(46 * DeviceDpi / 96f), Height);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && !CloseRect.Contains(e.Location))
        {
            WindowChrome.StartCaptionDrag(_owner);
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && CloseRect.Contains(e.Location))
        {
            _owner.DialogResult = _owner.DialogResult == DialogResult.None ? DialogResult.Cancel : _owner.DialogResult;
            _owner.Close();
        }

        base.OnMouseUp(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hover = CloseRect.Contains(e.Location);
        if (hover != _hoverClose)
        {
            _hoverClose = hover;
            Invalidate();
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverClose = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var theme = Theme.Current;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(theme.Surface);
        using (var font = Theme.UiFont(10.5f, FontStyle.Bold))
        {
            TextRenderer.DrawText(g, _owner.Text, font, new Rectangle(16, 0, Width - 80, Height), theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        var close = CloseRect;
        if (_hoverClose)
        {
            using var hover = new SolidBrush(Color.FromArgb(232, 17, 35));
            g.FillRectangle(hover, close);
        }

        var s = 5f * DeviceDpi / 96f;
        var cx = close.X + close.Width / 2f;
        var cy = close.Y + close.Height / 2f;
        using var pen = new Pen(_hoverClose ? Color.White : theme.Text, 1.2f);
        g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
        g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s);
        using var line = new Pen(theme.CardBorder);
        g.DrawLine(line, 0, Height - 1, Width, Height - 1);
    }
}

internal static class DialogChrome
{
    public static void Apply(Form form)
    {
        if (form.FormBorderStyle == FormBorderStyle.None)
        {
            return;
        }

        var resizable = form.FormBorderStyle == FormBorderStyle.Sizable || form.FormBorderStyle == FormBorderStyle.SizableToolWindow;
        form.FormBorderStyle = FormBorderStyle.None;
        WindowChrome.ApplyDwmTheme(form.Handle, Theme.Current.IsDark);
        WindowChrome.ApplyRegionFallback(form, (int)(12 * form.DeviceDpi / 96f));
        form.Padding = new Padding(1, 40, 1, 1);
        var bar = new DialogTitleBar(form)
        {
            Bounds = new Rectangle(1, 1, form.ClientSize.Width - 2, 38),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        form.Controls.Add(bar);
        bar.BringToFront();
        if (resizable)
        {
            var hook = new ResizeHook(form);
            form.Disposed += (_, _) => hook.ReleaseHandle();
        }
    }

    private sealed class ResizeHook : NativeWindow
    {
        private readonly Form _form;

        public ResizeHook(Form form)
        {
            _form = form;
            AssignHandle(form.Handle);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WindowChrome.WM_NCHITTEST && (int)m.Result == 1)
            {
                var x = unchecked((short)(long)m.LParam);
                var y = unchecked((short)((long)m.LParam >> 16));
                if (WindowChrome.ResizeHitTest(_form, new Point(x, y), (int)(6 * _form.DeviceDpi / 96f)) is int hit)
                {
                    m.Result = (IntPtr)hit;
                }
            }
        }
    }
}
