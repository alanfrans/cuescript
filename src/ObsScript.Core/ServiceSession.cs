namespace ObsScript;

/// <summary>
/// Highlight / delay / run-count state machine for the order of service.
/// Times are passed in so the behavior can be tested without a wall clock.
/// </summary>
public sealed class ServiceSession
{
    private readonly List<ServiceLine> _lines = new();
    private DateTime? _highlightStartedUtc;
    private bool _committedThisHighlight;

    public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(AppConfig.DefaultDelaySeconds);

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

    public void LoadLines(IEnumerable<string> texts, IEnumerable<TriggerMapping>? triggers = null)
    {
        ArgumentNullException.ThrowIfNull(texts);
        _lines.Clear();
        CurrentIndex = null;
        _highlightStartedUtc = null;
        _committedThisHighlight = false;

        var triggerList = triggers?.ToList() ?? new List<TriggerMapping>();
        var index = 0;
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
    }

    public void ApplyTriggers(IEnumerable<TriggerMapping> triggers)
    {
        ArgumentNullException.ThrowIfNull(triggers);
        var triggerList = triggers.ToList();
        foreach (var line in _lines)
        {
            line.Trigger = TriggerMatcher.Match(line.Text, triggerList);
        }
    }

    public void Select(int index, DateTime utcNow)
    {
        if (_lines.Count == 0)
        {
            return;
        }

        if (index < 0 || index >= _lines.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        if (CurrentIndex == index)
        {
            return;
        }

        LeaveCurrent();
        CurrentIndex = index;
        var line = _lines[index];
        line.IsCurrent = true;
        _highlightStartedUtc = utcNow;
        _committedThisHighlight = false;
    }

    /// <summary>Moves the green highlight by <paramref name="delta"/> lines. Returns false if there are no lines.</summary>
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
        }

        Select(next, utcNow);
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
        line.IsVisited = true;
        if (line.HasScript)
        {
            line.RunCount++;
        }

        _committedThisHighlight = true;
        Committed?.Invoke(this, new ScriptCommitEventArgs(line, utcNow));
        return true;
    }

    /// <summary>Clears grey highlights, counts, and the current selection. Keeps the loaded lines.</summary>
    public void ResetVisitState()
    {
        foreach (var line in _lines)
        {
            line.IsCurrent = false;
            line.IsVisited = false;
            line.RunCount = 0;
        }

        CurrentIndex = null;
        _highlightStartedUtc = null;
        _committedThisHighlight = false;
    }

    private void LeaveCurrent()
    {
        if (CurrentIndex is int previous && previous >= 0 && previous < _lines.Count)
        {
            _lines[previous].IsCurrent = false;
        }

        CurrentIndex = null;
        _highlightStartedUtc = null;
        _committedThisHighlight = false;
    }
}
