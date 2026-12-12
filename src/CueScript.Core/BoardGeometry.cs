using System.Text.Json.Serialization;

namespace CueScript;

/// <summary>
/// Axis-aligned rectangle. Zones keep these in 0..1 units relative to the image; the view
/// uses pixels. Width and height are never negative.
/// </summary>
public readonly record struct BoardRect(
    [property: JsonPropertyName("x")] double X,
    [property: JsonPropertyName("y")] double Y,
    [property: JsonPropertyName("width")] double Width,
    [property: JsonPropertyName("height")] double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    /// <summary>Rectangle spanned by two corners, in either order.</summary>
    public static BoardRect FromCorners(double x1, double y1, double x2, double y2) =>
        new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));

    public bool Contains(double x, double y) => x >= X && x <= Right && y >= Y && y <= Bottom;

    /// <summary>Keeps the rectangle inside the unit square and at least <paramref name="minSize"/> on each side.</summary>
    public BoardRect ClampToUnit(double minSize)
    {
        var floor = Math.Clamp(minSize, 0, 1);
        var width = Within(Width, floor, 1);
        var height = Within(Height, floor, 1);
        return new BoardRect(Within(X, 0, 1 - width), Within(Y, 0, 1 - height), width, height);
    }

    public BoardRect Moved(double dx, double dy) =>
        new(Within(X + dx, 0, 1 - Width), Within(Y + dy, 0, 1 - Height), Width, Height);

    /// <summary>Moves the edges named by <paramref name="handle"/>. Other edges stay where they are.</summary>
    public BoardRect Resized(BoardHandle handle, double dx, double dy, double minSize)
    {
        var floor = Math.Clamp(minSize, 0, 1);
        var left = X;
        var top = Y;
        var right = Right;
        var bottom = Bottom;

        if (handle is BoardHandle.West or BoardHandle.NorthWest or BoardHandle.SouthWest)
        {
            left = Within(left + dx, 0, right - floor);
        }

        if (handle is BoardHandle.East or BoardHandle.NorthEast or BoardHandle.SouthEast)
        {
            right = Within(right + dx, left + floor, 1);
        }

        if (handle is BoardHandle.North or BoardHandle.NorthEast or BoardHandle.NorthWest)
        {
            top = Within(top + dy, 0, bottom - floor);
        }

        if (handle is BoardHandle.South or BoardHandle.SouthEast or BoardHandle.SouthWest)
        {
            bottom = Within(bottom + dy, top + floor, 1);
        }

        return new BoardRect(left, top, right - left, bottom - top);
    }

    internal static double Within(double value, double min, double max) => Math.Max(min, Math.Min(max, value));
}

/// <summary>Which part of a zone a pointer is over or dragging.</summary>
public enum BoardHandle
{
    None,
    Move,
    North,
    NorthEast,
    East,
    SouthEast,
    South,
    SouthWest,
    West,
    NorthWest
}

/// <summary>Maps between image-relative zone rectangles and view pixels. The image is letterboxed, never stretched.</summary>
public static class BoardGeometry
{
    /// <summary>Largest rectangle with the image's aspect ratio that fits in <paramref name="bounds"/>, centered.</summary>
    public static BoardRect FitRect(double imageWidth, double imageHeight, BoardRect bounds)
    {
        if (imageWidth <= 0 || imageHeight <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return new BoardRect(bounds.X, bounds.Y, 0, 0);
        }

        var scale = Math.Min(bounds.Width / imageWidth, bounds.Height / imageHeight);
        var width = imageWidth * scale;
        var height = imageHeight * scale;
        return new BoardRect(
            bounds.X + (bounds.Width - width) / 2,
            bounds.Y + (bounds.Height - height) / 2,
            width,
            height);
    }

    /// <summary>Image-relative rectangle to view coordinates, given where the image is drawn.</summary>
    public static BoardRect ToView(BoardRect normalized, BoardRect fit) => new(
        fit.X + normalized.X * fit.Width,
        fit.Y + normalized.Y * fit.Height,
        normalized.Width * fit.Width,
        normalized.Height * fit.Height);

    /// <summary>View rectangle to image-relative coordinates. The result is not clamped.</summary>
    public static BoardRect ToNormalized(BoardRect view, BoardRect fit)
    {
        if (fit.Width <= 0 || fit.Height <= 0)
        {
            return default;
        }

        return new BoardRect(
            (view.X - fit.X) / fit.Width,
            (view.Y - fit.Y) / fit.Height,
            view.Width / fit.Width,
            view.Height / fit.Height);
    }

    /// <summary>View point to image-relative coordinates, clamped to the image.</summary>
    public static (double X, double Y) ToNormalizedPoint(double x, double y, BoardRect fit)
    {
        if (fit.Width <= 0 || fit.Height <= 0)
        {
            return (0, 0);
        }

        return (
            BoardRect.Within((x - fit.X) / fit.Width, 0, 1),
            BoardRect.Within((y - fit.Y) / fit.Height, 0, 1));
    }

    /// <summary>
    /// Which resize handle is under the point, or <see cref="BoardHandle.None"/>. Corners win over
    /// edges. Handles are squares of <paramref name="tolerance"/> pixels centered on the rectangle's edge points.
    /// </summary>
    public static BoardHandle HandleAt(BoardRect view, double x, double y, double tolerance)
    {
        var half = tolerance;
        var midX = view.X + view.Width / 2;
        var midY = view.Y + view.Height / 2;
        (BoardHandle Handle, double X, double Y)[] candidates =
        [
            (BoardHandle.NorthWest, view.X, view.Y),
            (BoardHandle.NorthEast, view.Right, view.Y),
            (BoardHandle.SouthEast, view.Right, view.Bottom),
            (BoardHandle.SouthWest, view.X, view.Bottom),
            (BoardHandle.North, midX, view.Y),
            (BoardHandle.East, view.Right, midY),
            (BoardHandle.South, midX, view.Bottom),
            (BoardHandle.West, view.X, midY)
        ];

        foreach (var candidate in candidates)
        {
            if (Math.Abs(x - candidate.X) <= half && Math.Abs(y - candidate.Y) <= half)
            {
                return candidate.Handle;
            }
        }

        return BoardHandle.None;
    }

    /// <summary>Scales a size down so its longest side is at most <paramref name="maxDimension"/>. Never scales up.</summary>
    public static (int Width, int Height) ScaleToMaxDimension(int width, int height, int maxDimension)
    {
        if (width <= 0 || height <= 0 || maxDimension <= 0)
        {
            return (Math.Max(1, width), Math.Max(1, height));
        }

        var longest = Math.Max(width, height);
        if (longest <= maxDimension)
        {
            return (width, height);
        }

        var scale = maxDimension / (double)longest;
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }
}
