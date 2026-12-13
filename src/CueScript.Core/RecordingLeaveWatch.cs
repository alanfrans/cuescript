namespace CueScript;

/// <summary>How a tracked recording can be stopped, if at all.</summary>
public enum RecordingStopKind
{
    None = 0,

    /// <summary>Started by an OBS StartRecord (or ToggleRecord) step. Stop with OBS StopRecord.</summary>
    ObsStopRecord
}

public enum RecordingWatchPhase
{
    Idle = 0,

    /// <summary>A cue started a recording. Either the highlight is still on that cue, or the operator chose Keep recording.</summary>
    Active,

    /// <summary>The operator left the recording cue. A countdown is running (or has expired and a stop is in flight).</summary>
    Warning
}

/// <summary>Point-in-time view of <see cref="RecordingLeaveWatch"/>. Remaining time uses the clock passed to Snapshot.</summary>
public sealed class RecordingLeaveSnapshot
{
    public RecordingWatchPhase Phase { get; init; }

    public RecordingStopKind StopKind { get; init; }

    public int? OwnerIndex { get; init; }

    public string? OwnerText { get; init; }

    public bool Held { get; init; }

    public bool CanStop { get; init; }

    public bool StopFired { get; init; }

    public TimeSpan Remaining { get; init; }

    public string Message { get; init; } = "";
}

/// <summary>
/// Classifies OBS record steps and whether a sequence will stop recording itself.
/// PowerShell, Open, and hotkey steps are not recording starts: CueScript cannot
/// reverse them, so they never arm the leave warning.
/// </summary>
public static class RecordingSteps
{
    public static bool IsStart(ActionStep step) =>
        step.Type == ActionStepType.Obs
        && step.ObsAction is ObsActionType.StartRecord or ObsActionType.ToggleRecord;

    public static bool IsExplicitStop(ActionStep step) =>
        step.Type == ActionStepType.Obs && step.ObsAction == ObsActionType.StopRecord;

    public static bool IsToggle(ActionStep step) =>
        step.Type == ActionStepType.Obs && step.ObsAction == ObsActionType.ToggleRecord;

