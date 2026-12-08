namespace ObsScript;

public enum LineOption
{
    Main,
    Alt
}

public enum ServiceLineKind
{
    Item,
    Begin,
    End
}

public sealed class ServiceLine
{
    public ServiceLine(int index, string text, TriggerMatch? trigger = null, ServiceLineKind kind = ServiceLineKind.Item)
    {
        Index = index;
        Text = text;
        Trigger = trigger;
        Kind = kind;
    }

    public int Index { get; }

    public string Text { get; }

    public ServiceLineKind Kind { get; }

    public bool IsBookend => Kind is ServiceLineKind.Begin or ServiceLineKind.End;

    public TriggerMatch? Trigger { get; internal set; }

    /// <summary>How many times the main action has run. Kept as <see cref="RunCount"/> for compatibility.</summary>
    public int RunCount { get; internal set; }

    public int MainRunCount => RunCount;

    public int AltRunCount { get; internal set; }

    /// <summary>True after Main or Alt stayed highlighted for the full delay at least once.</summary>
    public bool IsVisited { get; internal set; }

    public bool MainVisited { get; internal set; }

    public bool AltVisited { get; internal set; }

    public bool IsCurrent { get; internal set; }

    /// <summary>Which option is selected while this line is current. Always Main when the line is not current.</summary>
    public LineOption SelectedOption { get; internal set; }

    /// <summary>
    /// True when this line matches a trigger but a condition such as
    /// <see cref="TriggerMapping.FirstOfSeries"/> withholds the main action and Alt.
    /// </summary>
    public bool ScriptSuppressed { get; internal set; }

    public bool HasScript => Trigger?.Mapping.HasScript == true && !ScriptSuppressed;

    public bool HasObsAction => Trigger?.Mapping.HasObsAction == true && !ScriptSuppressed;

    /// <summary>True when this line will run a Main step sequence after the delay.</summary>
    public bool HasAction => Trigger?.Mapping.HasAction == true && !ScriptSuppressed;

    /// <summary>
    /// True when this line has an Alt step sequence. FirstOfSeries also suppresses Alt
    /// on later lines in a group, so only the first line of the series offers Alt.
    /// </summary>
    public bool HasAlt => Trigger?.Mapping.HasAltScript == true && !ScriptSuppressed;

    /// <summary>Show the main run count once the main action has been launched.</summary>
    public bool ShowCount => HasAction && RunCount > 0;

    public bool ShowAltCount => HasAlt && AltRunCount > 0;
}

public sealed class ScriptCommitEventArgs : EventArgs
{
    public ScriptCommitEventArgs(ServiceLine line, DateTime utcNow, LineOption option = LineOption.Main)
    {
        Line = line;
        UtcNow = utcNow;
        Option = option;
    }

    public ServiceLine Line { get; }

    public DateTime UtcNow { get; }

    public LineOption Option { get; }

    public bool IsAlt => Option == LineOption.Alt;

    public TriggerMatch? Trigger => Line.Trigger;

    public bool HasScript => IsAlt ? Line.HasAlt : Line.HasScript;

    public bool HasObsAction => !IsAlt && Line.HasObsAction;

    public bool HasAction => IsAlt ? Line.HasAlt : Line.HasAction;

    public bool HasAlt => Line.HasAlt;
}
