namespace CueScript.Tests;

public class BoardNavigationTests
{
    private const double Weight = 2;
    private const double ZoneSide = 0.1;

    [Fact]
    public void Empty_board_has_no_focus_target()
    {
        var zones = new List<BoardZone>();

        Assert.Null(BoardNavigation.TopLeft(zones));
        Assert.Null(BoardNavigation.Move(zones, null, BoardDirection.Right, Weight));
        Assert.Null(BoardNavigation.Move(zones, 0, BoardDirection.Down, Weight));
    }

    [Fact]
    public void Without_focus_the_top_left_zone_is_chosen_first()
    {
        var zones = new List<BoardZone>
        {
            Zone(0.5, 0.1),
            Zone(0.2, 0.1),
            Zone(0.0, 0.3)
        };

        Assert.Equal(1, BoardNavigation.TopLeft(zones));
        Assert.Equal(1, BoardNavigation.Move(zones, null, BoardDirection.Left, Weight));
        Assert.Equal(1, BoardNavigation.Move(zones, 9, BoardDirection.Right, Weight));
    }

    [Fact]
    public void Top_left_ties_go_to_the_earliest_zone()
    {
        var zones = new List<BoardZone> { Zone(0.3, 0.3), Zone(0.3, 0.3) };

        Assert.Equal(0, BoardNavigation.TopLeft(zones));
    }

    [Fact]
    public void Right_moves_to_the_zone_on_the_right_and_stops_at_the_edge()
    {
        var zones = Row();

        Assert.Equal(1, BoardNavigation.Move(zones, 0, BoardDirection.Right, Weight));
        Assert.Equal(2, BoardNavigation.Move(zones, 1, BoardDirection.Right, Weight));
        Assert.Equal(2, BoardNavigation.Move(zones, 2, BoardDirection.Right, Weight));
    }

    [Fact]
    public void Left_moves_to_the_zone_on_the_left_and_stops_at_the_edge()
    {
        var zones = Row();

        Assert.Equal(1, BoardNavigation.Move(zones, 2, BoardDirection.Left, Weight));
        Assert.Equal(0, BoardNavigation.Move(zones, 1, BoardDirection.Left, Weight));
        Assert.Equal(0, BoardNavigation.Move(zones, 0, BoardDirection.Left, Weight));
    }

    [Fact]
    public void Down_and_up_move_through_a_column()
    {
        var zones = Grid();

        Assert.Equal(2, BoardNavigation.Move(zones, 0, BoardDirection.Down, Weight));
        Assert.Equal(3, BoardNavigation.Move(zones, 1, BoardDirection.Down, Weight));
        Assert.Equal(0, BoardNavigation.Move(zones, 2, BoardDirection.Up, Weight));
        Assert.Equal(1, BoardNavigation.Move(zones, 3, BoardDirection.Up, Weight));
    }

    [Fact]
    public void Grid_arrows_stay_put_when_no_zone_lies_that_way()
    {
        var zones = Grid();

        Assert.Equal(0, BoardNavigation.Move(zones, 0, BoardDirection.Up, Weight));
        Assert.Equal(0, BoardNavigation.Move(zones, 0, BoardDirection.Left, Weight));
        Assert.Equal(3, BoardNavigation.Move(zones, 3, BoardDirection.Down, Weight));
        Assert.Equal(3, BoardNavigation.Move(zones, 3, BoardDirection.Right, Weight));
    }

    [Fact]
    public void Straight_neighbors_beat_diagonal_ones()
    {
        var zones = Grid();

        Assert.Equal(1, BoardNavigation.Move(zones, 0, BoardDirection.Right, Weight));
        Assert.Equal(2, BoardNavigation.Move(zones, 0, BoardDirection.Down, Weight));
    }

    [Fact]
    public void The_nearest_zone_in_the_direction_wins()
    {
        var zones = new List<BoardZone>
        {
            Zone(0.0, 0.5),
            Zone(0.6, 0.5),
            Zone(0.3, 0.5)
        };

        Assert.Equal(2, BoardNavigation.Move(zones, 0, BoardDirection.Right, Weight));
    }

    [Fact]
    public void Cross_weight_prefers_a_zone_straight_ahead_over_a_nearer_zone_off_to_the_side()
    {
        var zones = new List<BoardZone>
        {
            Zone(0.05, 0.45),
            Zone(0.35, 0.45),
            Zone(0.25, 0.75)
        };

        Assert.Equal(1, BoardNavigation.Move(zones, 0, BoardDirection.Right, Weight));
        Assert.Equal(2, BoardNavigation.Move(zones, 0, BoardDirection.Right, 0));
    }

    [Fact]
    public void Equal_scores_go_to_the_earlier_zone_regardless_of_position()
    {
        var origin = Zone(0.25, 0.25, 0.5, 0.5);
        var upperRight = Zone(0.5, 0.0, 0.5, 0.5);
        var lowerRight = Zone(0.5, 0.5, 0.5, 0.5);

        var upperFirst = new List<BoardZone> { origin, upperRight, lowerRight };
        var lowerFirst = new List<BoardZone> { origin, lowerRight, upperRight };

        Assert.Equal(1, BoardNavigation.Move(upperFirst, 0, BoardDirection.Right, Weight));
        Assert.Equal(1, BoardNavigation.Move(lowerFirst, 0, BoardDirection.Right, Weight));
    }

    [Fact]
    public void Zones_with_the_same_center_are_not_in_any_direction()
    {
        var zones = new List<BoardZone>
        {
            Zone(0.25, 0.25, 0.5, 0.5),
            new() { Name = "Dot", Rect = new BoardRect(0.5, 0.5, 0, 0) }
        };

        foreach (var direction in Enum.GetValues<BoardDirection>())
        {
            Assert.Equal(0, BoardNavigation.Move(zones, 0, direction, Weight));
        }
    }

    [Fact]
    public void A_single_zone_keeps_the_focus_in_every_direction()
    {
        var zones = new List<BoardZone> { Zone(0.4, 0.4) };

        foreach (var direction in Enum.GetValues<BoardDirection>())
        {
            Assert.Equal(0, BoardNavigation.Move(zones, 0, direction, Weight));
        }
    }

    [Fact]
    public void Negative_cross_weight_counts_as_zero()
    {
        var zones = new List<BoardZone>
        {
            Zone(0.05, 0.45),
            Zone(0.35, 0.45),
            Zone(0.25, 0.75)
        };

        Assert.Equal(2, BoardNavigation.Move(zones, 0, BoardDirection.Right, -5));
    }

    [Fact]
    public void Center_is_the_middle_of_the_rectangle()
    {
        var (x, y) = BoardNavigation.Center(new BoardRect(0.2, 0.4, 0.4, 0.2));

        Assert.Equal(0.4, x, precision: 9);
        Assert.Equal(0.5, y, precision: 9);
    }

    private static BoardZone Zone(double x, double y, double width = ZoneSide, double height = ZoneSide) =>
        new() { Name = $"Z{x:0.00}-{y:0.00}", Rect = new BoardRect(x, y, width, height) };

    private static List<BoardZone> Row() =>
    [
        Zone(0.0, 0.4),
        Zone(0.4, 0.4),
        Zone(0.8, 0.4)
    ];

    private static List<BoardZone> Grid() =>
    [
        Zone(0.0, 0.0, 0.4, 0.4),
        Zone(0.5, 0.0, 0.4, 0.4),
        Zone(0.0, 0.5, 0.4, 0.4),
        Zone(0.5, 0.5, 0.4, 0.4)
    ];
}
