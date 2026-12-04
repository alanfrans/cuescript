using System.Text.RegularExpressions;

namespace ObsScript;

/// <summary>
/// Extracts the order of service from bulletin.lpcc.us HTML, or from a plain-text fallback.
/// </summary>
public static class BulletinParser
{
    private static readonly Regex TitleRegex = new(@"<title[^>]*>(.*?)</title>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex MastheadSubRegex = new(@"class\s*=\s*[""']masthead-sub[""'][^>]*>(.*?)</p>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex OrderListRegex = new(
        @"<ul[^>]*class\s*=\s*[""'][^""']*order-list[^""']*[""'][^>]*>(.*?)</ul>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ListItemRegex = new(@"<li\b[^>]*>(.*?)</li>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex WorshipHeaderRegex = new(
        @"<div[^>]*class\s*=\s*[""'][^""']*worship-header[^""']*[""'][^>]*>(.*?)</div>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex WorshipFooterRegex = new(
        @"<div[^>]*class\s*=\s*[""'][^""']*worship-footer[^""']*[""'][^>]*>(.*?)</div>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AnchorRegex = new(@"<a\b[^>]*>.*?</a>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool LooksLikeHtml(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.TrimStart();
        return trimmed.StartsWith("<", StringComparison.Ordinal)
               && (trimmed.Contains("<html", StringComparison.OrdinalIgnoreCase)
                   || trimmed.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase)
                   || trimmed.Contains("order-list", StringComparison.OrdinalIgnoreCase)
                   || trimmed.Contains("Order of Worship", StringComparison.OrdinalIgnoreCase));
    }

    public static BulletinDocument Parse(string text, string source)
    {
        ArgumentNullException.ThrowIfNull(text);
        return LooksLikeHtml(text) ? ParseHtml(text, source) : ParsePlainText(text, source);
    }

    public static BulletinDocument ParseHtml(string html, string source)
    {
        ArgumentNullException.ThrowIfNull(html);

        var title = ReadTitle(html) ?? "Order of Service";
        var dateLabel = ReadDateLabel(html, title);
        var slice = SliceOrderOfWorship(html) ?? html;

        var lines = new List<string>();

        var headerMatch = WorshipHeaderRegex.Match(slice);
        if (headerMatch.Success)
        {
            var headerHtml = AnchorRegex.Replace(headerMatch.Groups[1].Value, " ");
            AddLine(lines, TextNormalize.StripTags(headerHtml));
        }

        var listHtml = FindOrderListInner(slice) ?? FindFirstListAfterHeading(slice);
        if (listHtml is not null)
        {
            foreach (Match item in ListItemRegex.Matches(listHtml))
            {
                var line = TextNormalize.StripLeadingDecoration(TextNormalize.StripTags(item.Groups[1].Value));
                AddLine(lines, line);
            }
        }

        var footerMatch = WorshipFooterRegex.Match(slice);
        if (footerMatch.Success)
        {
            AddLine(lines, TextNormalize.StripTags(footerMatch.Groups[1].Value));
        }

        if (lines.Count == 0)
        {
            throw new InvalidOperationException(
                "Could not find an order of service in the bulletin HTML. Expected an 'Order of Worship' section or a ul.order-list.");
        }

        return new BulletinDocument(title, lines, source, dateLabel);
    }

    public static BulletinDocument ParsePlainText(string text, string source)
    {
        ArgumentNullException.ThrowIfNull(text);

        var lines = new List<string>();
        using var reader = new StringReader(text);
        string? raw;
        string? title = null;
        while ((raw = reader.ReadLine()) is not null)
        {
            var line = TextNormalize.ForDisplay(raw);
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith("TITLE:", StringComparison.OrdinalIgnoreCase))
            {
                title = TextNormalize.ForDisplay(line["TITLE:".Length..]);
                continue;
            }

            lines.Add(line);
        }

        if (lines.Count == 0)
        {
            throw new InvalidOperationException("No order-of-service lines were found in the text.");
        }

        title ??= "Order of Service";
        return new BulletinDocument(title, lines, source, dateLabel: null);
    }

    private static void AddLine(List<string> lines, string line)
    {
        if (!string.IsNullOrWhiteSpace(line))
        {
            lines.Add(line);
        }
    }

    private static string? ReadTitle(string html)
    {
        var match = TitleRegex.Match(html);
        return match.Success ? TextNormalize.StripTags(match.Groups[1].Value) : null;
    }

    private static string? ReadDateLabel(string html, string title)
    {
        var match = MastheadSubRegex.Match(html);
        if (match.Success)
        {
            var label = TextNormalize.StripTags(match.Groups[1].Value);
            if (!string.IsNullOrWhiteSpace(label))
            {
                return label;
            }
        }

        const string prefix = "Church Bulletin - ";
        if (title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return title[prefix.Length..].Trim();
        }

        return null;
    }

    private static readonly Regex OrderHeadingRegex = new(
        @"<h[12]\b[^>]*>.*?Order of Worship\s*</h[12]>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex NextSectionHeaderRegex = new(
        @"<h2\b[^>]*class\s*=\s*[""'][^""']*header",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static string? SliceOrderOfWorship(string html)
    {
        // Prefer the visible heading, not an HTML comment such as "Section 3: Order of Worship".
        var heading = OrderHeadingRegex.Match(html);
        if (!heading.Success)
        {
            return null;
        }

        var start = html.LastIndexOf("<div", heading.Index, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            start = heading.Index;
        }

        var afterHeading = heading.Index + heading.Length;
        var next = NextSectionHeaderRegex.Match(html, afterHeading);
        var end = next.Success ? next.Index : html.Length;
        return html[start..end];
    }

    private static string? FindOrderListInner(string html)
    {
        var match = OrderListRegex.Match(html);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string? FindFirstListAfterHeading(string html)
    {
        var heading = html.IndexOf("Order of Worship", StringComparison.OrdinalIgnoreCase);
        var searchFrom = heading < 0 ? 0 : heading;
        var ul = html.IndexOf("<ul", searchFrom, StringComparison.OrdinalIgnoreCase);
        if (ul < 0)
        {
            return null;
        }

        var close = html.IndexOf("</ul>", ul, StringComparison.OrdinalIgnoreCase);
        if (close < 0)
        {
            return null;
        }

        var innerStart = html.IndexOf('>', ul);
        if (innerStart < 0 || innerStart > close)
        {
            return null;
        }

        return html[(innerStart + 1)..close];
    }
}
