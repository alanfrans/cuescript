using System.Drawing.Drawing2D;
using CueScript;

namespace CueScript.App;

/// <summary>
/// Paints the picture and its zones, and handles the pointer. In edit mode the user draws, moves,
/// and resizes zones, and <see cref="ZonesEdited"/> fires after each change. In run mode a click on a
/// zone raises <see cref="ZoneRunRequested"/>. Zones are stored in image-relative units, so the view
/// scales with the window.
/// </summary>
internal sealed class BoardCanvas : Control
{
    private const int FramePaddingPixels = 12;
    private const int CornerRadiusPixels = 6;
    private const int LabelPaddingPixels = 6;
    private const int LabelInsetPixels = 6;
    private const int MinLabelWidthPixels = 14;
    private const int IdleFillAlpha = 40;
    private const int HoverFillAlpha = 95;
    private const int PressedFillAlpha = 170;
    private const int SelectedFillAlpha = 70;
    private const int DraftFillAlpha = 30;
    private const int BorderAlpha = 220;
    private const int LabelBackgroundAlpha = 200;
    private const float BorderWidthPixels = 1.5f;
    private const float SelectedBorderWidthPixels = 2f;
    private const float PressedBorderWidthPixels = 2.5f;

    private readonly Func<BoardSettings> _settings;
    private readonly Font _labelFont;
    private List<BoardZone> _zones = new();
    private Bitmap? _original;
    private Bitmap? _sketch;
    private int _frameWidth = BoardSettings.DefaultPlaceholderWidth;
    private int _frameHeight = BoardSettings.DefaultPlaceholderHeight;
    private string _message = string.Empty;
    private bool _editMode;
    private int? _selected;
    private int? _hover;
    private int? _pressed;
    private int? _focus;
    private bool _showWireframe;
    private bool _activationKeyHeld;
    private BoardRect? _draft;
    private PointerDrag? _drag;

    private enum DragKind
    {
        Move,
        Resize,
        Create,
        Press
    }

    private sealed record PointerDrag(DragKind Kind, int? Index, BoardHandle Handle, double StartX, double StartY, BoardRect Original);

    public BoardCanvas(Func<BoardSettings> settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        TabStop = true;
        _labelFont = Theme.UiFont(9.5f, FontStyle.Bold);
    }

    public event EventHandler? ZonesEdited;

    public event EventHandler? SelectionChanged;

    public event EventHandler<BoardZone>? ZoneRunRequested;

    public event EventHandler? WireframeToggleRequested;

    public bool EditMode
    {
        get => _editMode;
        set
        {
            if (_editMode == value)
            {
                return;
            }

            _editMode = value;
            _drag = null;
            _draft = null;
            _pressed = null;
            _hover = null;
            Capture = false;
            if (!value)
            {
                SelectZone(null);
            }

            Invalidate();
        }
    }

    public bool ShowOriginal { get; set; }

    public bool ShowWireframe
    {
        get => _showWireframe;
        set
        {
            if (_showWireframe == value)
            {
                return;
            }

            _showWireframe = value;
            Invalidate();
        }
    }

    public int? FocusedIndex => _focus;

    public int? SelectedIndex => _selected;

    public BoardZone? SelectedZone => _selected is int index && index < _zones.Count ? _zones[index] : null;

    public void SetZones(List<BoardZone> zones)
    {
        _zones = zones ?? throw new ArgumentNullException(nameof(zones));
        _selected = null;
        _focus = null;
        _hover = null;
        _pressed = null;
        _drag = null;
        _draft = null;
        Invalidate();
    }

    /// <summary>Puts keyboard focus on the top-left zone, or clears it when the board has no zones.</summary>
    public void ResetFocus()
    {
        _focus = BoardNavigation.TopLeft(_zones);
        Invalidate();
    }

    public void SetImages(Bitmap? original, Bitmap? sketch)
    {
        _original = original;
        _sketch = sketch;
        Invalidate();
    }

    public void SetFrame(int width, int height, string message)
    {
        _frameWidth = Math.Max(1, width);
        _frameHeight = Math.Max(1, height);
        _message = message ?? string.Empty;
        Invalidate();
    }

