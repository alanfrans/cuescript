using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CueScript;

/// <summary>One row in a cue list, after sorting.</summary>
public sealed class CueItem
{
    public required string Text { get; init; }

    /// <summary>The order value from the file, or the 1-based file position when order was omitted.</summary>
    public double Order { get; init; }

    /// <summary>Clock time and optional duration, shown on the card. Null when the cue has neither.</summary>
    public string? TimeLabel { get; init; }

    /// <summary>Clock time as displayed, without the duration. Null when the cue has no time.</summary>
    public string? Time { get; init; }

    /// <summary>Duration as displayed. Null when the cue has no duration.</summary>
    public string? Duration { get; init; }

    /// <summary>Instant used by auto-advance. Null when the cue has no clock time.</summary>
    public DateTimeOffset? Scheduled { get; init; }

    /// <summary>Inline steps for this cue. When set, they are used instead of trigger matching.</summary>
    public IReadOnlyList<ActionStep>? Steps { get; init; }

    public IReadOnlyList<ActionStep>? AltSteps { get; init; }
}

/// <summary>A cue list loaded from JSON, plain text, or an optional web-page import.</summary>
public sealed class CueList
{
    public CueList(string title, string source, IReadOnlyList<CueItem> items)
    {
        Title = string.IsNullOrWhiteSpace(title) ? "Cue list" : title;
        Source = source;
        Items = items;
    }

    public string Title { get; }

    public string Source { get; }

    public IReadOnlyList<CueItem> Items { get; }

    public static CueList FromLines(string? title, IReadOnlyList<string> lines, string source)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var items = new List<CueItem>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }

            items.Add(new CueItem { Text = lines[i].Trim(), Order = items.Count + 1 });
        }

        return new CueList(title ?? "Cue list", source, items);
    }
}

