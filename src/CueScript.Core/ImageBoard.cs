using System.Text.Json.Serialization;

namespace CueScript;

/// <summary>
/// An image with clickable zones. Zones point at cue scripts by trigger word, so they run through
/// the same step lists as triggers, Begin, and End.
/// </summary>
public sealed class ImageBoard
{
    public const int CurrentVersion = 1;

    [JsonPropertyName("version")]
    public int Version { get; set; } = CurrentVersion;

    /// <summary>Image file. Relative paths resolve against the board file's folder.</summary>
    [JsonPropertyName("imagePath")]
    public string? ImagePath { get; set; }

    [JsonPropertyName("sketch")]
    public BoardSketchSettings Sketch { get; set; } = new();

    [JsonPropertyName("zones")]
    public List<BoardZone> Zones { get; set; } = new();

    /// <summary>Makes a loaded or edited board safe to use: valid rectangles, unique names, no blank script references.</summary>
    public void Normalize(double minZoneSize)
    {
        Sketch ??= new BoardSketchSettings();
        Sketch.Normalize();
        Zones ??= new List<BoardZone>();
        Zones.RemoveAll(zone => zone is null);
        ImagePath = string.IsNullOrWhiteSpace(ImagePath) ? null : ImagePath.Trim();

        var taken = new List<string>(Zones.Count);
        for (var i = 0; i < Zones.Count; i++)
        {
            var zone = Zones[i];
            zone.Name = BoardZones.UniqueName(taken, zone.Name, "Zone " + (i + 1));
            taken.Add(zone.Name);
            zone.ScriptWord = string.IsNullOrWhiteSpace(zone.ScriptWord) ? null : zone.ScriptWord.Trim();
            zone.Rect = zone.Rect.ClampToUnit(minZoneSize);
        }
    }
}

public sealed class BoardSketchSettings
{
    public const int MaxDarkness = 100;
    public const int FallbackDarkness = 50;

    [JsonPropertyName("darkness")]
    public int Darkness { get; set; } = FallbackDarkness;

    /// <summary>Show the original photo instead of the sketch.</summary>
    [JsonPropertyName("showOriginal")]
    public bool ShowOriginal { get; set; }

    /// <summary>Draw outlines and labels for every zone, so the clickable areas are visible in run mode.</summary>
    [JsonPropertyName("showWireframe")]
    public bool ShowWireframe { get; set; }

    public void Normalize() => Darkness = Math.Clamp(Darkness, 0, MaxDarkness);
}

public sealed class BoardZone
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Trigger word, or Begin or End. Null means the zone does nothing when pressed.</summary>
    [JsonPropertyName("scriptWord")]
    public string? ScriptWord { get; set; }

    /// <summary>Position and size in 0..1, relative to the image.</summary>
    [JsonPropertyName("rect")]
    public BoardRect Rect { get; set; } = new(0.1, 0.1, 0.2, 0.1);
}

/// <summary>Zone names and hit-testing. Names are unique without regard to case.</summary>
public static class BoardZones
{
    public static string UniqueName(IEnumerable<string> taken, string? desired, string fallback)
    {
        var takenSet = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        var baseName = string.IsNullOrWhiteSpace(desired) ? fallback : desired.Trim();
        if (!takenSet.Contains(baseName))
        {
            return baseName;
        }

        for (var n = 2; ; n++)
        {
            var candidate = $"{baseName} ({n})";
            if (!takenSet.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>Name for a new zone, such as "Zone 3", that does not clash with existing zones.</summary>
    public static string NextName(IReadOnlyList<BoardZone> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        return UniqueName(zones.Select(zone => zone.Name), "Zone " + (zones.Count + 1), "Zone");
    }

    /// <summary>Name for <paramref name="desired"/> among the other zones, with a suffix if it is taken.</summary>
    public static string UniqueName(IReadOnlyList<BoardZone> zones, string? desired, int exceptIndex)
    {
        ArgumentNullException.ThrowIfNull(zones);
        var others = zones.Where((_, index) => index != exceptIndex).Select(zone => zone.Name);
        return UniqueName(others, desired, "Zone");
    }

    public static int? FindByName(IReadOnlyList<BoardZone> zones, string? name)
    {
        ArgumentNullException.ThrowIfNull(zones);
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var wanted = name.Trim();
        for (var i = 0; i < zones.Count; i++)
        {
            if (string.Equals(zones[i].Name, wanted, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>Index of the topmost zone under an image-relative point. Later zones are drawn on top.</summary>
    public static int? HitTest(IReadOnlyList<BoardZone> zones, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(zones);
        for (var i = zones.Count - 1; i >= 0; i--)
        {
            if (zones[i].Rect.Contains(x, y))
            {
                return i;
            }
        }

        return null;
    }
}

/// <summary>Resolves zone script references against the same trigger, Begin, and End lists the Settings screen edits.</summary>
public static class BoardScripts
{
    /// <summary>Begin, End, then triggers, in the same order as Settings. Blank words are left out.</summary>
    public static IReadOnlyList<string> Names(IEnumerable<TriggerMapping> triggers, TriggerMapping? begin, TriggerMapping? end)
    {
        ArgumentNullException.ThrowIfNull(triggers);
        var names = new List<string>();
        foreach (var mapping in new[] { begin, end }.Concat(triggers))
        {
            if (mapping is not null && !string.IsNullOrWhiteSpace(mapping.Word))
            {
                names.Add(mapping.Word.Trim());
            }
        }

        return names;
    }

    /// <summary>Finds the mapping for a script word, or null when no such script exists.</summary>
    public static TriggerMatch? Find(IEnumerable<TriggerMapping> triggers, TriggerMapping? begin, TriggerMapping? end, string? word)
    {
        ArgumentNullException.ThrowIfNull(triggers);
        if (string.IsNullOrWhiteSpace(word))
        {
            return null;
        }

        var wanted = word.Trim();
        if (begin is not null && string.Equals(begin.Word.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
        {
            return new TriggerMatch(begin, -1);
        }

        if (end is not null && string.Equals(end.Word.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
        {
            return new TriggerMatch(end, -1);
        }

        var index = 0;
        foreach (var mapping in triggers)
        {
            if (string.Equals(mapping.Word?.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
            {
                return new TriggerMatch(mapping, index);
            }

            index++;
        }

        return null;
    }
}