    public void SelectZone(int? index)
    {
        var next = index is int i && i >= 0 && i < _zones.Count ? i : (int?)null;
        if (next == _selected)
        {
            return;
        }

        _selected = next;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    public void DeleteSelected()
    {
        if (_selected is not int index || index >= _zones.Count)
        {
            return;
        }

        _zones.RemoveAt(index);
        _selected = null;
        _hover = null;
        _focus = _focus is int focused && focused > index ? focused - 1 : _focus == index ? null : _focus;
        ZonesEdited?.Invoke(this, EventArgs.Empty);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _labelFont.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var theme = Theme.Current;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(theme.Background);

        var frame = Frame;
        var frameRect = ToRect(frame);
        var scale = ViewScale;
        using (var framePath = Theme.RoundedRect(frameRect, (float)(CornerRadiusPixels * scale)))
        {
            using var fill = new SolidBrush(theme.Surface);
            g.FillPath(fill, framePath);
        }

        var image = ShowOriginal ? _original : _sketch;
        if (image is not null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(image, frameRect);
        }

        if (_message.Length > 0)
        {
            TextRenderer.DrawText(
                g,
                _message,
                Font,
                Rectangle.Round(frameRect),
                theme.MutedText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }

        using (var border = new Pen(theme.CardBorder, (float)scale))
        using (var framePath = Theme.RoundedRect(frameRect, (float)(CornerRadiusPixels * scale)))
        {
            g.DrawPath(border, framePath);
        }

        for (var i = 0; i < _zones.Count; i++)
        {
            DrawZone(g, theme, i, frame);
        }

        if (_draft is BoardRect draft)
        {
            DrawDraft(g, theme, BoardGeometry.ToView(draft, frame));
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        Focus();
        var frame = Frame;
        if (!frame.Contains(e.X, e.Y))
        {
            if (_editMode)
            {
                SelectZone(null);
            }

            return;
        }

        if (_editMode)
        {
            BeginEdit(e.X, e.Y, frame);
            return;
        }

        if (HitAt(frame, e.X, e.Y) is int hit)
        {
            _pressed = hit;
            _hover = hit;
            _focus = hit;
            StartDrag(DragKind.Press, hit, BoardHandle.None, e.X, e.Y, frame);
            Invalidate();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var frame = Frame;
        if (_drag is null)
        {
            UpdateHover(frame, e.X, e.Y);
            return;
        }

        var (nx, ny) = BoardGeometry.ToNormalizedPoint(e.X, e.Y, frame);
        var drag = _drag;
        switch (drag.Kind)
        {
            case DragKind.Move when drag.Index is int moving && moving < _zones.Count:
                _zones[moving].Rect = drag.Original.Moved(nx - drag.StartX, ny - drag.StartY);
                break;
            case DragKind.Resize when drag.Index is int resizing && resizing < _zones.Count:
                _zones[resizing].Rect = drag.Original.Resized(drag.Handle, nx - drag.StartX, ny - drag.StartY, MinZoneSize);
                break;
            case DragKind.Create:
                _draft = BoardRect.FromCorners(drag.StartX, drag.StartY, nx, ny);
                break;
            case DragKind.Press:
                _hover = frame.Contains(e.X, e.Y) ? HitAt(frame, e.X, e.Y) : null;
                break;
        }

        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || _drag is null)
        {
            return;
        }

        var drag = _drag;
        _drag = null;
        Capture = false;
        var frame = Frame;
        switch (drag.Kind)
        {
            case DragKind.Create:
                CommitDraft();
                break;
            case DragKind.Move or DragKind.Resize:
                if (drag.Index is int index && index < _zones.Count && _zones[index].Rect != drag.Original)
                {
                    ZonesEdited?.Invoke(this, EventArgs.Empty);
                }

                break;
            case DragKind.Press:
                var pressed = _pressed;
                _pressed = null;
                if (pressed is int target && target < _zones.Count && frame.Contains(e.X, e.Y) && HitAt(frame, e.X, e.Y) == target)
                {
                    ZoneRunRequested?.Invoke(this, _zones[target]);
                }

                break;
        }

        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_drag is null && _hover is not null)
        {
            _hover = null;
            Invalidate();
        }
    }

    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        return key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space
            || base.IsInputKey(keyData);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (_focus is null)
        {
            ResetFocus();
        }

        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _activationKeyHeld = false;
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Modifiers != Keys.None)
        {
            return;
        }

        if (e.KeyCode == Keys.Delete && _editMode && _selected is not null)
        {
            DeleteSelected();
            MarkHandled(e);
            return;
        }

        if (e.KeyCode == Keys.W)
        {
            WireframeToggleRequested?.Invoke(this, EventArgs.Empty);
            MarkHandled(e);
            return;
        }

        if (_editMode)
        {
            return;
        }

        if (ArrowDirection(e.KeyCode) is BoardDirection direction)
        {
            _focus = BoardNavigation.Move(_zones, _focus, direction, Settings.NavigationCrossWeight);
            Invalidate();
            MarkHandled(e);
            return;
        }

        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            if (!_activationKeyHeld && _focus is int focused && focused < _zones.Count)
            {
                _activationKeyHeld = true;
                ZoneRunRequested?.Invoke(this, _zones[focused]);
            }

            MarkHandled(e);
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            _activationKeyHeld = false;
        }
    }

    private static BoardDirection? ArrowDirection(Keys key) => key switch
    {
        Keys.Left => BoardDirection.Left,
        Keys.Right => BoardDirection.Right,
        Keys.Up => BoardDirection.Up,
        Keys.Down => BoardDirection.Down,
        _ => null
    };

    private static void MarkHandled(KeyEventArgs e)
    {
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private double ViewScale => DeviceDpi / 96.0;

    private BoardSettings Settings => _settings();

    private double MinZoneSize => Settings.MinZoneSize;

    private double HandleHalfSize => Settings.HandlePixels / 2.0;

    /// <summary>Where the picture is drawn, in client pixels. Letterboxed, so the aspect ratio is kept.</summary>
    private BoardRect Frame
    {
        get
        {
            var pad = FramePaddingPixels * ViewScale;
            var bounds = new BoardRect(
                pad,
                pad,
                Math.Max(0, ClientSize.Width - 2 * pad),
                Math.Max(0, ClientSize.Height - 2 * pad));
            return BoardGeometry.FitRect(_frameWidth, _frameHeight, bounds);
        }
    }

    private static RectangleF ToRect(BoardRect rect) => new((float)rect.X, (float)rect.Y, (float)rect.Width, (float)rect.Height);

    private int? HitAt(BoardRect frame, double x, double y)
    {
        var (nx, ny) = BoardGeometry.ToNormalizedPoint(x, y, frame);
        return BoardZones.HitTest(_zones, nx, ny);
    }

    private void BeginEdit(int x, int y, BoardRect frame)
    {
        if (_selected is int selected && selected < _zones.Count)
        {
            var handle = BoardGeometry.HandleAt(
                BoardGeometry.ToView(_zones[selected].Rect, frame),
                x,
                y,
                HandleHalfSize);
            if (handle != BoardHandle.None)
            {
                StartDrag(DragKind.Resize, selected, handle, x, y, frame);
                return;
            }
        }

        if (HitAt(frame, x, y) is int hit)
        {
            SelectZone(hit);
            StartDrag(DragKind.Move, hit, BoardHandle.Move, x, y, frame);
            Invalidate();
            return;
        }

        SelectZone(null);
        var (nx, ny) = BoardGeometry.ToNormalizedPoint(x, y, frame);
        _draft = new BoardRect(nx, ny, 0, 0);
        _drag = new PointerDrag(DragKind.Create, null, BoardHandle.None, nx, ny, default);
        Capture = true;
        Invalidate();
    }

    private void StartDrag(DragKind kind, int? index, BoardHandle handle, int x, int y, BoardRect frame)
    {
        var (nx, ny) = BoardGeometry.ToNormalizedPoint(x, y, frame);
        var original = index is int i && i < _zones.Count ? _zones[i].Rect : default;
        _drag = new PointerDrag(kind, index, handle, nx, ny, original);
        Capture = true;
    }

    private void CommitDraft()
    {
        var draft = _draft;
        _draft = null;
        if (draft is not BoardRect rect || rect.Width < MinZoneSize || rect.Height < MinZoneSize)
        {
            return;
        }

        _zones.Add(new BoardZone
        {
            Name = BoardZones.NextName(_zones),
            Rect = rect.ClampToUnit(MinZoneSize)
        });
        _selected = _zones.Count - 1;
        ZonesEdited?.Invoke(this, EventArgs.Empty);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateHover(BoardRect frame, int x, int y)
    {
        int? hover = null;
        var cursor = Cursors.Default;
        if (frame.Contains(x, y))
        {
            hover = HitAt(frame, x, y);
            if (_editMode)
            {
                var handle = _selected is int selected && selected < _zones.Count
                    ? BoardGeometry.HandleAt(BoardGeometry.ToView(_zones[selected].Rect, frame), x, y, HandleHalfSize)
                    : BoardHandle.None;
                cursor = handle != BoardHandle.None
                    ? CursorFor(handle)
                    : hover is not null ? Cursors.SizeAll : Cursors.Cross;
            }
            else
            {
                cursor = hover is not null ? Cursors.Hand : Cursors.Default;
            }
        }

        if (hover != _hover)
        {
            _hover = hover;
            Invalidate();
        }

        if (Cursor != cursor)
        {
            Cursor = cursor;
        }
    }

    private static Cursor CursorFor(BoardHandle handle) => handle switch
    {
        BoardHandle.North or BoardHandle.South => Cursors.SizeNS,
        BoardHandle.East or BoardHandle.West => Cursors.SizeWE,
        BoardHandle.NorthWest or BoardHandle.SouthEast => Cursors.SizeNWSE,
        BoardHandle.NorthEast or BoardHandle.SouthWest => Cursors.SizeNESW,
        _ => Cursors.Default
    };

    private void DrawZone(Graphics g, Theme theme, int index, BoardRect frame)
    {
        var zone = _zones[index];
        var rect = ToRect(BoardGeometry.ToView(zone.Rect, frame));
        var scale = ViewScale;
        var selected = _editMode && _selected == index;
        var hovered = !_editMode && _hover == index;
        var pressed = hovered && _pressed == index;

        var wireframe = _showWireframe;
        var alpha = pressed ? PressedFillAlpha : hovered ? HoverFillAlpha : selected ? SelectedFillAlpha : wireframe ? 0 : IdleFillAlpha;
        using var path = Theme.RoundedRect(rect, (float)(CornerRadiusPixels * scale));
        if (alpha > 0)
        {
            using var fill = new SolidBrush(Theme.WithAlpha(theme.Accent, alpha));
            g.FillPath(fill, path);
        }

        var borderColor = selected ? theme.AccentAlt : pressed ? theme.Text : wireframe ? WireframeOutline : Theme.WithAlpha(theme.Accent, BorderAlpha);
        var borderWidth = selected ? SelectedBorderWidthPixels : pressed ? PressedBorderWidthPixels : wireframe ? (float)Settings.WireframeThickness : BorderWidthPixels;
        using (var pen = new Pen(borderColor, borderWidth * (float)scale))
        {
            if (selected || (wireframe && Settings.WireframeDashed))
            {
                pen.DashStyle = DashStyle.Dash;
            }

            g.DrawPath(pen, path);
        }

        DrawLabel(g, theme, rect, zone.Name);
        if (selected)
        {
            DrawHandles(g, theme, rect);
        }

        if (!_editMode && Focused && _focus == index)
        {
            DrawFocusRing(g, rect, scale);
        }
    }

    private Color WireframeOutline => Color.FromArgb(Settings.WireframeAlpha, ColorTranslator.FromHtml(Settings.WireframeColor));

    private void DrawFocusRing(Graphics g, RectangleF rect, double scale)
    {
        var thickness = (float)(Settings.FocusThickness * scale);
        var ring = RectangleF.Inflate(rect, thickness, thickness);
        using var path = Theme.RoundedRect(ring, (float)(CornerRadiusPixels * scale) + thickness);
        using var pen = new Pen(ColorTranslator.FromHtml(Settings.FocusColor), thickness);
        g.DrawPath(pen, path);
    }

    private void DrawLabel(Graphics g, Theme theme, RectangleF rect, string text)
    {
        var inset = (float)(LabelInsetPixels * ViewScale);
        var pad = (float)(LabelPaddingPixels * ViewScale);
        var available = rect.Width - 2 * inset;
        if (string.IsNullOrWhiteSpace(text) || available < MinLabelWidthPixels)
        {
            return;
        }

        var measured = TextRenderer.MeasureText(text, _labelFont, new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        var height = measured.Height + pad;
        var width = Math.Min(available, measured.Width + 2 * pad);
        var pill = new RectangleF(rect.X + inset, rect.Y + inset, width, height);
        using (var pillPath = Theme.RoundedRect(pill, height / 2f))
        using (var pillBrush = new SolidBrush(Theme.WithAlpha(theme.Background, LabelBackgroundAlpha)))
        {
            g.FillPath(pillBrush, pillPath);
        }

        var textBounds = Rectangle.Round(new RectangleF(pill.X + pad / 2, pill.Y, pill.Width - pad, pill.Height));
        TextRenderer.DrawText(g, text, _labelFont, textBounds, theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }

    private void DrawHandles(Graphics g, Theme theme, RectangleF rect)
    {
        var half = (float)HandleHalfSize;
        var midX = rect.X + rect.Width / 2;
        var midY = rect.Y + rect.Height / 2;
        PointF[] points =
        [
            new(rect.X, rect.Y),
            new(midX, rect.Y),
            new(rect.Right, rect.Y),
            new(rect.Right, midY),
            new(rect.Right, rect.Bottom),
            new(midX, rect.Bottom),
            new(rect.X, rect.Bottom),
            new(rect.X, midY)
        ];
        using var fill = new SolidBrush(theme.Text);
        using var outline = new Pen(theme.Background, 1f);
        foreach (var point in points)
        {
            var square = new RectangleF(point.X - half, point.Y - half, half * 2, half * 2);
            g.FillRectangle(fill, square);
            g.DrawRectangle(outline, square.X, square.Y, square.Width, square.Height);
        }
    }

    private void DrawDraft(Graphics g, Theme theme, BoardRect view)
    {
        var rect = ToRect(view);
        using var path = Theme.RoundedRect(rect, (float)(CornerRadiusPixels * ViewScale));
        using (var fill = new SolidBrush(Theme.WithAlpha(theme.Accent, DraftFillAlpha)))
        {
            g.FillPath(fill, path);
        }

        using var pen = new Pen(theme.AccentAlt, BorderWidthPixels * (float)ViewScale) { DashStyle = DashStyle.Dash };
        g.DrawPath(pen, path);
    }
}
