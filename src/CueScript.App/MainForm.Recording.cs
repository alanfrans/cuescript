using CueScript;

namespace CueScript.App;

internal sealed partial class MainForm
{
    private readonly RecordingLeaveWatch _recordingWatch = new();
    private int _stoppingRecording;

    private void BindRecordingWatch()
    {
        _recordingWatch.WarningSeconds = _config.RecordingStopWarningSeconds;
        _recordingWatch.Changed += (_, _) =>
        {
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(RefreshRecordingBanner);
            }
        };
        _obs.RecordStateChanged += OnObsRecordStateChanged;
    }

    private void ApplyRecordingSettings()
    {
        _recordingWatch.WarningSeconds = _config.RecordingStopWarningSeconds;
    }

    private void OnObsRecordStateChanged(RecordStateEvent e)
    {
        if (!RecordingNaming.IsStopped(e.OutputState))
        {
            return;
        }

        _recordingWatch.NoteStopped();
    }

    private void SyncRecordingHighlight()
    {
        _recordingWatch.OnHighlightChanged(_session.CurrentIndex, DateTime.UtcNow);
        RefreshRecordingBanner();
        MaybeStopRecordingFromWatch();
    }

    private void TickRecordingWatch(DateTime utcNow)
    {
        if (_recordingWatch.Tick(utcNow))
        {
            _ = StopTrackedRecordingAsync(fromCountdown: true);
        }

        RefreshRecordingBanner();
    }

    private void RefreshRecordingBanner()
    {
        if (_recordingBanner is null)
        {
            return;
        }

        var snap = _recordingWatch.Snapshot(DateTime.UtcNow);
        if (snap.Phase == RecordingWatchPhase.Warning)
        {
            if (!_recordingBanner.Visible)
            {
                Log(snap.Message + " Keep recording to continue.");
            }

            _recordingBanner.ShowWarning(snap.Message, snap.CanStop);
        }
        else
        {
            _recordingBanner.HideWarning();
        }
    }

    private void OnKeepRecordingClicked()
    {
        if (_recordingWatch.KeepRecording())
        {
            var snap = _recordingWatch.Snapshot(DateTime.UtcNow);
            Log("Keeping recording started by “" + (snap.OwnerText ?? "this cue") + "”.");
            SetStatus(snap.Message);
        }

        RefreshRecordingBanner();
    }

    private void OnStopRecordingNowClicked() => _ = StopTrackedRecordingAsync(fromCountdown: false);

    internal CueRecordingResult KeepRecordingForMcp()
    {
        var before = CueRecordingStatus.FromWatch(_recordingWatch.Snapshot(DateTime.UtcNow));
        if (!_recordingWatch.KeepRecording())
        {
            return CueRecordingResult.Fail("No recording is waiting to auto-stop.", before);
        }

        var snap = _recordingWatch.Snapshot(DateTime.UtcNow);
        Log("Keeping recording started by “" + (snap.OwnerText ?? "this cue") + "” (MCP).");
        RefreshRecordingBanner();
        return CueRecordingResult.Success(snap.Message, CueRecordingStatus.FromWatch(snap));
    }

    internal CueRecordingResult StopRecordingForMcp()
    {
        var before = CueRecordingStatus.FromWatch(_recordingWatch.Snapshot(DateTime.UtcNow));
        if (!before.Active || !before.CanStop)
        {
            return CueRecordingResult.Fail("CueScript is not tracking a recording it can stop.", before);
        }

        _ = StopTrackedRecordingAsync(fromCountdown: false);
        return CueRecordingResult.Success(
            "Stopping the recording started by “" + (before.OwnerText ?? "this cue") + "”.",
            before);
    }

    internal CueRecordingStatus CaptureRecordingForMcp() =>
        CueRecordingStatus.FromWatch(_recordingWatch.Snapshot(DateTime.UtcNow));

    private void NoteRecordingStep(ServiceLine line, ActionStep step, IReadOnlyList<ActionStep> remaining)
    {
        if (line.Index < 0)
        {
            return;
        }

        _recordingWatch.NoteObsStep(line.Index, line.Text, step, remaining, DateTime.UtcNow);
    }

    private void MaybeStopRecordingFromWatch()
    {
        if (_recordingWatch.Tick(DateTime.UtcNow))
        {
            _ = StopTrackedRecordingAsync(fromCountdown: true);
        }
    }

    private async Task StopTrackedRecordingAsync(bool fromCountdown)
    {
        if (Interlocked.Exchange(ref _stoppingRecording, 1) == 1)
        {
            return;
        }

        try
        {
            if (!_recordingWatch.TryBeginStop())
            {
                return;
            }

            var snap = _recordingWatch.Snapshot(DateTime.UtcNow);
            var reason = fromCountdown
                ? "Leave-recording countdown ended"
                : "Stop recording requested";
            LogFromRun(reason + ": sending OBS StopRecord for “" + (snap.OwnerText ?? "this cue") + "”.");
            var step = new ActionStep { Type = ActionStepType.Obs, ObsAction = ObsActionType.StopRecord };
            try
            {
                await _obs.ExecuteAsync(step, LogFromRun, CancellationToken.None).ConfigureAwait(false);
                // ExecuteAsync logs OBS errors instead of throwing. RecordStateChanged
                // STOPPED is what clears the watch so a failed stop does not pretend.
            }
            catch (Exception ex)
            {
                _recordingWatch.ResetStopFired();
                LogFromRun("Could not stop recording: " + ex.Message);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _stoppingRecording, 0);
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(RefreshRecordingBanner);
            }
        }
    }

    private void StopRecordingIfClosing()
    {
        if (!_recordingWatch.ShouldStopOnClose())
        {
            return;
        }

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var step = new ActionStep { Type = ActionStepType.Obs, ObsAction = ObsActionType.StopRecord };
            _obs.ExecuteAsync(step, LogFromRun, cts.Token).GetAwaiter().GetResult();
            _recordingWatch.NoteStopped();
        }
        catch (Exception ex)
        {
            Log("Could not stop recording on close: " + ex.Message);
        }
    }
}
