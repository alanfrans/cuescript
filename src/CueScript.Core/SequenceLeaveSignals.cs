namespace CueScript;

/// <summary>
/// One leave token per running sequence. The highlight moving to a different
/// line cancels that token and it stays canceled if the line is selected again.
/// Main and Alt are the same line index, so switching them does not cancel.
/// </summary>
public sealed class SequenceLeaveSignals
{
    private readonly object _gate = new();
    private readonly List<SequenceLeaveRun> _runs = new();
    private int? _highlight;
    private bool _highlightKnown;

    /// <summary>
    /// Starts tracking a sequence that began on <paramref name="lineIndex"/>.
    /// Dispose the result when the sequence ends (that disposes its token source).
    /// If the highlight is already on a different line, the token is canceled now.
    /// </summary>
    public SequenceLeaveRun BeginRun(int lineIndex)
    {
        var run = new SequenceLeaveRun(lineIndex);
        var cancelNow = false;
        lock (_gate)
        {
            _runs.Add(run);
            run.Attach(this);
            if (_highlightKnown && _highlight != lineIndex)
            {
                run.Signaled = true;
                cancelNow = true;
            }
        }

        if (cancelNow)
        {
            run.Cancel();
        }

        return run;
    }

    /// <summary>
    /// Call when the highlighted line settles. <paramref name="lineIndex"/> null
    /// means nothing is highlighted (another cue list was loaded, or the selection was cleared).
    /// The same index again, including after a leave, does not clear a signaled run.
    /// </summary>
    public void NotifyHighlight(int? lineIndex)
    {
        SequenceLeaveRun[] pending;
        lock (_gate)
        {
            _highlight = lineIndex;
            _highlightKnown = true;
            pending = _runs.Where(run => !run.Signaled && run.LineIndex != lineIndex).ToArray();
            foreach (var run in pending)
            {
                run.Signaled = true;
            }
        }

        foreach (var run in pending)
        {
            run.Cancel();
        }
    }

    internal void End(SequenceLeaveRun run)
    {
        lock (_gate)
        {
            _runs.Remove(run);
        }

        run.DisposeSource();
    }
}

/// <summary>A running sequence's leave signal. Dispose it when the run ends.</summary>
public sealed class SequenceLeaveRun : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private SequenceLeaveSignals? _owner;

    internal SequenceLeaveRun(int lineIndex) => LineIndex = lineIndex;

    internal int LineIndex { get; }

    internal bool Signaled { get; set; }

    public CancellationToken Token => _cts.Token;

    internal void Attach(SequenceLeaveSignals owner) => _owner = owner;

    internal void Cancel()
    {
        try
        {
            _cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The sequence finished and disposed the source as the highlight moved.
        }
    }

    internal void DisposeSource()
    {
        try
        {
            _cts.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        var owner = Interlocked.Exchange(ref _owner, null);
        owner?.End(this);
    }
}
