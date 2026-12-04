using System.Text.RegularExpressions;

namespace ObsScript;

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
