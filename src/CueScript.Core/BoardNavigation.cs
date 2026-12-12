namespace CueScript;

/// <summary>Arrow-key direction on the image board.</summary>
public enum BoardDirection
{
    Left,
    Right,
    Up,
    Down
}

/// <summary>
/// Spatial focus movement between zones, judged by zone centers. Pure math so it can be tested
/// without a window.
/// </summary>
public static class BoardNavigation
{
    /// <summary>The top-left-most zone (smallest Y, then smallest X, then earliest drawn), or null when there are none.</summary>
    public static int? TopLeft(IReadOnlyList<BoardZone> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        int? best = null;
        for (var i = 0; i < zones.Count; i++)
        {
            if (best is not int current)
            {
                best = i;
                continue;
            }

            var candidate = zones[i].Rect;
            var existing = zones[current].Rect;
            if (candidate.Y < existing.Y || (candidate.Y == existing.Y && candidate.X < existing.X))
            {
                best = i;
            }
        }

        return best;
    }

    /// <summary>
    /// The zone to focus after pressing an arrow key. Candidates must lie strictly in the pressed
    /// direction from the current zone's center. The score is the distance along that direction plus
    /// <paramref name="crossWeight"/> times the distance across it, so a zone straight ahead beats a
    /// nearer zone far off to the side. Equal scores go to the earlier zone. With no candidate the focus
    /// stays put. With no focus yet (or a stale index) the top-left zone is chosen.
    /// </summary>
    public static int? Move(IReadOnlyList<BoardZone> zones, int? current, BoardDirection direction, double crossWeight)
    {
        ArgumentNullException.ThrowIfNull(zones);
        if (zones.Count == 0)
        {
            return null;
        }

        if (current is not int from || from < 0 || from >= zones.Count)
        {
            return TopLeft(zones);
        }

        var (originX, originY) = Center(zones[from].Rect);
        var weight = Math.Max(0, crossWeight);
        int? best = null;
        var bestScore = double.PositiveInfinity;
        for (var i = 0; i < zones.Count; i++)
        {
            if (i == from)
            {
                continue;
            }

            var (x, y) = Center(zones[i].Rect);
            var dx = x - originX;
            var dy = y - originY;
            double along;
            double across;
            switch (direction)
            {
                case BoardDirection.Right when dx > 0:
                    along = dx;
                    across = Math.Abs(dy);
                    break;
                case BoardDirection.Left when dx < 0:
                    along = -dx;
                    across = Math.Abs(dy);
                    break;
                case BoardDirection.Down when dy > 0:
                    along = dy;
                    across = Math.Abs(dx);
                    break;
                case BoardDirection.Up when dy < 0:
                    along = -dy;
                    across = Math.Abs(dx);
                    break;
                default:
                    continue;
            }

            var score = along + weight * across;
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        return best ?? from;
    }

    public static (double X, double Y) Center(BoardRect rect) => (rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
}