/// <summary>
/// Reads a cue list. JSON is the primary format. Plain text (one cue per line) and
/// the optional web-page HTML import are fallbacks.
/// </summary>
public static class CueListParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static CueList Parse(string text, string source, DateTimeOffset? clock = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var reference = clock ?? DateTimeOffset.Now;
        var trimmed = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (trimmed.Length > 0 && trimmed[0] is '{' or '[')
        {
            return ParseJson(text, source, reference);
        }

        if (BulletinParser.LooksLikeHtml(text))
        {
            var document = BulletinParser.ParseHtml(text, source);
            return CueList.FromLines(document.Title, document.Lines, source);
        }

        var plain = BulletinParser.ParsePlainText(text, source);
        return CueList.FromLines(plain.Title, plain.Lines, source);
    }

    public static CueList ParseJson(string json, string source, DateTimeOffset? clock = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        var reference = clock ?? DateTimeOffset.Now;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            string? title = null;
            JsonElement itemsElement;
            if (document.RootElement.ValueKind == JsonValueKind.Array)
            {
                itemsElement = document.RootElement;
            }
            else if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (document.RootElement.TryGetProperty("title", out var titleElement) &&
                    titleElement.ValueKind == JsonValueKind.String)
                {
                    title = titleElement.GetString();
                }
                else if (document.RootElement.TryGetProperty("Title", out titleElement) &&
                         titleElement.ValueKind == JsonValueKind.String)
                {
                    title = titleElement.GetString();
                }

                if (!TryGetProperty(document.RootElement, "items", out itemsElement) ||
                    itemsElement.ValueKind != JsonValueKind.Array)
                {
                    throw new InvalidOperationException(
                        "Cue list JSON needs an \"items\" array, or a top-level array of items.");
                }
            }
            else
            {
                throw new InvalidOperationException(
                    "Cue list JSON must be an object with an items array, or a top-level array of items.");
            }

            var pending = new List<PendingCue>();
            var fileIndex = 0;
            foreach (var element in itemsElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidOperationException($"Cue {fileIndex + 1} must be an object with a text field.");
                }

                var raw = element.Deserialize<CueFileItem>(JsonOptions)
                          ?? throw new InvalidOperationException($"Cue {fileIndex + 1} could not be read.");
                if (string.IsNullOrWhiteSpace(raw.Text))
                {
                    throw new InvalidOperationException($"Cue {fileIndex + 1} is missing text.");
                }

                string? timeLabel = null;
                DateTimeOffset? scheduled = null;
                if (!string.IsNullOrWhiteSpace(raw.Time))
                {
                    if (!CueTime.TryParse(raw.Time, reference, out var instant, out var display))
                    {
                        throw new InvalidOperationException(
                            $"Cue \"{raw.Text.Trim()}\" has a time that is not HH:mm, HH:mm:ss, or an ISO 8601 date-time.");
                    }

                    scheduled = instant;
                    timeLabel = display;
                }

                string? durationLabel = null;
                if (raw.Duration.ValueKind is not JsonValueKind.Undefined and not JsonValueKind.Null)
                {
                    if (!CueTime.TryParseDuration(raw.Duration, out _, out var durationDisplay))
                    {
                        throw new InvalidOperationException(
                            $"Cue \"{raw.Text.Trim()}\" has a duration that is not seconds or mm:ss.");
                    }

                    durationLabel = durationDisplay;
                }

                pending.Add(new PendingCue(
                    fileIndex,
                    raw.Order,
                    raw.Text.Trim(),
                    timeLabel,
                    durationLabel,
                    CombineLabel(timeLabel, durationLabel),
                    scheduled,
                    CloneSteps(raw.Steps),
                    CloneSteps(raw.AltSteps)));
                fileIndex++;
            }

            var sorted = pending
                .OrderBy(item => item.Order.HasValue ? 0 : 1)
                .ThenBy(item => item.Order ?? double.MaxValue)
                .ThenBy(item => item.FileIndex)
                .Select(item => new CueItem
                {
                    Text = item.Text,
                    Order = item.Order ?? item.FileIndex + 1,
                    Time = item.Time,
                    Duration = item.Duration,
                    TimeLabel = item.TimeLabel,
                    Scheduled = item.Scheduled,
                    Steps = item.Steps,
                    AltSteps = item.AltSteps
                })
                .ToList();

            return new CueList(string.IsNullOrWhiteSpace(title) ? "Cue list" : title.Trim(), source, sorted);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("Could not read the cue list JSON. " + ex.Message, ex);
        }
    }

    private static bool TryGetProperty(JsonElement obj, string name, out JsonElement value)
    {
        foreach (var property in obj.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? CombineLabel(string? time, string? duration) =>
        CueTime.CombineLabel(time, duration);

    private static List<ActionStep>? CloneSteps(List<ActionStep>? steps)
    {
        if (steps is not { Count: > 0 })
        {
            return null;
        }

        return steps.Select(step => step.Clone()).ToList();
    }

    private sealed record PendingCue(
        int FileIndex,
        double? Order,
        string Text,
        string? Time,
        string? Duration,
        string? TimeLabel,
        DateTimeOffset? Scheduled,
        List<ActionStep>? Steps,
        List<ActionStep>? AltSteps);

    private sealed class CueFileItem
    {
        [JsonPropertyName("order")]
        public double? Order { get; set; }

        [JsonPropertyName("text")]
        public string? Text { get; set; }

        [JsonPropertyName("time")]
        public string? Time { get; set; }

        [JsonPropertyName("duration")]
        public JsonElement Duration { get; set; }

        [JsonPropertyName("steps")]
        public List<ActionStep>? Steps { get; set; }

        [JsonPropertyName("altSteps")]
        public List<ActionStep>? AltSteps { get; set; }
    }
}

/// <summary>Parses cue times and picks which timed cue is current.</summary>
public static class CueTime
{
    public static bool TryParse(string raw, DateTimeOffset reference, out DateTimeOffset instant, out string display)
    {
        var text = raw.Trim();
        if (TimeOnly.TryParseExact(text, ["HH:mm:ss", "H:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var withSeconds))
        {
            instant = OnReferenceDay(reference, withSeconds);
            display = text;
            return true;
        }

        if (TimeOnly.TryParseExact(text, ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
        {
            instant = OnReferenceDay(reference, clock);
            display = text;
            return true;
        }

        if ((text.Contains('-') || text.Contains('T') || text.Contains('t')) &&
            DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            instant = parsed;
            var sameDay = parsed.Date == reference.ToOffset(parsed.Offset).Date;
            var pattern = parsed.Second == 0 && parsed.Millisecond == 0 ? "HH:mm" : "HH:mm:ss";
            display = sameDay
                ? parsed.ToString(pattern, CultureInfo.InvariantCulture)
                : parsed.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            return true;
        }

        instant = default;
        display = string.Empty;
        return false;
    }

    public static string? CombineLabel(string? time, string? duration)
    {
        if (time is not null && duration is not null)
        {
            return time + " · " + duration;
        }

        return time ?? duration;
    }

    public static bool TryParseDurationText(string? text, out double seconds, out string display)
    {
        seconds = 0;
        display = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(text.Trim()));
        return TryParseDuration(document.RootElement, out seconds, out display);
    }

    public static bool TryParseDuration(JsonElement element, out double seconds, out string display)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out seconds))
        {
            if (seconds < 0)
            {
                display = string.Empty;
                return false;
            }

            display = FormatDuration(seconds);
            return true;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            var text = (element.GetString() ?? string.Empty).Trim();
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) && seconds >= 0)
            {
                display = FormatDuration(seconds);
                return true;
            }

            var parts = text.Split(':');
            if (parts.Length is 2 or 3 &&
                parts.All(part => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                var numbers = parts.Select(part => int.Parse(part, CultureInfo.InvariantCulture)).ToArray();
                if (numbers[^1] is >= 0 and < 60 && (numbers.Length == 2 || numbers[1] is >= 0 and < 60))
                {
                    seconds = numbers.Length == 2
                        ? numbers[0] * 60 + numbers[1]
                        : numbers[0] * 3600 + numbers[1] * 60 + numbers[2];
                    display = text;
                    return seconds >= 0;
                }
            }
        }

        seconds = 0;
        display = string.Empty;
        return false;
    }

    private static DateTimeOffset OnReferenceDay(DateTimeOffset reference, TimeOnly time)
    {
        var day = reference.Date.Add(time.ToTimeSpan());
        return new DateTimeOffset(DateTime.SpecifyKind(day, DateTimeKind.Unspecified), reference.Offset);
    }

    private static string FormatDuration(double seconds)
    {
        var whole = TimeSpan.FromSeconds(seconds);
        if (whole.TotalHours >= 1 && Math.Abs(seconds - Math.Truncate(seconds)) < 0.001)
        {
            return $"{(int)whole.TotalHours}:{whole.Minutes:00}:{whole.Seconds:00}";
        }

        if (seconds >= 60 && Math.Abs(seconds - Math.Truncate(seconds)) < 0.001)
        {
            return $"{(int)whole.TotalMinutes}:{whole.Seconds:00}";
        }

        return Math.Abs(seconds - Math.Truncate(seconds)) < 0.001
            ? $"{(int)seconds}s"
            : seconds.ToString("0.###", CultureInfo.InvariantCulture) + "s";
    }
}

/// <summary>
/// Picks the cue to highlight when auto-advance is on: the latest scheduled time that is
/// already due. Equal times keep the earlier cue.
/// </summary>
public static class CueAutoAdvance
{
    public static int? IndexAt(IReadOnlyList<ServiceLine> lines, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(lines);
        int? best = null;
        var bestTime = DateTimeOffset.MinValue;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Scheduled is not DateTimeOffset when || when > now)
            {
                continue;
            }

            if (best is null || when > bestTime)
            {
                best = i;
                bestTime = when;
            }
        }

        return best;
    }
}
