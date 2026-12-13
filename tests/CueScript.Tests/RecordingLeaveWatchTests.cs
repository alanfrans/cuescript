using CueScript;

namespace CueScript.Tests;

public class RecordingLeaveWatchTests
{
    private static readonly DateTime T0 = new(2026, 12, 13, 19, 0, 0, DateTimeKind.Utc);

    private static ActionStep StartRecord() =>
        new() { Type = ActionStepType.Obs, ObsAction = ObsActionType.StartRecord };

    private static ActionStep StopRecord() =>
        new() { Type = ActionStepType.Obs, ObsAction = ObsActionType.StopRecord };

    private static ActionStep ToggleRecord() =>
        new() { Type = ActionStepType.Obs, ObsAction = ObsActionType.ToggleRecord };

    private static ActionStep Scene() =>
        new() { Type = ActionStepType.Obs, ObsAction = ObsActionType.SetCurrentProgramScene, ObsScene = "Host" };

    private static RecordingLeaveWatch Watch(int warningSeconds = 10, Func<DateTime>? clock = null)
    {
        var watch = new RecordingLeaveWatch(clock);
        watch.WarningSeconds = warningSeconds;
        return watch;
    }

    [Fact]
    public void StartRecord_then_leave_starts_a_countdown()
    {
        var watch = Watch();
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Welcome", StartRecord(), remainingAfter: [], T0);

        Assert.Equal(RecordingWatchPhase.Active, watch.Snapshot(T0).Phase);

        watch.OnHighlightChanged(1, T0.AddSeconds(1));
        var snap = watch.Snapshot(T0.AddSeconds(1));
        Assert.Equal(RecordingWatchPhase.Warning, snap.Phase);
        Assert.Equal(10, (int)Math.Ceiling(snap.Remaining.TotalSeconds));
        Assert.True(snap.CanStop);
        Assert.Equal(0, snap.OwnerIndex);
        Assert.Equal("Welcome", snap.OwnerText);
        Assert.Contains("will stop in 10 seconds", snap.Message, StringComparison.Ordinal);
        Assert.False(watch.Tick(T0.AddSeconds(1)));
    }

    [Fact]
    public void Keep_recording_cancels_the_auto_stop_and_further_leaves_do_not_warn()
    {
        var watch = Watch();
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Talk", StartRecord(), [], T0);
        watch.OnHighlightChanged(1, T0.AddSeconds(2));
        Assert.True(watch.KeepRecording());

        var held = watch.Snapshot(T0.AddSeconds(3));
        Assert.Equal(RecordingWatchPhase.Active, held.Phase);
        Assert.True(held.Held);
        Assert.Contains("Keeping the recording", held.Message, StringComparison.Ordinal);

        watch.OnHighlightChanged(2, T0.AddSeconds(4));
        Assert.Equal(RecordingWatchPhase.Active, watch.Snapshot(T0.AddSeconds(4)).Phase);
        Assert.False(watch.Tick(T0.AddSeconds(30)));
    }

    [Fact]
    public void Returning_to_the_owner_clears_held_so_the_next_leave_warns_again()
    {
        var watch = Watch();
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Talk", StartRecord(), [], T0);
        watch.OnHighlightChanged(1, T0.AddSeconds(1));
        watch.KeepRecording();
        watch.OnHighlightChanged(0, T0.AddSeconds(2));
        Assert.False(watch.Snapshot(T0.AddSeconds(2)).Held);

        watch.OnHighlightChanged(1, T0.AddSeconds(3));
        Assert.Equal(RecordingWatchPhase.Warning, watch.Snapshot(T0.AddSeconds(3)).Phase);
    }

    [Fact]
    public void Returning_to_the_owner_during_the_countdown_cancels_the_warning()
    {
        var watch = Watch();
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Talk", StartRecord(), [], T0);
        watch.OnHighlightChanged(1, T0.AddSeconds(1));
        watch.OnHighlightChanged(0, T0.AddSeconds(5));

        var snap = watch.Snapshot(T0.AddSeconds(5));
        Assert.Equal(RecordingWatchPhase.Active, snap.Phase);
        Assert.False(snap.Held);
        Assert.False(watch.Tick(T0.AddSeconds(20)));
    }

