using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ObsScript;

public sealed record RecordStateEvent(string OutputState, string? OutputPath);

public sealed record RecordingItem(string Item, string Option, string Trigger, int Index);

/// <summary>Names OBS recordings after the service item. Pure helpers, unit tested.</summary>
public static class RecordingNaming
{
    public const string DefaultFormat = "{date} {item}";

    /// <summary>Parses an obs-websocket v5 RecordStateChanged event. Returns null for other messages.</summary>
    public static RecordStateEvent? ParseRecordStateChanged(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("op", out var op) || op.GetInt32() != 5)
            {
                return null;
            }

            var d = root.GetProperty("d");
            if (!d.TryGetProperty("eventType", out var type) ||
                !string.Equals(type.GetString(), "RecordStateChanged", StringComparison.Ordinal))
            {
                return null;
            }

            var data = d.GetProperty("eventData");
            var state = data.TryGetProperty("outputState", out var st) ? st.GetString() ?? "" : "";
            var path = data.TryGetProperty("outputPath", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            return new RecordStateEvent(state, path);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool IsStarted(string state) => state == "OBS_WEBSOCKET_OUTPUT_STARTED";

    public static bool IsStopped(string state) => state == "OBS_WEBSOCKET_OUTPUT_STOPPED";

    public static string Sanitize(string text, int maxLength = 80)
    {
        var invalid = new HashSet<char>(['<', '>', ':', '"', '/', '\\', '|', '?', '*']);
        var sb = new StringBuilder();
        var lastSpace = false;
        foreach (var ch in text ?? string.Empty)
        {
            var c = ch;
            if (invalid.Contains(c) || char.IsControl(c))
            {
                c = ' ';
            }

            if (char.IsWhiteSpace(c))
            {
                if (!lastSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                }

                lastSpace = true;
                continue;
            }

            lastSpace = false;
            sb.Append(c);
        }

        var result = sb.ToString().Trim().TrimEnd('.', ' ');
        if (result.Length > maxLength)
        {
            result = result[..maxLength].TrimEnd('.', ' ');
        }

        return result.Length == 0 ? "Recording" : result;
    }

    /// <summary>Builds the new file name (without extension) from the format and the item.</summary>
    public static string FormatName(string? format, RecordingItem item, DateTime when)
    {
        var template = string.IsNullOrWhiteSpace(format) ? DefaultFormat : format;
        var name = template
            .Replace("{date}", when.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{time}", when.ToString("HHmm", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{item}", item.Item ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{option}", item.Option ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{trigger}", item.Trigger ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        return Sanitize(name, 120);
    }

    /// <summary>Picks "name.ext", or "name (2).ext", "name (3).ext"… so an existing file is not overwritten.</summary>
    public static string UniquePath(string directory, string baseName, string extension, Func<string, bool> exists)
    {
        var ext = string.IsNullOrEmpty(extension) ? string.Empty : (extension.StartsWith('.') ? extension : "." + extension);
        var candidate = Path.Combine(directory, baseName + ext);
        var n = 2;
        while (exists(candidate))
        {
            candidate = Path.Combine(directory, $"{baseName} ({n}){ext}");
            n++;
        }

        return candidate;
    }
}
