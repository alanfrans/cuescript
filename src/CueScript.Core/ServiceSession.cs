namespace CueScript;

/// <summary>
/// Highlight / delay / run-count state machine for the order of service.
/// Times are passed in so the behavior can be tested without a wall clock.
/// </summary>
public sealed class ServiceSession
{
    private readonly List<ServiceLine> _lines = new();
    private DateTime? _highlightStartedUtc;
    private bool _committedThisHighlight;

    /// <summary>Index of the line whose sequence ran last (Main or Alt). Used to avoid reruns when coming back.</summary>
    public int? LastRunIndex { get; private set; }

    public LineOption? LastRunOption { get; private set; }

    /// <summary>True when the current selection is the line+option that ran last, so no dwell and no rerun.</summary>
    public bool CurrentIsLastRun =>
        CurrentIndex is int index && LastRunIndex == index &&
        LastRunOption == _lines[index].SelectedOption;

    public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(AppConfig.DefaultDelaySeconds);

    /// <summary>
    /// Leave tokens for sequences started from the cue list. Signaled when the
    /// highlight moves to a different line (arrows, click, Next/Prev, Begin/End,
    /// MCP next/previous/go-to, auto-advance, or loading another cue list).
    /// Main/Alt on the same line does not signal.
    /// </summary>
    public SequenceLeaveSignals LeaveSignals { get; } = new();

    public int? CurrentIndex { get; private set; }

    public IReadOnlyList<ServiceLine> Lines => _lines;

    public ServiceLine? CurrentLine =>
        CurrentIndex is int index && index >= 0 && index < _lines.Count ? _lines[index] : null;

    /// <summary>
    /// Raised when a line has stayed green for the full delay. The UI should start the
    /// associated script (if any) without blocking. Count is incremented before this fires.
    /// </summary>
    public event EventHandler<ScriptCommitEventArgs>? Committed;

    /// <summary>
    /// Remaining time until the current highlight commits, or <see cref="TimeSpan.Zero"/>
    /// if it already has or nothing is selected.
    /// </summary>
    public TimeSpan RemainingDelay(DateTime utcNow)
    {
        if (CurrentIndex is null || _committedThisHighlight || _highlightStartedUtc is null)
        {
            return TimeSpan.Zero;
        }

        var due = _highlightStartedUtc.Value + Delay;
        return due > utcNow ? due - utcNow : TimeSpan.Zero;
    }

    public bool IsPendingCommit => CurrentIndex is not null && !_committedThisHighlight;

    public void LoadLines(IEnumerable<string> texts, IEnumerable<TriggerMapping>? triggers = null) =>
        LoadLines(texts, triggers, includeBookends: false, begin: null, end: null);

    public void LoadLines(IEnumerable<string> texts, bool includeBookends, TriggerMapping? begin = null, TriggerMapping? end = null) =>
        LoadLines(texts, triggers: null, includeBookends, begin, end);

    public void LoadLines(
        IEnumerable<string> texts,
        IEnumerable<TriggerMapping>? triggers,
        bool includeBookends,
        TriggerMapping? begin = null,
        TriggerMapping? end = null)
    {
        ArgumentNullException.ThrowIfNull(texts);
        _lines.Clear();
        CurrentIndex = null;
        _highlightStartedUtc = null;
        _committedThisHighlight = false;
        ClearLastRun();

        var triggerList = triggers?.ToList() ?? new List<TriggerMapping>();
        var index = 0;
        if (includeBookends)
        {
            _lines.Add(CreateBookend(index++, ServiceLineKind.Begin, begin));
        }

        foreach (var text in texts)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var line = new ServiceLine(index, text, TriggerMatcher.Match(text, triggerList));
            _lines.Add(line);
            index++;
        }

        if (includeBookends)
        {
            _lines.Add(CreateBookend(index, ServiceLineKind.End, end));
        }

