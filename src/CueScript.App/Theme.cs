using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace CueScript.App;

/// <summary>Color palette for the dark (default) and light themes.</summary>
internal sealed class Theme
{
    public static Theme Dark { get; } = new()
    {
        IsDark = true,
        Background = Color.FromArgb(14, 20, 33),
        Surface = Color.FromArgb(21, 29, 46),
        Card = Color.FromArgb(27, 37, 58),
        CardVisited = Color.FromArgb(19, 26, 41),
        CardBorder = Color.FromArgb(40, 52, 78),
        Accent = Color.FromArgb(45, 212, 191),
        AccentAlt = Color.FromArgb(232, 184, 92),
        AccentText = Color.FromArgb(6, 30, 28),
        Text = Color.FromArgb(232, 237, 245),
        MutedText = Color.FromArgb(138, 150, 172),
        VisitedText = Color.FromArgb(120, 130, 150),
        Input = Color.FromArgb(17, 24, 39),
        Button = Color.FromArgb(34, 45, 68),
        ButtonHover = Color.FromArgb(44, 58, 86),
        NavHover = Color.FromArgb(28, 38, 60),
        Danger = Color.FromArgb(232, 90, 90)
    };

    public static Theme Light { get; } = new()
    {
        IsDark = false,
        Background = Color.FromArgb(241, 243, 247),
        Surface = Color.FromArgb(250, 251, 253),
        Card = Color.White,
        CardVisited = Color.FromArgb(232, 235, 240),
        CardBorder = Color.FromArgb(214, 219, 228),
        Accent = Color.FromArgb(13, 148, 136),
        AccentAlt = Color.FromArgb(184, 134, 38),
        AccentText = Color.White,
        Text = Color.FromArgb(24, 32, 48),
        MutedText = Color.FromArgb(96, 106, 124),
        VisitedText = Color.FromArgb(130, 138, 152),
        Input = Color.White,
        Button = Color.FromArgb(232, 236, 242),
        ButtonHover = Color.FromArgb(220, 226, 235),
        NavHover = Color.FromArgb(228, 233, 240),
        Danger = Color.FromArgb(200, 60, 60)
    };

    public static Theme Current { get; set; } = Dark;

