using ObsScript;

namespace ObsScript.Tests;

public class NoRerunAndRecordingTests
{
    private static readonly DateTime T0 = new(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);

    private static ServiceSession Session()
    {
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(3) };
        var triggers = new[]
        {
            new TriggerMapping
            {
                Word = "Song",
                Steps = [new ActionStep { Type = ActionStepType.Obs, ObsAction = ObsActionType.StartRecord }],
                AltSteps = [new ActionStep { Type = ActionStepType.Delay, Seconds = 1 }]
            }
        };
        session.LoadLines(["Song one", "Song two", "Song three"], triggers);
        return session;
    }

    private static int RunAndCount(ServiceSession session, DateTime now)
    {
        var commits = 0;
        void Handler(object? s, ScriptCommitEventArgs e) => commits++;
        session.Committed += Handler;
        session.Tick(now);
        session.Committed -= Handler;
        return commits;
    }

    [Fact]
    public void Away_and_back_to_the_same_line_and_option_does_not_rerun()
    {
        var session = Session();
        session.Select(0, T0);
        Assert.Equal(1, RunAndCount(session, T0.AddSeconds(4)));

        // Move away without the other line running, then come back.
        session.Select(1, T0.AddSeconds(5));
        session.Select(0, T0.AddSeconds(6));

        Assert.False(session.IsPendingCommit);
        Assert.True(session.CurrentIsLastRun);
        Assert.Equal(0, RunAndCount(session, T0.AddSeconds(30)));
    }

    [Fact]
    public void Away_to_a_different_line_that_runs_then_back_does_run()
    {
        var session = Session();
        session.Select(0, T0);
        Assert.Equal(1, RunAndCount(session, T0.AddSeconds(4)));

        session.Select(1, T0.AddSeconds(5));
        Assert.Equal(1, RunAndCount(session, T0.AddSeconds(9)));

        session.Select(0, T0.AddSeconds(10));
        Assert.True(session.IsPendingCommit);
        Assert.Equal(1, RunAndCount(session, T0.AddSeconds(14)));
    }

    [Fact]
    public void Alt_still_runs_when_main_ran_last_and_vice_versa()
    {
        var session = Session();
        session.Select(0, T0);
        Assert.Equal(1, RunAndCount(session, T0.AddSeconds(4)));

        session.Select(0, LineOption.Alt, T0.AddSeconds(5));
        Assert.True(session.IsPendingCommit);
        Assert.Equal(1, RunAndCount(session, T0.AddSeconds(9)));
        Assert.Equal(LineOption.Alt, session.LastRunOption);

        session.Select(0, LineOption.Main, T0.AddSeconds(10));
        Assert.True(session.IsPendingCommit);
        Assert.Equal(1, RunAndCount(session, T0.AddSeconds(14)));
    }

    [Fact]
    public void Run_now_forces_a_rerun_and_reload_clears_the_memory()
    {
        var session = Session();
        session.Select(0, T0);
        Assert.Equal(1, RunAndCount(session, T0.AddSeconds(4)));
        session.Select(1, T0.AddSeconds(5));
        session.Select(0, T0.AddSeconds(6));
        Assert.Equal(0, RunAndCount(session, T0.AddSeconds(20)));

        var commits = 0;
        session.Committed += (_, _) => commits++;
        var line = session.RunNow(T0.AddSeconds(21));
        Assert.NotNull(line);
        Assert.Equal(1, commits);
        Assert.Equal(2, line!.RunCount);

        session.LoadLines(["Song one"], null);
        Assert.Null(session.LastRunIndex);
    }

    [Fact]
    public void Recording_names_format_sanitize_and_avoid_collisions()
    {
        var item = new RecordingItem("Sermon: The Light / Hope?", "Main", "Sermon", 3);
        var when = new DateTime(2026, 12, 6, 10, 30, 0);
        Assert.Equal("2026-12-06 Sermon The Light Hope", RecordingNaming.FormatName(null, item, when));
        Assert.Equal("2026-12-06 1030 Sermon Alt", RecordingNaming.FormatName("{date} {time} {trigger} {option}", item with { Option = "Alt" }, when));

        var longText = new string('a', 200);
        Assert.Equal(80, RecordingNaming.Sanitize(longText).Length);
        Assert.Equal("Recording", RecordingNaming.Sanitize("  ??  "));

        var existing = new HashSet<string> { Path.Combine("v", "2026-12-06 Sermon.mp4"), Path.Combine("v", "2026-12-06 Sermon (2).mp4") };
        Assert.Equal(Path.Combine("v", "2026-12-06 Sermon (3).mp4"),
            RecordingNaming.UniquePath("v", "2026-12-06 Sermon", ".mp4", existing.Contains));
    }

    [Fact]
    public void RecordStateChanged_events_are_parsed()
    {
        var started = RecordingNaming.ParseRecordStateChanged(
            """{"op":5,"d":{"eventType":"RecordStateChanged","eventIntent":64,"eventData":{"outputActive":true,"outputState":"OBS_WEBSOCKET_OUTPUT_STARTED"}}}""");
        Assert.NotNull(started);
        Assert.True(RecordingNaming.IsStarted(started!.OutputState));
        Assert.Null(started.OutputPath);

        var stopped = RecordingNaming.ParseRecordStateChanged(
            """{"op":5,"d":{"eventType":"RecordStateChanged","eventIntent":64,"eventData":{"outputActive":false,"outputState":"OBS_WEBSOCKET_OUTPUT_STOPPED","outputPath":"C:\\SundayVideos\\2026-12-06 10-00-00.mp4"}}}""");
        Assert.NotNull(stopped);
        Assert.True(RecordingNaming.IsStopped(stopped!.OutputState));
        Assert.Equal(@"C:\SundayVideos\2026-12-06 10-00-00.mp4", stopped.OutputPath);

        Assert.Null(RecordingNaming.ParseRecordStateChanged("""{"op":5,"d":{"eventType":"CurrentProgramSceneChanged","eventData":{}}}"""));
        Assert.Null(RecordingNaming.ParseRecordStateChanged("not json"));
    }
}