        TriggerMatcher.ApplyConditions(_lines);
        LeaveSignals.NotifyHighlight(null);
    }

    /// <summary>Loads cue items, including optional times and inline steps. Bookends are optional.</summary>
    public void LoadCues(
        IEnumerable<CueItem> items,
        IEnumerable<TriggerMapping>? triggers,
        bool includeBookends,
        TriggerMapping? begin = null,
        TriggerMapping? end = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        _lines.Clear();
        CurrentIndex = null;
        _highlightStartedUtc = null;
        _committedThisHighlight = false;
        ClearLastRun();

        var triggerList = triggers?.ToList() ?? new List<TriggerMapping>();
        var index = 0;
        if (includeBookends)
        {
            _lines.Add(CreateBookend(index++, ServiceLineKind.Begin, begin));
        }

        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Text))
            {
                continue;
            }

            var line = new ServiceLine(index, item.Text.Trim(), MatchCue(item, triggerList))
            {
                TimeLabel = item.TimeLabel,
                Scheduled = item.Scheduled,
                PreserveTrigger = HasInlineSteps(item)
            };
            _lines.Add(line);
            index++;
        }

        if (includeBookends)
        {
            _lines.Add(CreateBookend(index, ServiceLineKind.End, end));
        }

        TriggerMatcher.ApplyConditions(_lines);
        LeaveSignals.NotifyHighlight(null);
    }

    private static bool HasInlineSteps(CueItem item) =>
        item.Steps is { Count: > 0 } || item.AltSteps is { Count: > 0 };

    private static TriggerMatch? MatchCue(CueItem item, List<TriggerMapping> triggers)
    {
        if (!HasInlineSteps(item))
        {
            return TriggerMatcher.Match(item.Text, triggers);
        }

        return new TriggerMatch(new TriggerMapping
        {
            Word = item.Text.Trim(),
            Steps = item.Steps?.ToList() ?? new List<ActionStep>(),
            AltSteps = item.AltSteps?.ToList() ?? new List<ActionStep>()
        }, -1);
    }

    public void ApplyTriggers(IEnumerable<TriggerMapping> triggers, TriggerMapping? begin = null, TriggerMapping? end = null)
    {
        ArgumentNullException.ThrowIfNull(triggers);
        var triggerList = triggers.ToList();
        foreach (var line in _lines)
        {
            if (line.PreserveTrigger)
            {
                continue;
            }

            line.Trigger = line.Kind switch
            {
                ServiceLineKind.Begin => new TriggerMatch(AppConfig.EnsureBookend(begin, "Begin"), -1),
                ServiceLineKind.End => new TriggerMatch(AppConfig.EnsureBookend(end, "End"), -1),
                _ => TriggerMatcher.Match(line.Text, triggerList)
            };
        }

        TriggerMatcher.ApplyConditions(_lines);
    }

    private static ServiceLine CreateBookend(int index, ServiceLineKind kind, TriggerMapping? mapping)
    {
        var word = kind == ServiceLineKind.Begin ? "Begin" : "End";
        return new ServiceLine(index, word, new TriggerMatch(AppConfig.EnsureBookend(mapping, word), -1), kind);
    }

    public void Select(int index, DateTime utcNow) => Select(index, LineOption.Main, utcNow);

    public void Select(int index, LineOption option, DateTime utcNow)
    {
        if (_lines.Count == 0)
        {
            return;
        }

        if (index < 0 || index >= _lines.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        var line = _lines[index];
        if (option == LineOption.Alt && !line.HasAlt)
        {
            option = LineOption.Main;
        }

        if (CurrentIndex == index && line.SelectedOption == option)
        {
            return;
        }

        if (CurrentIndex == index)
        {
            line.SelectedOption = option;
            StartHighlight(utcNow);
            LeaveSignals.NotifyHighlight(index);
            return;
        }

        LeaveCurrent();
        CurrentIndex = index;
        line.IsCurrent = true;
        line.SelectedOption = option;
        StartHighlight(utcNow);
        LeaveSignals.NotifyHighlight(index);
    }

    private void StartHighlight(DateTime utcNow)
    {
        if (CurrentIsLastRun)
        {
            // Coming back to the line+option that ran last: no dwell, no rerun.
            _highlightStartedUtc = null;
            _committedThisHighlight = true;
            return;
        }

        _highlightStartedUtc = utcNow;
        _committedThisHighlight = false;
    }

    /// <summary>Moves the green highlight by <paramref name="delta"/> lines, landing on Main. Returns false if there are no lines.</summary>
    public bool MoveBy(int delta, DateTime utcNow)
    {
        if (_lines.Count == 0)
        {
            return false;
        }

        int next;
        if (CurrentIndex is null)
        {
            next = delta >= 0 ? 0 : _lines.Count - 1;
        }
        else
        {
            next = Math.Clamp(CurrentIndex.Value + delta, 0, _lines.Count - 1);
            if (next == CurrentIndex.Value)
            {
                return true;
            }
        }

        Select(next, LineOption.Main, utcNow);
        return true;
    }

    /// <summary>
    /// Moves between Main and Alt on the current line.
    /// A positive delta selects Alt (no-op if the line has no Alt or Alt is already selected).
    /// A negative delta selects Main (no-op if Main is already selected).
    /// </summary>
    public bool MoveOption(int delta, DateTime utcNow)
    {
        if (CurrentIndex is null || _lines.Count == 0 || delta == 0)
        {
            return false;
        }

        var line = _lines[CurrentIndex.Value];
        if (delta > 0)
        {
            if (!line.HasAlt || line.SelectedOption == LineOption.Alt)
            {
                return false;
            }

            Select(CurrentIndex.Value, LineOption.Alt, utcNow);
            return true;
        }

        if (line.SelectedOption != LineOption.Alt)
        {
            return false;
        }

        Select(CurrentIndex.Value, LineOption.Main, utcNow);
        return true;
    }

    /// <summary>
    /// Commits the current line if it has stayed highlighted for the full delay.
    /// Call this on a short timer from the UI.
    /// </summary>
    public bool Tick(DateTime utcNow)
    {
        if (CurrentIndex is null || _committedThisHighlight || _highlightStartedUtc is null)
        {
            return false;
        }

        if (utcNow - _highlightStartedUtc.Value < Delay)
        {
            return false;
        }

        var line = _lines[CurrentIndex.Value];
        var option = line.SelectedOption;
        line.IsVisited = true;
        if (option == LineOption.Alt)
        {
            line.AltVisited = true;
            if (line.HasAlt)
            {
                line.AltRunCount++;
            }
        }
        else
        {
            line.MainVisited = true;
            if (line.HasAction)
            {
                line.RunCount++;
            }
        }

        _committedThisHighlight = true;
        LastRunIndex = CurrentIndex;
        LastRunOption = option;
        Committed?.Invoke(this, new ScriptCommitEventArgs(line, utcNow, option));
        return true;
    }

    /// <summary>
    /// Forces the current line+option to run now (Enter or double-click), even if it ran last.
    /// Returns the committed line, or null if nothing is selected.
    /// </summary>
    public ServiceLine? RunNow(DateTime utcNow)
    {
        if (CurrentIndex is null)
        {
            return null;
        }

        var line = _lines[CurrentIndex.Value];
        var option = line.SelectedOption;
        line.IsVisited = true;
        if (option == LineOption.Alt)
        {
            line.AltVisited = true;
            if (line.HasAlt)
            {
                line.AltRunCount++;
            }
        }
        else
        {
            line.MainVisited = true;
            if (line.HasAction)
            {
                line.RunCount++;
            }
        }

        _highlightStartedUtc = null;
        _committedThisHighlight = true;
        LastRunIndex = CurrentIndex;
        LastRunOption = option;
        Committed?.Invoke(this, new ScriptCommitEventArgs(line, utcNow, option));
        return line;
    }

    /// <summary>Forgets which line ran last, so the next selection starts the dwell again.</summary>
    public void ClearLastRun()
    {
        LastRunIndex = null;
        LastRunOption = null;
    }

    /// <summary>Clears grey highlights, counts, and the current selection. Keeps the loaded lines.</summary>
    public void ResetVisitState()
    {
        foreach (var line in _lines)
        {
            line.IsCurrent = false;
            line.IsVisited = false;
            line.MainVisited = false;
            line.AltVisited = false;
            line.RunCount = 0;
            line.AltRunCount = 0;
            line.SelectedOption = LineOption.Main;
        }

        CurrentIndex = null;
        _highlightStartedUtc = null;
        _committedThisHighlight = false;
        LeaveSignals.NotifyHighlight(null);
    }

    private void LeaveCurrent()
    {
        if (CurrentIndex is int previous && previous >= 0 && previous < _lines.Count)
        {
            _lines[previous].IsCurrent = false;
            _lines[previous].SelectedOption = LineOption.Main;
        }

        CurrentIndex = null;
        _highlightStartedUtc = null;
        _committedThisHighlight = false;
    }
}
