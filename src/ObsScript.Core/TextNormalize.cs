using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ObsScript;

/// <summary>
/// Shared text cleanup used by the bulletin parser and trigger matching.
/// </summary>
internal static class TextNormalize
{
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    public static string ForDisplay(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var value = WebUtility.HtmlDecode(text);
        value = value.Replace('\u00A0', ' ')
            .Replace('\t', ' ')
            .Replace('\r', ' ')
            .Replace('\n', ' ');
        return Whitespace.Replace(value, " ").Trim();
    }

    public static string ForMatch(string? text)
    {
        var value = ForDisplay(text);
        return value
            .Replace('\u2018', '\'')
            .Replace('\u2019', '\'')
            .Replace('\u201B', '\'')
            .Replace('\u2032', '\'')
            .Replace('\u201C', '"')
            .Replace('\u201D', '"');
    }

    public static string StripTags(string? html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return string.Empty;
        }

        var value = Regex.Replace(html, @"<(script|style)\b[^>]*>.*?</\1>", " ",
            RegexOptions.Singleline | RegexOptions.IgnoreCase);
        value = Regex.Replace(value, @"<(br|hr)\s*/?>", " ", RegexOptions.IgnoreCase);
        value = Regex.Replace(value, @"</(p|div|li|h1|h2|h3|tr|td|th|blockquote)\s*>", " ",
            RegexOptions.IgnoreCase);
        value = Regex.Replace(value, @"<[^>]+>", string.Empty);
        return ForDisplay(value);
    }

    /// <summary>
    /// Drops a leading decorative emoji or symbol left after stripping icon markup.
    /// </summary>
    public static string StripLeadingDecoration(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var trimmed = text.TrimStart();
        var runes = trimmed.EnumerateRunes().ToList();
        var index = 0;
        while (index < runes.Count && IsDecorative(runes[index]))
        {
            index++;
        }

        return index == 0 ? trimmed : string.Concat(runes.Skip(index)).TrimStart();
    }

    private static bool IsDecorative(Rune rune)
    {
        if (Rune.IsLetterOrDigit(rune) || rune.Value is '#' or '"' or '\'')
        {
            return false;
        }

        var code = rune.Value;
        return code is (>= 0x1F300 and <= 0x1FAFF)
            or (>= 0x2600 and <= 0x27BF)
            or (>= 0xFE00 and <= 0xFE0F)
            or (>= 0x1F1E6 and <= 0x1F1FF)
            or 0x200D
            or 0x20E3
            or 0xFE0F;
    }
}
