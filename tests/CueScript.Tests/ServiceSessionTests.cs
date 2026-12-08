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

    [Fact]
    public void Moving_to_another_line_signals_leave_and_Main_Alt_on_the_same_line_does_not()
    {
        var session = ChoirSession();
        session.Select(0, T0);
        using var run = session.LeaveSignals.BeginRun(0);
        Assert.False(run.Token.IsCancellationRequested);

        session.Select(0, T0 + TimeSpan.FromSeconds(1));
        Assert.False(run.Token.IsCancellationRequested);

        Assert.True(session.MoveOption(1, T0 + TimeSpan.FromSeconds(2)));
        Assert.Equal(LineOption.Alt, session.CurrentLine!.SelectedOption);
        Assert.False(run.Token.IsCancellationRequested);

        Assert.True(session.MoveOption(-1, T0 + TimeSpan.FromSeconds(3)));
        Assert.False(run.Token.IsCancellationRequested);

        Assert.True(session.MoveBy(1, T0 + TimeSpan.FromSeconds(4)));
        Assert.Equal(1, session.CurrentIndex);
        Assert.True(run.Token.IsCancellationRequested);

        using var prayer = session.LeaveSignals.BeginRun(1);
        Assert.False(prayer.Token.IsCancellationRequested);

        Assert.True(session.MoveBy(1, T0 + TimeSpan.FromSeconds(5)));
        Assert.Equal(1, session.CurrentIndex);
        Assert.False(prayer.Token.IsCancellationRequested);
        Assert.True(run.Token.IsCancellationRequested);
    }

    [Fact]
    public void Returning_to_the_line_does_not_clear_the_leave_signal()
    {
        var session = ChoirSession();
        session.Select(0, T0);
        using var choir = session.LeaveSignals.BeginRun(0);
        session.Select(1, T0 + TimeSpan.FromSeconds(1));
        Assert.True(choir.Token.IsCancellationRequested);

        using var prayer = session.LeaveSignals.BeginRun(1);
        session.Select(0, T0 + TimeSpan.FromSeconds(2));
        Assert.True(choir.Token.IsCancellationRequested);
        Assert.True(prayer.Token.IsCancellationRequested);
    }

    [Fact]
    public void Loading_another_cue_list_or_clearing_the_selection_signals_leave()
    {
        var session = ChoirSession();
        session.Select(0, T0);
        using var run = session.LeaveSignals.BeginRun(0);
        session.LoadLines(["Something else"]);
        Assert.True(run.Token.IsCancellationRequested);

        session.Select(0, T0 + TimeSpan.FromSeconds(1));
        using var next = session.LeaveSignals.BeginRun(0);
        session.ResetVisitState();
        Assert.True(next.Token.IsCancellationRequested);
    }

    [Fact]
    public void Begin_and_End_count_as_a_different_line()
    {
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(3) };
        session.LoadLines(["Choir anthem"], includeBookends: true);
        Assert.Equal(ServiceLineKind.Begin, session.Lines[0].Kind);
        session.Select(1, T0);
        using var choir = session.LeaveSignals.BeginRun(1);
        session.MoveBy(1, T0 + TimeSpan.FromSeconds(1));
        Assert.Equal(ServiceLineKind.End, session.CurrentLine!.Kind);
        Assert.True(choir.Token.IsCancellationRequested);

        using var end = session.LeaveSignals.BeginRun(session.CurrentIndex!.Value);
        session.MoveBy(-2, T0 + TimeSpan.FromSeconds(2));
        Assert.Equal(ServiceLineKind.Begin, session.CurrentLine.Kind);
        Assert.True(end.Token.IsCancellationRequested);
    }

    [Fact]
    public void A_run_registered_after_the_highlight_already_moved_starts_signaled()
    {
        var signals = new SequenceLeaveSignals();
        signals.NotifyHighlight(1);
        using var late = signals.BeginRun(0);
        Assert.True(late.Token.IsCancellationRequested);

        using var staying = signals.BeginRun(1);
        Assert.False(staying.Token.IsCancellationRequested);
        signals.NotifyHighlight(1);
        Assert.False(staying.Token.IsCancellationRequested);

        late.Dispose();
        late.Dispose();
        signals.NotifyHighlight(2);
        Assert.True(staying.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task Leave_signals_can_be_canceled_and_disposed_from_another_thread()
    {
        var signals = new SequenceLeaveSignals();
        signals.NotifyHighlight(0);
        var runs = Enumerable.Range(0, 32).Select(_ => signals.BeginRun(0)).ToArray();
        var notify = Task.Run(() =>
        {
            for (var i = 0; i < 40; i++)
            {
                signals.NotifyHighlight(i % 2 == 0 ? 1 : 0);
            }
        });
        var dispose = Task.Run(() =>
        {
            foreach (var run in runs)
            {
                run.Dispose();
            }
        });

        await Task.WhenAny(Task.WhenAll(notify, dispose), Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.True(notify.IsCompletedSuccessfully);
        Assert.True(dispose.IsCompletedSuccessfully);
        signals.NotifyHighlight(3);
    }

    [Fact]
    public void Mcp_moves_load_and_auto_advance_signal_leave()
    {
        var noon = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(3) };
        session.LoadCues(
            [
                new CueItem
                {
                    Text = "Choir",
                    Order = 1,
                    Scheduled = noon,
                    Steps = [new ActionStep { Type = ActionStepType.Delay, Seconds = 300, EndEarlyOnLeave = true }]
                },
                new CueItem
                {
                    Text = "Prayer",
                    Order = 2,
                    Scheduled = noon.AddMinutes(5)
                }
            ],
            triggers: null,
            includeBookends: true);

        // Begin is 0, Choir is 1, Prayer is 2, End is 3. next_item and previous_item use MoveBy.
        session.Select(1, T0);
        using var choir = session.LeaveSignals.BeginRun(1);
        Assert.True(session.MoveBy(1, T0.AddSeconds(1)));
        Assert.Equal(2, session.CurrentIndex);
        Assert.True(choir.Token.IsCancellationRequested);

        using var prayer = session.LeaveSignals.BeginRun(2);
        Assert.True(session.MoveBy(-1, T0.AddSeconds(2)));
        Assert.Equal(1, session.CurrentIndex);
        Assert.True(prayer.Token.IsCancellationRequested);

        // go_to_item uses Select.
        using var backOnChoir = session.LeaveSignals.BeginRun(1);
        session.Select(2, LineOption.Main, T0.AddSeconds(3));
        Assert.True(backOnChoir.Token.IsCancellationRequested);

        // Auto-advance highlights the index CueAutoAdvance picks, through Select.
        using var onPrayer = session.LeaveSignals.BeginRun(2);
        var due = CueAutoAdvance.IndexAt(session.Lines, noon.AddMinutes(5));
        Assert.Equal(2, due);
        Assert.False(onPrayer.Token.IsCancellationRequested);
        session.Select(1, T0.AddSeconds(4));
        Assert.True(onPrayer.Token.IsCancellationRequested);

        using var waitingOnChoir = session.LeaveSignals.BeginRun(1);
        var advanceTo = CueAutoAdvance.IndexAt(session.Lines, noon.AddMinutes(5));
        Assert.NotNull(advanceTo);
        session.Select(advanceTo.Value, LineOption.Main, T0.AddSeconds(5));
        Assert.Equal(2, session.CurrentIndex);
        Assert.True(waitingOnChoir.Token.IsCancellationRequested);

        // load_cue_list replaces the list and clears the highlight.
        using var stillThere = session.LeaveSignals.BeginRun(2);
        session.LoadCues(
            [new CueItem { Text = "Other", Order = 1 }],
            triggers: null,
            includeBookends: false);
        Assert.Null(session.CurrentIndex);
        Assert.True(stillThere.Token.IsCancellationRequested);
    }

    private static ServiceSession ChoirSession()
    {
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(3) };
        session.LoadLines(
            ["Choir anthem", "Prayer"],
            [
                new TriggerMapping
                {
                    Word = "Choir",
                    Steps = [new ActionStep { Type = ActionStepType.Delay, Seconds = 300, EndEarlyOnLeave = true }],
                    AltSteps = [new ActionStep { Type = ActionStepType.Obs, ObsAction = ObsActionType.StopRecord }]
                },
                new TriggerMapping { Word = "Prayer", Command = "Write-Output prayer" }
            ]);
        return session;
    }
}
