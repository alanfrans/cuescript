using System.Text.RegularExpressions;

namespace CueScript;

public sealed class TriggerMatch
{
    public TriggerMatch(TriggerMapping mapping, int triggerIndex)
    {
        Mapping = mapping;
        TriggerIndex = triggerIndex;
    }

    public TriggerMapping Mapping { get; }

    public int TriggerIndex { get; }

    public string Word => Mapping.Word;
}

/// <summary>
/// Maps a service line to a trigger by case-insensitive whole-word or whole-phrase match.
/// The first matching trigger in config order wins.
/// </summary>
public static class TriggerMatcher
{
    public static TriggerMatch? Match(string? line, IEnumerable<TriggerMapping> triggers)
    {
        ArgumentNullException.ThrowIfNull(triggers);
        var haystack = TextNormalize.ForMatch(line);
        if (haystack.Length == 0)
        {
            return null;
        }

        var index = 0;
        foreach (var trigger in triggers)
        {
            var word = TextNormalize.ForMatch(trigger.Word);
            if (word.Length > 0 && ContainsWholePhrase(haystack, word))
            {
                return new TriggerMatch(trigger, index);
            }

            index++;
        }

        return null;
    }

    /// <summary>
    /// Applies per-trigger conditions such as <see cref="TriggerMapping.FirstOfSeries"/>.
    /// Call after each line's <see cref="ServiceLine.Trigger"/> has been assigned.
    /// </summary>
    public static void ApplyConditions(IReadOnlyList<ServiceLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            line.ScriptSuppressed = ShouldSuppressFirstOfSeries(line, i > 0 ? lines[i - 1] : null);
        }
    }

    internal static bool ShouldSuppressFirstOfSeries(ServiceLine line, ServiceLine? previous)
    {
        if (line.IsBookend || previous is { IsBookend: true })
        {
            return false;
        }

        if (line.Trigger is null || !line.Trigger.Mapping.FirstOfSeries)
        {
            return false;
        }

        // A new series starts when the previous line's text does not also match this trigger.
        return previous is not null && ContainsWholePhrase(previous.Text, line.Trigger.Word);
    }

    public static bool ContainsWholePhrase(string line, string phrase)
    {
        var haystack = TextNormalize.ForMatch(line);
        var needle = TextNormalize.ForMatch(phrase);
        if (haystack.Length == 0 || needle.Length == 0)
        {
            return false;
        }

        var pattern = $@"\b{Regex.Escape(needle)}\b";
        return Regex.IsMatch(haystack, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