    [Fact]
    public void Tick_requests_stop_once_when_the_deadline_passes()
    {
        var now = T0;
        var watch = Watch(warningSeconds: 10, clock: () => now);
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Talk", StartRecord(), [], T0);
        watch.OnHighlightChanged(1, T0);

        now = T0.AddSeconds(9.2);
        Assert.False(watch.Tick());
        Assert.Equal(1, (int)Math.Ceiling(watch.Snapshot().Remaining.TotalSeconds));
        Assert.Contains("1 second", watch.Snapshot().Message, StringComparison.Ordinal);

        now = T0.AddSeconds(10);
        Assert.True(watch.Tick());
        Assert.True(watch.Snapshot().StopFired);
        Assert.Contains("stopping now", watch.Snapshot().Message, StringComparison.Ordinal);

        now = T0.AddSeconds(11);
        Assert.False(watch.Tick());
    }

    [Fact]
    public void Zero_warning_seconds_expires_immediately_on_leave()
    {
        var watch = Watch(warningSeconds: 0);
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Talk", StartRecord(), [], T0);
        watch.OnHighlightChanged(1, T0);
        Assert.True(watch.Tick(T0));
        Assert.Equal(TimeSpan.Zero, watch.Snapshot(T0).Remaining);
    }

    [Fact]
    public void Same_index_main_and_alt_does_not_start_the_warning()
    {
        var watch = Watch();
        watch.OnHighlightChanged(2, T0);
        watch.NoteObsStep(2, "Segment", StartRecord(), [], T0);
        watch.OnHighlightChanged(2, T0.AddSeconds(1));
        Assert.Equal(RecordingWatchPhase.Active, watch.Snapshot(T0.AddSeconds(1)).Phase);
        Assert.False(watch.Tick(T0.AddSeconds(20)));
    }

    [Fact]
    public void Sequence_that_will_stop_itself_does_not_arm()
    {
        var watch = Watch();
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Talk", StartRecord(), [new ActionStep { Type = ActionStepType.Delay, Seconds = 300, EndEarlyOnLeave = true }, StopRecord()], T0);
        watch.OnHighlightChanged(1, T0.AddSeconds(1));
        Assert.Equal(RecordingWatchPhase.Idle, watch.Snapshot(T0.AddSeconds(1)).Phase);
        Assert.False(watch.Tick(T0.AddSeconds(20)));
    }

    [Fact]
    public void StopRecord_or_obs_stopped_event_clears_a_warning()
    {
        var watch = Watch();
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Talk", StartRecord(), [], T0);
        watch.OnHighlightChanged(1, T0.AddSeconds(1));
        watch.NoteObsStep(1, "Break", StopRecord(), [], T0.AddSeconds(2));
        Assert.Equal(RecordingWatchPhase.Idle, watch.Snapshot(T0.AddSeconds(2)).Phase);

        watch.OnHighlightChanged(0, T0.AddSeconds(3));
        watch.NoteObsStep(0, "Talk", StartRecord(), [], T0.AddSeconds(3));
        watch.OnHighlightChanged(1, T0.AddSeconds(4));
        watch.NoteStopped();
        Assert.Equal(RecordingWatchPhase.Idle, watch.Snapshot(T0.AddSeconds(5)).Phase);
        Assert.False(watch.ShouldStopOnClose());
    }

    [Fact]
    public void A_new_StartRecord_replaces_the_owner()
    {
        var watch = Watch();
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "First", StartRecord(), [], T0);
        watch.OnHighlightChanged(3, T0.AddSeconds(2));
        Assert.Equal(RecordingWatchPhase.Warning, watch.Snapshot(T0.AddSeconds(2)).Phase);

