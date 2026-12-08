namespace CueScript.Tests;

public class ServiceSessionTests
{
    private static readonly DateTime T0 = new(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);

    private static List<TriggerMapping> SampleTriggers() =>
    [
        new TriggerMapping { Word = "Song", Command = "Write-Output song" },
        new TriggerMapping { Word = "Message", Command = "Write-Output message" }
    ];

    private static ServiceSession SessionWithSampleLines()
    {
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(3) };
        session.LoadLines(
            new[]
            {
                "Song #142 Worthy, You Are Worthy",
                "God’s People Greet One Another",
                "Message: A Great Light Dawned"
            },
            SampleTriggers());
        return session;
    }

    [Fact]
    public void LoadLines_assigns_triggers_and_starts_idle()
    {
        var session = SessionWithSampleLines();
        Assert.Equal(3, session.Lines.Count);
        Assert.Null(session.CurrentIndex);
        Assert.True(session.Lines[0].HasScript);
        Assert.False(session.Lines[1].HasScript);
        Assert.True(session.Lines[2].HasScript);
        Assert.All(session.Lines, line =>
        {
            Assert.False(line.IsCurrent);
            Assert.False(line.IsVisited);
            Assert.Equal(0, line.RunCount);
        });
    }

    [Fact]
    public void Leaving_before_the_delay_does_not_run_or_turn_grey()
    {
        var session = SessionWithSampleLines();
        var commits = 0;
        session.Committed += (_, _) => commits++;

        session.Select(0, T0);
        session.Tick(T0 + TimeSpan.FromSeconds(2.9));
        session.Select(1, T0 + TimeSpan.FromSeconds(2.9));

        Assert.Equal(0, commits);
        Assert.False(session.Lines[0].IsVisited);
        Assert.Equal(0, session.Lines[0].RunCount);
        Assert.False(session.Lines[0].IsCurrent);
        Assert.True(session.Lines[1].IsCurrent);
    }

    [Fact]
    public void Staying_for_the_full_delay_commits_and_increments_the_count()
    {
        var session = SessionWithSampleLines();
        ServiceLine? committed = null;
        session.Committed += (_, e) => committed = e.Line;

        session.Select(0, T0);
        Assert.True(session.Lines[0].IsCurrent);
        Assert.False(session.Tick(T0 + TimeSpan.FromSeconds(2.9)));
        Assert.True(session.Tick(T0 + TimeSpan.FromSeconds(3)));

        Assert.NotNull(committed);
        Assert.Equal(0, committed!.Index);
        Assert.True(session.Lines[0].IsVisited);
        Assert.True(session.Lines[0].IsCurrent);
        Assert.Equal(1, session.Lines[0].RunCount);
        Assert.True(session.Lines[0].ShowCount);
    }

    [Fact]
    public void After_commit_the_line_stays_grey_when_the_highlight_moves_away()
    {
        var session = SessionWithSampleLines();
        session.Select(0, T0);
        session.Tick(T0 + TimeSpan.FromSeconds(3));
        session.Select(2, T0 + TimeSpan.FromSeconds(4));

        Assert.True(session.Lines[0].IsVisited);
        Assert.False(session.Lines[0].IsCurrent);
        Assert.Equal(1, session.Lines[0].RunCount);
        Assert.True(session.Lines[2].IsCurrent);
        Assert.False(session.Lines[2].IsVisited);
    }

    [Fact]
    public void Returning_to_the_line_that_ran_last_does_not_run_it_again_unless_Run_now()
    {
        var session = SessionWithSampleLines();
        var commits = 0;
        session.Committed += (_, _) => commits++;

        session.Select(0, T0);
        session.Tick(T0 + TimeSpan.FromSeconds(3));
        session.Select(1, T0 + TimeSpan.FromSeconds(4));
        session.Select(0, T0 + TimeSpan.FromSeconds(5));
        session.Tick(T0 + TimeSpan.FromSeconds(7.9));
        Assert.Equal(1, session.Lines[0].RunCount);
        session.Tick(T0 + TimeSpan.FromSeconds(8));

        // v1.7.0: coming back to the line+option that ran last does not rerun.
        Assert.Equal(1, commits);
        Assert.Equal(1, session.Lines[0].RunCount);
        session.RunNow(T0 + TimeSpan.FromSeconds(9));
        Assert.Equal(2, commits);
        Assert.Equal(2, session.Lines[0].RunCount);
        Assert.True(session.Lines[0].IsVisited);
        Assert.True(session.Lines[0].IsCurrent);
    }

    [Fact]
    public void Lines_without_a_script_turn_grey_but_show_no_count()
    {
        var session = SessionWithSampleLines();
        var commits = 0;
        var hadScript = true;
        session.Committed += (_, e) =>
        {
            commits++;
            hadScript = e.HasScript;
        };

        session.Select(1, T0);
        session.Tick(T0 + TimeSpan.FromSeconds(3));

        Assert.Equal(1, commits);
        Assert.False(hadScript);
        Assert.True(session.Lines[1].IsVisited);
        Assert.Equal(0, session.Lines[1].RunCount);
        Assert.False(session.Lines[1].ShowCount);
    }

    [Fact]
    public void Clicking_the_current_line_does_not_restart_the_delay()
    {
        var session = SessionWithSampleLines();
        session.Select(0, T0);
        session.Select(0, T0 + TimeSpan.FromSeconds(2));
        Assert.True(session.Tick(T0 + TimeSpan.FromSeconds(3)));
        Assert.Equal(1, session.Lines[0].RunCount);
    }

    [Fact]
    public void Zero_delay_commits_on_the_next_tick()
    {
        var session = SessionWithSampleLines();
        session.Delay = TimeSpan.Zero;
        session.Select(0, T0);
        Assert.True(session.Tick(T0));
        Assert.Equal(1, session.Lines[0].RunCount);
    }

    [Fact]
    public void Arrow_keys_wrap_from_no_selection_and_clamp_at_the_ends()
    {
        var session = SessionWithSampleLines();
        Assert.True(session.MoveBy(1, T0));
        Assert.Equal(0, session.CurrentIndex);
        session.MoveBy(10, T0 + TimeSpan.FromSeconds(1));
        Assert.Equal(2, session.CurrentIndex);
        session.MoveBy(-10, T0 + TimeSpan.FromSeconds(2));
        Assert.Equal(0, session.CurrentIndex);
    }

    [Fact]
    public void ResetVisitState_clears_grey_counts_and_selection()
    {
        var session = SessionWithSampleLines();
        session.Select(0, T0);
        session.Tick(T0 + TimeSpan.FromSeconds(3));
        session.ResetVisitState();

        Assert.Null(session.CurrentIndex);
        Assert.All(session.Lines, line =>
        {
            Assert.False(line.IsCurrent);
            Assert.False(line.IsVisited);
            Assert.Equal(0, line.RunCount);
        });
        Assert.Equal(3, session.Lines.Count);
    }

    [Fact]
    public void RemainingDelay_counts_down_until_commit()
    {
        var session = SessionWithSampleLines();
        session.Select(0, T0);
        Assert.Equal(TimeSpan.FromSeconds(3), session.RemainingDelay(T0));
        Assert.Equal(TimeSpan.FromSeconds(1), session.RemainingDelay(T0 + TimeSpan.FromSeconds(2)));
        session.Tick(T0 + TimeSpan.FromSeconds(3));
        Assert.Equal(TimeSpan.Zero, session.RemainingDelay(T0 + TimeSpan.FromSeconds(3)));
        Assert.False(session.IsPendingCommit);
    }
}