    public bool IsDark { get; init; }
    public Color Background { get; init; }
    public Color Surface { get; init; }
    public Color Card { get; init; }
    public Color CardVisited { get; init; }
    public Color CardBorder { get; init; }
    public Color Accent { get; init; }
    public Color AccentAlt { get; init; }
    public Color AccentText { get; init; }
    public Color Text { get; init; }
    public Color MutedText { get; init; }
    public Color VisitedText { get; init; }
    public Color Input { get; init; }
    public Color Button { get; init; }
    public Color ButtonHover { get; init; }
    public Color NavHover { get; init; }
    public Color Danger { get; init; }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);

    /// <summary>Asks Windows for dark (or light) scrollbars on a control. Ignored on older Windows.</summary>
    public static void UseDarkScrollbars(Control control)
    {
        if (!control.IsHandleCreated)
        {
            return;
        }

        try
        {
            SetWindowTheme(control.Handle, Current.IsDark ? "DarkMode_Explorer" : "Explorer", null);
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }
    }

    public static Color Blend(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (int)(from.R + (to.R - from.R) * amount),
            (int)(from.G + (to.G - from.G) * amount),
            (int)(from.B + (to.B - from.B) * amount));
    }

    public static Color WithAlpha(Color color, int alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    public static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Max(1, radius * 2);
        if (bounds.Width < d || bounds.Height < d)
        {
            path.AddRectangle(bounds);
            return path;
        }

        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static readonly Dictionary<FontStyle, string> FamilyCache = new();

    /// <summary>Segoe UI Variable if installed (Windows 11), otherwise Segoe UI.</summary>
    public static Font UiFont(float size, FontStyle style = FontStyle.Regular)
    {
        if (!FamilyCache.TryGetValue(style, out var family))
        {
            family = "Segoe UI";
            foreach (var candidate in style == FontStyle.Bold
                         ? new[] { "Segoe UI Variable Display", "Segoe UI Variable Text" }
                         : new[] { "Segoe UI Variable Text", "Segoe UI Variable" })
            {
                try
                {
                    using var test = new FontFamily(candidate);
                    family = candidate;
                    break;
                }
                catch (ArgumentException)
                {
                    // Not installed; try the next.
                }
            }

            FamilyCache[style] = family;
        }

        return new Font(family, size, style);
    }

    /// <summary>Applies the current palette to a form and all of its child controls.</summary>
    public static void Apply(Control root)
    {
        var theme = Current;
        if (root is Form form)
        {
            form.BackColor = theme.Background;
            form.ForeColor = theme.Text;
            WindowChrome.ApplyDwmTheme(form.Handle, theme.IsDark);
        }

        ApplyChildren(root, theme);
    }

    private static void DrawComboItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox combo || e.Index < 0)
        {
            return;
        }

        var theme = Current;
        var selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        using var back = new SolidBrush(selected ? Blend(theme.Input, theme.Accent, 0.35) : theme.Input);
        e.Graphics.FillRectangle(back, e.Bounds);
        TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), combo.Font, e.Bounds, theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private static void DrawListItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ListBox list)
        {
            return;
        }

        var theme = Current;
        using (var back = new SolidBrush(theme.Surface))
        {
            e.Graphics.FillRectangle(back, e.Bounds);
        }

        if (e.Index < 0)
        {
            return;
        }

        var selected = (e.State & DrawItemState.Selected) != 0;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(e.Bounds.X + 3, e.Bounds.Y + 2, e.Bounds.Width - 6, e.Bounds.Height - 4);
        if (selected)
        {
            using var path = RoundedRect(rect, 7);
            using var brush = new SolidBrush(WithAlpha(theme.Accent, theme.IsDark ? 70 : 55));
            e.Graphics.FillPath(brush, path);
        }

        TextRenderer.DrawText(e.Graphics, list.GetItemText(list.Items[e.Index]), list.Font,
            new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 14, e.Bounds.Height), theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    private static void StyleNumericButtons(object? sender, EventArgs e)
    {
        if (sender is not NumericUpDown numeric)
        {
            return;
        }

        // Leave the up/down buttons on the normal visual style. Removing their theme with
        // SetWindowTheme makes WinForms' UpDownButtons.OnPaint throw
        // "Visual Style handle creation operation did not succeed" on real Windows.
        _ = numeric;
    }

    private static void ApplyChildren(Control parent, Theme theme)
    {
        foreach (Control control in parent.Controls)
        {
            switch (control)
            {
                case Button button when button is not FlatButton:
                    button.FlatStyle = FlatStyle.Flat;
                    button.UseVisualStyleBackColor = false;
                    button.FlatAppearance.BorderColor = theme.CardBorder;
                    button.FlatAppearance.BorderSize = 1;
                    button.FlatAppearance.MouseOverBackColor = theme.ButtonHover;
                    button.BackColor = theme.Button;
                    button.ForeColor = theme.Text;
                    break;
                case TextBox textBox:
                    textBox.BackColor = theme.Input;
                    textBox.ForeColor = theme.Text;
                    textBox.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case NumericUpDown numeric:
                    numeric.BackColor = theme.Input;
                    numeric.ForeColor = theme.Text;
                    numeric.BorderStyle = BorderStyle.FixedSingle;
                    foreach (Control inner in numeric.Controls)
                    {
                        inner.BackColor = theme.Input;
                        inner.ForeColor = theme.Text;
                    }

                    numeric.HandleCreated -= StyleNumericButtons;
                    numeric.HandleCreated += StyleNumericButtons;
                    if (numeric.IsHandleCreated)
                    {
                        StyleNumericButtons(numeric, EventArgs.Empty);
                    }

                    break;
                case ComboBox combo:
                    combo.BackColor = theme.Input;
                    combo.ForeColor = theme.Text;
                    combo.FlatStyle = FlatStyle.Flat;
                    if (combo.DrawMode == DrawMode.Normal)
                    {
                        combo.DrawMode = DrawMode.OwnerDrawFixed;
                        combo.DrawItem += DrawComboItem;
                    }

                    break;
                case ListBox list:
                    list.BackColor = theme.Surface;
                    list.ForeColor = theme.Text;
                    list.BorderStyle = BorderStyle.None;
                    if (list.DrawMode == DrawMode.Normal && list is not CheckedListBox)
                    {
                        list.DrawMode = DrawMode.OwnerDrawFixed;
                        list.ItemHeight = (int)(30 * list.DeviceDpi / 96f);
                        list.DrawItem += DrawListItem;
                    }

                    UseDarkScrollbars(list);
                    break;
                case DataGridView grid:
                    grid.BackgroundColor = theme.Surface;
                    grid.BackColor = theme.Surface;
                    grid.ForeColor = theme.Text;
                    grid.GridColor = theme.CardBorder;
                    grid.EnableHeadersVisualStyles = false;
                    grid.DefaultCellStyle.BackColor = theme.Input;
                    grid.DefaultCellStyle.ForeColor = theme.Text;
                    grid.DefaultCellStyle.SelectionBackColor = Theme.Blend(theme.Input, theme.Accent, 0.35);
                    grid.DefaultCellStyle.SelectionForeColor = theme.Text;
                    grid.ColumnHeadersDefaultCellStyle.BackColor = theme.Button;
                    grid.ColumnHeadersDefaultCellStyle.ForeColor = theme.Text;
                    grid.BorderStyle = BorderStyle.None;
                    break;
                case CheckBox check:
                    check.ForeColor = theme.Text;
                    break;
                case RadioButton radio:
                    radio.ForeColor = theme.Text;
                    break;
                case Label label:
                    label.ForeColor = theme.Text;
                    break;
                case SplitContainer split:
                    split.BackColor = theme.Background;
                    split.Panel1.BackColor = theme.Background;
                    split.Panel2.BackColor = theme.Background;
                    break;
                case TabControl or TabPage or Panel or GroupBox or FlowLayoutPanel or TableLayoutPanel:
                    control.BackColor = theme.Background;
                    control.ForeColor = theme.Text;
                    break;
            }

            if (control.HasChildren)
            {
                ApplyChildren(control, theme);
            }
        }
    }
}

/// <summary>Flat rounded button used on the main window and title bar.</summary>
internal class FlatButton : Button
{
    private bool _hover;
    private bool _pressed;

    public bool Accent { get; set; }

    public int CornerRadius { get; set; } = 8;

    public FlatButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        _pressed = true;
        Invalidate();
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    protected override bool ShowFocusCues => false;

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var theme = Theme.Current;
        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? theme.Background);
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        var fill = Accent ? theme.Accent : theme.Button;
        if (_hover)
        {
            fill = Accent ? Theme.Blend(theme.Accent, Color.White, 0.12) : theme.ButtonHover;
        }

        if (_pressed)
        {
            fill = Theme.Blend(fill, Color.Black, 0.12);
        }

        using var path = Theme.RoundedRect(rect, CornerRadius * DeviceDpi / 96f);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
        if (!Accent)
        {
            using var pen = new Pen(theme.CardBorder);
            g.DrawPath(pen, path);
        }

        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Accent ? theme.AccentText : theme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}
