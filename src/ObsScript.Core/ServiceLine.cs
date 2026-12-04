namespace ObsScript;

public sealed class ServiceLine
{
    public ServiceLine(int index, string text, TriggerMatch? trigger = null)
    {
        Index = index;
        Text = text;
        Trigger = trigger;
    }

    public int Index { get; }

    public string Text { get; }

    public TriggerMatch? Trigger { get; internal set; }

    public int RunCount { get; internal set; }

    /// <summary>True after the line stayed highlighted for the full delay at least once.</summary>
    public bool IsVisited { get; internal set; }

    public bool IsCurrent { get; internal set; }

    public bool HasScript => Trigger?.Mapping.HasScript == true;

    /// <summary>Show the run count once a script has actually been launched.</summary>
    public bool ShowCount => HasScript && RunCount > 0;
}

public sealed class ScriptCommitEventArgs : EventArgs
{
    public ScriptCommitEventArgs(ServiceLine line, DateTime utcNow)
    {
        Line = line;
        UtcNow = utcNow;
    }

    public ServiceLine Line { get; }

    public DateTime UtcNow { get; }

    public TriggerMatch? Trigger => Line.Trigger;

    public bool HasScript => Line.HasScript;
}