    /// <summary>
    /// True when a later step will send OBS StopRecord. Those sequences already
    /// own stopping (including Delay + endEarlyOnLeave + StopRecord), so the
    /// leave watch does not arm.
    /// </summary>
    public static bool RemainingWillStop(IReadOnlyList<ActionStep>? remaining)
    {
        if (remaining is null || remaining.Count == 0)
        {
            return false;
        }

        foreach (var step in remaining)
        {
            if (IsExplicitStop(step) && step.IsRunnable)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Tracks a recording started by a cue and, when the highlight moves away,
/// counts down to an automatic stop. Times are passed in (or read from an
/// injected clock) so tests do not need a wall clock or a UI timer.
/// </summary>
public sealed class RecordingLeaveWatch
{
    public const int DefaultWarningSeconds = 10;
    public const int MaxWarningSeconds = 600;

    private readonly object _gate = new();
    private readonly Func<DateTime> _clock;

    private int _warningSeconds = DefaultWarningSeconds;
    private RecordingWatchPhase _phase = RecordingWatchPhase.Idle;
    private RecordingStopKind _stopKind = RecordingStopKind.None;
    private int? _ownerIndex;
    private string _ownerText = "";
    private int? _currentIndex;
    private bool _held;
    private bool _stopFired;
    private DateTime? _warningDeadlineUtc;

    public RecordingLeaveWatch(Func<DateTime>? utcNow = null)
    {
        _clock = utcNow ?? (() => DateTime.UtcNow);
    }

    public int WarningSeconds
    {
        get
        {
            lock (_gate)
            {
                return _warningSeconds;
            }
        }
        set
        {
            lock (_gate)
            {
                _warningSeconds = NormalizeSeconds(value);
            }
        }
    }

    public event EventHandler? Changed;

    public static int NormalizeSeconds(int seconds)
    {
        if (seconds < 0)
        {
            return DefaultWarningSeconds;
        }

        return Math.Min(seconds, MaxWarningSeconds);
    }

    public RecordingLeaveSnapshot Snapshot(DateTime? utcNow = null)
    {
        var now = utcNow ?? _clock();
        lock (_gate)
        {
            return SnapshotLocked(now);
        }
    }

    /// <summary>
    /// After an OBS step ran. <paramref name="remainingAfter"/> is the rest of
    /// that sequence. A StartRecord that is followed by StopRecord does not arm
    /// this watch. ToggleRecord starts the watch when idle, and stops it when
    /// a recording is already tracked.
    /// </summary>
    public void NoteObsStep(
        int ownerIndex,
        string? ownerText,
        ActionStep step,
        IReadOnlyList<ActionStep>? remainingAfter,
        DateTime? utcNow = null)
    {
        ArgumentNullException.ThrowIfNull(step);
        var now = utcNow ?? _clock();
        var changed = false;
        lock (_gate)
        {
            if (RecordingSteps.IsExplicitStop(step))
            {
                changed = ClearLocked();
            }
            else if (RecordingSteps.IsToggle(step))
            {
                if (_phase != RecordingWatchPhase.Idle)
                {
                    changed = ClearLocked();
                }
                else if (!RecordingSteps.RemainingWillStop(remainingAfter))
                {
                    changed = ArmLocked(ownerIndex, ownerText, now);
                }
            }
            else if (RecordingSteps.IsStart(step) && !RecordingSteps.RemainingWillStop(remainingAfter))
            {
                changed = ArmLocked(ownerIndex, ownerText, now);
            }
        }

        if (changed)
        {
            Notify();
        }
    }

    /// <summary>OBS reported the recording stopped, or a StopRecord step ran.</summary>
    public void NoteStopped()
    {
        bool changed;
        lock (_gate)
        {
            changed = ClearLocked();
        }

        if (changed)
        {
            Notify();
        }
    }

    /// <summary>
    /// The cue-list highlight moved. Same index (Main/Alt on one cue) is not
    /// leaving. A different index, or none, starts the warning unless Keep
    /// recording is in effect.
    /// </summary>
    public void OnHighlightChanged(int? currentIndex, DateTime? utcNow = null)
    {
        var now = utcNow ?? _clock();
        bool changed;
        lock (_gate)
        {
            changed = ApplyHighlightLocked(currentIndex, now);
        }

        if (changed)
        {
            Notify();
        }
    }

    /// <summary>
    /// Advance the countdown. Returns true once when the deadline is reached
    /// and the caller should send StopRecord. Further ticks return false until
    /// the recording is noted stopped, Keep recording is pressed, or Stop now
    /// is tried again after <see cref="ResetStopFired"/>.
    /// </summary>
    public bool Tick(DateTime? utcNow = null)
    {
        var now = utcNow ?? _clock();
        var shouldStop = false;
        var changed = false;
        lock (_gate)
        {
            if (_phase == RecordingWatchPhase.Warning
                && !_stopFired
                && _warningDeadlineUtc is DateTime deadline
                && now >= deadline)
            {
                _stopFired = true;
                shouldStop = _stopKind == RecordingStopKind.ObsStopRecord;
                changed = true;
            }
        }

        if (changed)
        {
            Notify();
        }

        return shouldStop;
    }

    /// <summary>Cancel the auto-stop. Further leaves do not warn until the operator returns to the recording cue.</summary>
    public bool KeepRecording()
    {
        bool changed;
        lock (_gate)
        {
            if (_phase == RecordingWatchPhase.Idle)
            {
                return false;
            }

            _held = true;
            _phase = RecordingWatchPhase.Active;
            _warningDeadlineUtc = null;
            _stopFired = false;
            changed = true;
        }

        if (changed)
        {
            Notify();
        }

        return true;
    }

    /// <summary>True when the Stop now control or MCP stop_recording should send OBS StopRecord.</summary>
    public bool TryBeginStop()
    {
        lock (_gate)
        {
            if (_phase == RecordingWatchPhase.Idle || _stopKind != RecordingStopKind.ObsStopRecord)
            {
                return false;
            }

            _stopFired = true;
            return true;
        }
    }

    /// <summary>Allow another auto-stop attempt after a failed StopRecord.</summary>
    public void ResetStopFired()
    {
        lock (_gate)
        {
            _stopFired = false;
        }
    }

    /// <summary>Closing the app during the leave warning should stop now; a held or still-on-owner recording is left running.</summary>
    public bool ShouldStopOnClose()
    {
        lock (_gate)
        {
            return _phase == RecordingWatchPhase.Warning && _stopKind == RecordingStopKind.ObsStopRecord;
        }
    }

    private bool ArmLocked(int ownerIndex, string? ownerText, DateTime now)
    {
        _ownerIndex = ownerIndex;
        _ownerText = string.IsNullOrWhiteSpace(ownerText) ? "this cue" : ownerText.Trim();
        _stopKind = RecordingStopKind.ObsStopRecord;
        _held = false;
        _stopFired = false;
        _warningDeadlineUtc = null;
        if (_currentIndex is int current && current != ownerIndex)
        {
            EnterWarningLocked(now);
        }
        else
        {
            _phase = RecordingWatchPhase.Active;
        }

        return true;
    }

    private bool ApplyHighlightLocked(int? currentIndex, DateTime now)
    {
        var previous = _currentIndex;
        _currentIndex = currentIndex;
        if (_phase == RecordingWatchPhase.Idle)
        {
            return previous != currentIndex;
        }

        if (currentIndex is int index && index == _ownerIndex)
        {
            var wasWarning = _phase == RecordingWatchPhase.Warning;
            var wasHeld = _held;
            _held = false;
            _phase = RecordingWatchPhase.Active;
            _warningDeadlineUtc = null;
            _stopFired = false;
            return wasWarning || wasHeld || previous != currentIndex;
        }

        if (_held)
        {
            _phase = RecordingWatchPhase.Active;
            _warningDeadlineUtc = null;
            return previous != currentIndex;
        }

        if (_phase == RecordingWatchPhase.Warning)
        {
            return previous != currentIndex;
        }

        EnterWarningLocked(now);
        return true;
    }

    private void EnterWarningLocked(DateTime now)
    {
        _phase = RecordingWatchPhase.Warning;
        _stopFired = false;
        _warningDeadlineUtc = now + TimeSpan.FromSeconds(_warningSeconds);
    }

    private bool ClearLocked()
    {
        if (_phase == RecordingWatchPhase.Idle
            && _stopKind == RecordingStopKind.None
            && _ownerIndex is null
            && !_held
            && !_stopFired)
        {
            return false;
        }

        _phase = RecordingWatchPhase.Idle;
        _stopKind = RecordingStopKind.None;
        _ownerIndex = null;
        _ownerText = "";
        _held = false;
        _stopFired = false;
        _warningDeadlineUtc = null;
        return true;
    }

    private RecordingLeaveSnapshot SnapshotLocked(DateTime now)
    {
        var remaining = TimeSpan.Zero;
        if (_phase == RecordingWatchPhase.Warning && _warningDeadlineUtc is DateTime deadline)
        {
            remaining = deadline > now ? deadline - now : TimeSpan.Zero;
        }

        return new RecordingLeaveSnapshot
        {
            Phase = _phase,
            StopKind = _stopKind,
            OwnerIndex = _ownerIndex,
            OwnerText = string.IsNullOrEmpty(_ownerText) ? null : _ownerText,
            Held = _held,
            CanStop = _stopKind == RecordingStopKind.ObsStopRecord,
            StopFired = _stopFired,
            Remaining = remaining,
            Message = FormatMessageLocked(remaining)
        };
    }

    private string FormatMessageLocked(TimeSpan remaining)
    {
        if (_phase == RecordingWatchPhase.Idle)
        {
            return "";
        }

        var item = string.IsNullOrEmpty(_ownerText) ? "this cue" : _ownerText;
        if (_stopKind != RecordingStopKind.ObsStopRecord)
        {
            return "“" + item + "” started a recording CueScript cannot stop. Stop it in that software if you need to.";
        }

        if (_phase == RecordingWatchPhase.Active)
        {
            return _held
                ? "Keeping the recording started by “" + item + "”."
                : "Recording started by “" + item + "”.";
        }

        var seconds = (int)Math.Ceiling(remaining.TotalSeconds);
        if (seconds <= 0 || _stopFired)
        {
            return "Recording started by “" + item + "” is stopping now.";
        }

        var unit = seconds == 1 ? "second" : "seconds";
        return "Recording started by “" + item + "” will stop in " + seconds + " " + unit + ".";
    }

    private void Notify() => Changed?.Invoke(this, EventArgs.Empty);
}