        watch.NoteObsStep(3, "Second", StartRecord(), [], T0.AddSeconds(3));
        var snap = watch.Snapshot(T0.AddSeconds(3));
        Assert.Equal(RecordingWatchPhase.Active, snap.Phase);
        Assert.Equal(3, snap.OwnerIndex);
        Assert.Equal("Second", snap.OwnerText);
        Assert.False(snap.Held);
    }

    [Fact]
    public void StartRecord_after_the_operator_already_left_opens_the_warning()
    {
        var watch = Watch();
        watch.OnHighlightChanged(1, T0);
        watch.NoteObsStep(0, "Talk", StartRecord(), [], T0);
        var snap = watch.Snapshot(T0);
        Assert.Equal(RecordingWatchPhase.Warning, snap.Phase);
        Assert.Equal(0, snap.OwnerIndex);
    }

    [Fact]
    public void ToggleRecord_starts_when_idle_and_clears_when_already_tracking()
    {
        var watch = Watch();
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Talk", ToggleRecord(), [], T0);
        Assert.Equal(RecordingWatchPhase.Active, watch.Snapshot(T0).Phase);

        watch.NoteObsStep(0, "Talk", ToggleRecord(), [], T0.AddSeconds(1));
        Assert.Equal(RecordingWatchPhase.Idle, watch.Snapshot(T0.AddSeconds(1)).Phase);
    }

    [Fact]
    public void Keep_recording_does_nothing_when_idle()
    {
        var watch = Watch();
        Assert.False(watch.KeepRecording());
        Assert.Equal(RecordingWatchPhase.Idle, watch.Snapshot(T0).Phase);
    }

    [Fact]
    public void TryBeginStop_and_close_only_apply_while_a_stoppable_recording_is_tracked()
    {
        var watch = Watch();
        Assert.False(watch.TryBeginStop());
        Assert.False(watch.ShouldStopOnClose());

        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Talk", StartRecord(), [], T0);
        Assert.True(watch.TryBeginStop());
        Assert.False(watch.ShouldStopOnClose());

        watch.ResetStopFired();
        watch.OnHighlightChanged(1, T0.AddSeconds(1));
        Assert.True(watch.ShouldStopOnClose());
        Assert.True(watch.TryBeginStop());
    }

    [Fact]
    public void Held_recording_is_not_stopped_on_close()
    {
        var watch = Watch();
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Talk", StartRecord(), [], T0);
        watch.OnHighlightChanged(1, T0.AddSeconds(1));
        watch.KeepRecording();
        Assert.False(watch.ShouldStopOnClose());
    }

    [Fact]
    public void Scene_and_powershell_steps_do_not_arm()
    {
        var watch = Watch();
        watch.OnHighlightChanged(0, T0);
        watch.NoteObsStep(0, "Welcome", Scene(), [], T0);
        watch.NoteObsStep(
            0,
            "Welcome",
            new ActionStep { Type = ActionStepType.PowerShell, Command = "SendKeys" },
            [],
            T0);
        watch.OnHighlightChanged(1, T0.AddSeconds(1));
        Assert.Equal(RecordingWatchPhase.Idle, watch.Snapshot(T0.AddSeconds(1)).Phase);
    }

    [Fact]
    public void NormalizeSeconds_clamps_and_treats_negatives_as_the_default()
    {
        Assert.Equal(10, RecordingLeaveWatch.NormalizeSeconds(-4));
        Assert.Equal(0, RecordingLeaveWatch.NormalizeSeconds(0));
        Assert.Equal(600, RecordingLeaveWatch.NormalizeSeconds(9999));
        Assert.Equal(15, RecordingLeaveWatch.NormalizeSeconds(15));
    }

    [Fact]
    public void RemainingWillStop_looks_for_a_runnable_StopRecord()
    {
        Assert.False(RecordingSteps.RemainingWillStop(null));
        Assert.False(RecordingSteps.RemainingWillStop([]));
        Assert.False(RecordingSteps.RemainingWillStop([Scene(), new ActionStep { Type = ActionStepType.Delay, Seconds = 1 }]));
        Assert.True(RecordingSteps.RemainingWillStop([new ActionStep { Type = ActionStepType.Delay, Seconds = 300 }, StopRecord()]));
        Assert.False(RecordingSteps.RemainingWillStop([new ActionStep { Type = ActionStepType.Obs, ObsAction = ObsActionType.None }]));
    }
}
