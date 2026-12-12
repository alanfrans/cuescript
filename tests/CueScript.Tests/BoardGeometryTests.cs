namespace CueScript.Tests;

public class BoardGeometryTests
{
    [Fact]
    public void Fit_letterboxes_a_wide_image_and_centers_it()
    {
        var fit = BoardGeometry.FitRect(400, 200, new BoardRect(0, 0, 800, 800));

        AssertRect(new BoardRect(0, 200, 800, 400), fit);
    }

    [Fact]
    public void Fit_pillarboxes_a_tall_image_inside_an_offset_bounds()
    {
        var fit = BoardGeometry.FitRect(100, 200, new BoardRect(10, 20, 300, 200));

        Assert.Equal(100, fit.Width, precision: 6);
        Assert.Equal(200, fit.Height, precision: 6);
        Assert.Equal(10 + (300 - 100) / 2.0, fit.X, precision: 6);
        Assert.Equal(20, fit.Y, precision: 6);
    }

    [Fact]
    public void Fit_is_empty_when_the_image_or_the_view_has_no_size()
    {
        Assert.Equal(0, BoardGeometry.FitRect(0, 100, new BoardRect(0, 0, 50, 50)).Width);
        Assert.Equal(0, BoardGeometry.FitRect(100, 100, new BoardRect(0, 0, 0, 50)).Width);
    }

    [Fact]
    public void Zone_maps_to_view_and_back_without_drift()
    {
        var fit = new BoardRect(40, 60, 400, 300);
        var normalized = new BoardRect(0.25, 0.5, 0.5, 0.2);

        var view = BoardGeometry.ToView(normalized, fit);
        var back = BoardGeometry.ToNormalized(view, fit);

        AssertRect(new BoardRect(140, 210, 200, 60), view);
        Assert.Equal(normalized.X, back.X, precision: 9);
        Assert.Equal(normalized.Y, back.Y, precision: 9);
        Assert.Equal(normalized.Width, back.Width, precision: 9);
        Assert.Equal(normalized.Height, back.Height, precision: 9);
    }

    [Fact]
    public void Points_outside_the_image_are_clamped_to_the_edge()
    {
        var fit = new BoardRect(10, 10, 100, 50);

        Assert.Equal((0.0, 0.0), BoardGeometry.ToNormalizedPoint(-30, -4, fit));
        Assert.Equal((1.0, 1.0), BoardGeometry.ToNormalizedPoint(500, 500, fit));
        Assert.Equal((0.5, 0.5), BoardGeometry.ToNormalizedPoint(60, 35, fit));
    }

    [Fact]
    public void Rect_from_corners_is_order_independent()
    {
        AssertRect(new BoardRect(0.2, 0.3, 0.4, 0.5), BoardRect.FromCorners(0.6, 0.8, 0.2, 0.3));
    }

    [Fact]
    public void Clamp_keeps_a_rect_inside_the_image_and_above_the_minimum_size()
    {
        var clamped = new BoardRect(-0.2, 0.9, 0.001, 1.5).ClampToUnit(minSize: 0.05);

        Assert.Equal(0.0, clamped.X, precision: 9);
        Assert.Equal(0.05, clamped.Width, precision: 9);
        Assert.Equal(1.0, clamped.Height, precision: 9);
        Assert.Equal(0.0, clamped.Y, precision: 9);
    }

    [Fact]
    public void Move_stops_at_the_image_edge_without_changing_the_size()
    {
        var moved = new BoardRect(0.7, 0.1, 0.2, 0.2).Moved(0.5, -0.5);

        AssertRect(new BoardRect(0.8, 0.0, 0.2, 0.2), moved);
    }

    [Fact]
    public void Dragging_the_east_edge_past_the_image_stops_at_one()
    {
        var resized = new BoardRect(0.2, 0.2, 0.3, 0.3).Resized(BoardHandle.East, dx: 0.9, dy: 0, minSize: 0.02);

        AssertRect(new BoardRect(0.2, 0.2, 0.8, 0.3), resized);
    }

    [Fact]
    public void Dragging_a_corner_past_the_opposite_edge_keeps_the_minimum_size()
    {
        var resized = new BoardRect(0.2, 0.2, 0.3, 0.3).Resized(BoardHandle.NorthWest, dx: 0.5, dy: 0.5, minSize: 0.05);

        Assert.Equal(0.5 - 0.05, resized.X, precision: 9);
        Assert.Equal(0.5 - 0.05, resized.Y, precision: 9);
        Assert.Equal(0.05, resized.Width, precision: 9);
        Assert.Equal(0.05, resized.Height, precision: 9);
        Assert.Equal(0.5, resized.Right, precision: 9);
        Assert.Equal(0.5, resized.Bottom, precision: 9);
    }

    [Fact]
    public void Handle_hit_test_prefers_corners_and_reports_none_away_from_the_edges()
    {
        var view = new BoardRect(100, 100, 200, 100);

        Assert.Equal(BoardHandle.NorthWest, BoardGeometry.HandleAt(view, 102, 98, tolerance: 6));
        Assert.Equal(BoardHandle.SouthEast, BoardGeometry.HandleAt(view, 298, 201, tolerance: 6));
        Assert.Equal(BoardHandle.East, BoardGeometry.HandleAt(view, 300, 150, tolerance: 6));
        Assert.Equal(BoardHandle.North, BoardGeometry.HandleAt(view, 200, 101, tolerance: 6));
        Assert.Equal(BoardHandle.None, BoardGeometry.HandleAt(view, 200, 150, tolerance: 6));
    }

    [Fact]
    public void Hit_test_returns_the_topmost_zone_under_the_point()
    {
        var zones = new List<BoardZone>
        {
            new() { Name = "Back", Rect = new BoardRect(0, 0, 0.6, 0.6) },
            new() { Name = "Front", Rect = new BoardRect(0.3, 0.3, 0.6, 0.6) }
        };

        Assert.Equal(1, BoardZones.HitTest(zones, 0.4, 0.4));
        Assert.Equal(0, BoardZones.HitTest(zones, 0.1, 0.1));
        Assert.Null(BoardZones.HitTest(zones, 0.95, 0.05));
        Assert.Null(BoardZones.HitTest(new List<BoardZone>(), 0.5, 0.5));
    }

    [Fact]
    public void Hit_test_includes_the_zone_border()
    {
        var zones = new List<BoardZone> { new() { Name = "Edge", Rect = new BoardRect(0.2, 0.2, 0.2, 0.2) } };

        Assert.Equal(0, BoardZones.HitTest(zones, 0.4, 0.4));
        Assert.Null(BoardZones.HitTest(zones, 0.41, 0.41));
    }

    private static void AssertRect(BoardRect expected, BoardRect actual)
    {
        Assert.Equal(expected.X, actual.X, precision: 9);
        Assert.Equal(expected.Y, actual.Y, precision: 9);
        Assert.Equal(expected.Width, actual.Width, precision: 9);
        Assert.Equal(expected.Height, actual.Height, precision: 9);
    }

    [Theory]
    [InlineData(1600, 900, 1600, 1600, 900)]
    [InlineData(900, 1600, 1600, 900, 1600)]
    [InlineData(800, 600, 1600, 800, 600)]
    [InlineData(4000, 2000, 1000, 1000, 500)]
    public void Working_copy_scales_the_longest_side_down_only(int width, int height, int max, int expectedWidth, int expectedHeight)
    {
        var scaled = BoardGeometry.ScaleToMaxDimension(width, height, max);

        Assert.Equal((expectedWidth, expectedHeight), scaled);
    }
}
