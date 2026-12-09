using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CueScript;

public sealed class StreamDeckImportResult
{
    public List<StreamDeckMultiAction> MultiActions { get; } = new();

    public List<string> ManifestsRead { get; } = new();

    public List<string> Warnings { get; } = new();

    public List<string> RootsSearched { get; } = new();

    public string FormatDiagnosticDump()
    {
        var sb = new StringBuilder();
        sb.AppendLine("CueScript Stream Deck import diagnostic");
        sb.AppendLine("Built from the published ProfilesV2/V3 manifest shape (best-effort; field names vary by Stream Deck version).");
        sb.AppendLine("Please send this dump back if a multi-action is missing or mapped wrong.");
        sb.AppendLine("Generated (UTC): " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        sb.AppendLine();
        sb.AppendLine("Roots searched:");
        if (RootsSearched.Count == 0)
        {
            sb.AppendLine("  (none)");
        }
        else
        {
            foreach (var root in RootsSearched)
            {
                sb.AppendLine("  " + root + (Directory.Exists(root) ? "" : "  [not found]"));
            }
        }

        sb.AppendLine();
        sb.AppendLine("Manifests read: " + ManifestsRead.Count);
        foreach (var path in ManifestsRead)
        {
            sb.AppendLine("  " + path);
        }

        sb.AppendLine();
        sb.AppendLine("Multi-actions found: " + MultiActions.Count);
        foreach (var action in MultiActions)
        {
            sb.AppendLine();
            sb.AppendLine("  " + action.Title);
            if (!string.IsNullOrWhiteSpace(action.ProfileName))
            {
                sb.AppendLine("    Profile: " + action.ProfileName);
            }

            sb.AppendLine("    Source: " + action.SourcePath);
            if (!string.IsNullOrWhiteSpace(action.ActionType))
            {
                sb.AppendLine("    Type: " + action.ActionType);
            }

            AppendSteps(sb, "Main", action.Steps);
            if (action.AltSteps.Count > 0)
            {
                AppendSteps(sb, "Alt (RoutineAlt / Multi Switch)", action.AltSteps);
            }

            foreach (var note in action.Notes)
            {
                sb.AppendLine("    Note: " + note);
            }
        }

        if (Warnings.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Warnings:");
            foreach (var warning in Warnings)
            {
                sb.AppendLine("  " + warning);
            }
        }

        if (MultiActions.Count == 0)
        {
            sb.AppendLine();
            sb.AppendLine("No multi-actions were found. Try Settings > Import from Stream Deck > Choose folder,");
            sb.AppendLine("and pick the profile folder (a .sdProfile directory, or Elgato\\StreamDeck\\ProfilesV2).");
        }

        return sb.ToString();
    }

    private static void AppendSteps(StringBuilder sb, string label, IReadOnlyList<StreamDeckImportedStep> steps)
    {
        sb.AppendLine("    " + label + " (" + steps.Count + "):");
        if (steps.Count == 0)
        {
            sb.AppendLine("      (none)");
            return;
        }

        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            sb.Append("      ").Append(i + 1).Append(". ").Append(step.Step.Describe());
            if (!string.IsNullOrWhiteSpace(step.SourceType))
            {
                sb.Append("  [").Append(step.SourceType).Append(']');
            }

            sb.AppendLine();
            if (!string.IsNullOrWhiteSpace(step.RawSettings))
            {
                sb.AppendLine("         Settings: " + step.RawSettings);
            }
        }
    }
}

public sealed class StreamDeckMultiAction
{
    public string Title { get; set; } = "Untitled";

    public string ProfileName { get; set; } = string.Empty;

    public string SourcePath { get; set; } = string.Empty;

    public string ActionType { get; set; } = string.Empty;

    public List<StreamDeckImportedStep> Steps { get; } = new();

    public List<StreamDeckImportedStep> AltSteps { get; } = new();

    public List<string> Notes { get; } = new();

    public List<ActionStep> ToActionSteps() => Steps.Select(item => item.Step.Clone()).ToList();

    public List<ActionStep> ToAltActionSteps() => AltSteps.Select(item => item.Step.Clone()).ToList();
}

public sealed class StreamDeckImportedStep
{
    public ActionStep Step { get; set; } = new();

    public string SourceType { get; set; } = string.Empty;

    public string RawSettings { get; set; } = string.Empty;
}

/// <summary>
/// Best-effort reader for Elgato Stream Deck profile manifests.
/// Field names and UUIDs vary by Stream Deck version; this is tolerant, not a formal schema.
/// </summary>
public static class StreamDeckProfileImporter
{
    private static readonly string[] ManifestNames = ["manifest.json", "Manifest.json"];

    public static IReadOnlyList<string> DefaultSearchRoots()
    {
        var roots = new List<string>();
        foreach (var baseDir in PossibleAppDataBases())
        {
            var deck = Path.Combine(baseDir, "Elgato", "StreamDeck");
            roots.Add(Path.Combine(deck, "ProfilesV3"));
            roots.Add(Path.Combine(deck, "ProfilesV2"));
            roots.Add(Path.Combine(deck, "Profiles"));
        }

        return roots;
    }

    public static StreamDeckImportResult ImportFromDefaultLocations() =>
        ImportFromRoots(DefaultSearchRoots());

    public static StreamDeckImportResult ImportFromRoots(IEnumerable<string> roots)
    {
        var result = new StreamDeckImportResult();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                continue;
            }

            result.RootsSearched.Add(root);
            if (!Directory.Exists(root))
            {
                continue;
            }

            ImportFolder(root, result, seen);
        }

        return result;
    }

    public static StreamDeckImportResult ImportFromFolder(string folder)
    {
        var result = new StreamDeckImportResult();
        result.RootsSearched.Add(folder);
        if (!Directory.Exists(folder))
        {
            result.Warnings.Add("Folder not found: " + folder);
            return result;
        }

        ImportFolder(folder, result, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        return result;
    }

    public static StreamDeckImportResult ImportFromPath(string path)
    {
        if (Directory.Exists(path))
        {
            return ImportFromFolder(path);
        }

        var result = new StreamDeckImportResult();
        result.RootsSearched.Add(path);
        if (!File.Exists(path))
        {
            result.Warnings.Add("File not found: " + path);
            return result;
        }

        if (LooksLikeProfileArchive(path))
        {
            return ImportFromProfileArchive(path);
        }

        try
        {
            result.ManifestsRead.Add(path);
            ParseManifest(File.ReadAllText(path), path, GuessProfileName(path), result);
        }
        catch (Exception ex)
        {
            result.Warnings.Add("Failed to parse " + path + ": " + ex.Message);
        }

        return result;
    }

    public static StreamDeckImportResult ImportFromProfileArchive(string path)
    {
        var result = new StreamDeckImportResult();
        result.RootsSearched.Add(path);
        try
        {
            using var zip = ZipFile.OpenRead(path);
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName.EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase) is false)
                {
                    continue;
                }

                using var reader = new StreamReader(entry.Open());
                var json = reader.ReadToEnd();
                var label = path + " / " + entry.FullName.Replace('\\', '/');
                result.ManifestsRead.Add(label);
                ParseManifest(json, label, GuessProfileName(entry.FullName), result);
            }
        }
        catch (Exception ex)
        {
            result.Warnings.Add("Could not read " + path + ": " + ex.Message);
        }

        return result;
    }

    public static bool LooksLikeProfileArchive(string path)
    {
        return path.EndsWith(".streamDeckProfile", StringComparison.OrdinalIgnoreCase)
               || path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    }

    public static StreamDeckImportResult ImportManifestJson(string json, string? path = null, string? profileName = null)
    {
        var result = new StreamDeckImportResult();
        if (!string.IsNullOrWhiteSpace(path))
        {
            result.ManifestsRead.Add(path);
        }

        ParseManifest(json, path ?? "(memory)", profileName ?? GuessProfileName(path), result);
        return result;
    }

    private static void ImportFolder(string folder, StreamDeckImportResult result, HashSet<string> seen)
    {
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(folder, "manifest.json", SearchOption.AllDirectories);
        }
        catch (Exception ex)
        {
            result.Warnings.Add("Could not read " + folder + ": " + ex.Message);
            return;
        }

        foreach (var file in files)
        {
            string full;
            try
            {
                full = Path.GetFullPath(file);
            }
            catch
            {
                full = file;
            }

            if (!seen.Add(full))
            {
                continue;
            }

            result.ManifestsRead.Add(full);
            try
            {
                var json = File.ReadAllText(full);
                ParseManifest(json, full, GuessProfileName(full), result);
            }
            catch (Exception ex)
            {
                result.Warnings.Add("Failed to parse " + full + ": " + ex.Message);
            }
        }
    }

    private static void ParseManifest(string json, string path, string profileName, StreamDeckImportResult result)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            result.Warnings.Add("Not a JSON object: " + path);
            return;
        }

        if (string.IsNullOrWhiteSpace(profileName))
        {
            profileName = ReadString(root, "Name", "name", "ProfileName", "profileName") ?? GuessProfileName(path);
        }

        foreach (var action in EnumerateKeyActions(root))
        {
            var typeId = GetTypeId(action) ?? string.Empty;
            if (IsIgnoredKey(typeId))
            {
                var title = ReadTitle(action);
                result.Warnings.Add(
                    "Skipped " + (string.IsNullOrWhiteSpace(title) ? typeId : title) +
                    " (" + typeId + ") in " + path + ".");
                continue;
            }

            if (IsMultiActionType(typeId))
            {
                var imported = ReadMultiAction(action, path, profileName);
                if (imported.Steps.Count == 0 && imported.AltSteps.Count == 0)
                {
                    imported.Notes.Add("Multi-action had no child Actions/Routine list.");
                }

                result.MultiActions.Add(imported);
                continue;
            }

            if (IsImportableSingleKey(typeId))
            {
                result.MultiActions.Add(ReadSingleKey(action, path, profileName));
            }
        }
    }

    private static IEnumerable<JsonElement> EnumerateKeyActions(JsonElement root)
    {
        foreach (var map in FindActionMaps(root))
        {
            if (map.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in map.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.Object)
                    {
                        yield return property.Value;
                    }
                }
            }
            else if (map.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in map.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object)
                    {
                        yield return item;
                    }
                }
            }
        }
    }

    private static IEnumerable<JsonElement> FindActionMaps(JsonElement root)
    {
        if (TryGetPropertyIgnoreCase(root, out var actions, "Actions", "actions"))
        {
            yield return actions;
        }

        if (TryGetPropertyIgnoreCase(root, out var controllers, "Controllers", "controllers")
            && controllers.ValueKind == JsonValueKind.Array)
        {
            foreach (var controller in controllers.EnumerateArray())
            {
                if (controller.ValueKind == JsonValueKind.Object
                    && TryGetPropertyIgnoreCase(controller, out var nested, "Actions", "actions"))
                {
                    yield return nested;
                }
            }
        }
    }

    private static StreamDeckMultiAction ReadMultiAction(JsonElement action, string path, string profileName)
    {
        var imported = new StreamDeckMultiAction
        {
            Title = ReadTitle(action) ?? "Untitled",
            ProfileName = profileName,
            SourcePath = path,
            ActionType = GetTypeId(action) ?? string.Empty
        };

        var settings = TryGetPropertyIgnoreCase(action, out var settingsElement, "Settings", "settings")
            ? settingsElement
            : default;

        ReadChildLists(action, settings, out var mainChildren, out var altChildren);
        imported.Steps.AddRange(mainChildren.Select(MapChild));
        imported.AltSteps.AddRange(altChildren.Select(MapChild));
        if (altChildren.Count > 0)
        {
            imported.Notes.Add("This key also had a second sequence; it is imported as Alt.");
        }

        return imported;
    }

    private static void ReadChildLists(
        JsonElement action,
        JsonElement settings,
        out List<JsonElement> main,
        out List<JsonElement> alt)
    {
        // Stream Deck 7.6.1: action.Actions = [ { Actions: [steps] }, { Actions: [alt or empty] } ]
        if (TryGetPropertyIgnoreCase(action, out var slotsElement, "Actions", "actions")
            && slotsElement.ValueKind == JsonValueKind.Array)
        {
            var slots = slotsElement.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object).ToList();
            if (slots.Exists(slot => TryGetNestedActionList(slot, out _)))
            {
                main = TryGetNestedActionList(slots[0], out var first) ? first : new List<JsonElement>();
                alt = slots.Count > 1 && TryGetNestedActionList(slots[1], out var second) && second.Count > 0
                    ? second
                    : new List<JsonElement>();
                return;
            }

            if (slots.Exists(slot => !string.IsNullOrWhiteSpace(GetTypeId(slot))))
            {
                main = slots;
                alt = FindChildActions(action, settings, alt: true);
                return;
            }
        }

        main = FindChildActions(action, settings, alt: false);
        alt = FindChildActions(action, settings, alt: true);
    }

    private static bool TryGetNestedActionList(JsonElement slot, out List<JsonElement> list)
    {
        list = new List<JsonElement>();
        if (TryGetPropertyIgnoreCase(slot, out var nested, "Actions", "actions")
            && IsElementList(nested, out list))
        {
            return true;
        }

        return false;
    }

    private static StreamDeckMultiAction ReadSingleKey(JsonElement action, string path, string profileName)
    {
        var title = ReadTitle(action) ?? ReadString(action, "Name", "name") ?? "Untitled";
        var imported = new StreamDeckMultiAction
        {
            Title = title,
            ProfileName = profileName,
            SourcePath = path,
            ActionType = GetTypeId(action) ?? string.Empty
        };
        imported.Steps.Add(MapChild(action));
        imported.Notes.Add("Single key imported as a one-step action.");
        return imported;
    }

    private static bool IsIgnoredKey(string typeId)
    {
        var id = typeId.Trim().ToLowerInvariant();
        return id.Contains("com.elgato.streamdeck.page.", StringComparison.Ordinal)
               || id.Contains("com.elgato.powerpoint.", StringComparison.Ordinal);
    }

    private static bool IsImportableSingleKey(string typeId)
    {
        var id = typeId.Trim().ToLowerInvariant();
        return IsOpenType(id) || IsObsSceneType(id) || IsStudioTransitionType(id);
    }

    private static List<JsonElement> FindChildActions(JsonElement action, JsonElement settings, bool alt)
    {
        var keys = alt
            ? new[] { "RoutineAlt", "routineAlt", "AltRoutine", "altRoutine", "AltActions", "altActions" }
            : new[] { "Routine", "routine", "Actions", "actions", "MultiActions", "multiActions", "Steps", "steps", "Items", "items" };

        foreach (var key in keys)
        {
            if (settings.ValueKind == JsonValueKind.Object
                && TryGetPropertyIgnoreCase(settings, out var fromSettings, key)
                && IsElementList(fromSettings, out var list))
            {
                return list;
            }

            if (TryGetPropertyIgnoreCase(action, out var fromAction, key)
                && IsElementList(fromAction, out var list2)
                && !string.Equals(key, "Actions", StringComparison.OrdinalIgnoreCase))
            {
                // Avoid treating the page-level Actions map as children; only accept arrays here.
                return list2;
            }
        }

        return new List<JsonElement>();
    }

    private static bool IsElementList(JsonElement element, out List<JsonElement> list)
    {
        list = new List<JsonElement>();
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object)
                {
                    list.Add(item);
                }
            }

            return list.Count > 0 || element.GetArrayLength() == 0;
        }

        if (element.ValueKind == JsonValueKind.Object)
        {
            // Some versions store children as "0": {...}, "1": {...}
            var numeric = true;
            foreach (var property in element.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.Object)
                {
                    numeric = false;
                    break;
                }

                list.Add(property.Value);
            }

            return numeric && list.Count > 0;
        }

        return false;
    }

    private static StreamDeckImportedStep MapChild(JsonElement action)
    {
        var typeId = GetTypeId(action) ?? string.Empty;
        TryGetPropertyIgnoreCase(action, out var settings, "Settings", "settings");
        var rawSettings = settings.ValueKind is JsonValueKind.Object or JsonValueKind.Array
            ? settings.GetRawText()
            : string.Empty;
        var name = ReadTitle(action);
        var step = MapKnownAction(typeId, settings, name);
        if (step is null)
        {
            var label = string.IsNullOrWhiteSpace(name) ? typeId : name;
            var note = string.IsNullOrWhiteSpace(typeId)
                ? "Unknown Stream Deck action" + (name is null ? "" : " (“" + name + "”)")
                : "Unknown Stream Deck action: " + typeId + (name is null ? "" : " (“" + name + "”)");
            step = new ActionStep
            {
                Type = ActionStepType.Skipped,
                Note = note
            };
        }

        return new StreamDeckImportedStep
        {
            Step = step,
            SourceType = typeId,
            RawSettings = rawSettings
        };
    }

    private static ActionStep? MapKnownAction(string typeId, JsonElement settings, string? title)
    {
        var id = typeId.Trim().ToLowerInvariant();
        if (id.Length == 0)
        {
            return null;
        }

        if (IsDelayType(id))
        {
            if (TryReadDelaySeconds(settings, out var seconds))
            {
                return new ActionStep { Type = ActionStepType.Delay, Seconds = seconds };
            }

            return new ActionStep
            {
                Type = ActionStepType.Skipped,
                Note = "Delay action had no usable delay value (" + typeId + ")"
            };
        }

        if (IsOpenType(id))
        {
            var path = ReadOpenPath(settings);
            var arguments = ReadString(settings, "arguments", "Arguments", "args", "Args", "arg", "Arg");
            if (string.IsNullOrWhiteSpace(path))
            {
                return new ActionStep
                {
                    Type = ActionStepType.Skipped,
                    Note = "Open action had no path (" + typeId + ")"
                };
            }

            return new ActionStep
            {
                Type = ActionStepType.Open,
                Path = path,
                Arguments = arguments
            };
        }

        if (IsStudioTransitionType(id))
        {
            return new ActionStep
            {
                Type = ActionStepType.Obs,
                ObsAction = ObsActionType.TriggerStudioModeTransition
            };
        }

        if (IsObsSceneType(id))
        {
            var scene = ReadSceneName(settings);
            if (string.IsNullOrWhiteSpace(scene))
            {
                return new ActionStep
                {
                    Type = ActionStepType.Skipped,
                    Note = "OBS scene action had no scene name (" + typeId + ")"
                };
            }

            var target = ReadString(settings, "target", "Target");
            var preview = !string.IsNullOrWhiteSpace(target)
                          && target.Equals("preview", StringComparison.OrdinalIgnoreCase);
            return new ActionStep
            {
                Type = ActionStepType.Obs,
                ObsAction = preview ? ObsActionType.SetCurrentPreviewScene : ObsActionType.SetCurrentProgramScene,
                ObsScene = scene
            };
        }

        if (IsObsSourceType(id))
        {
            var scene = ReadSceneName(settings);
            var source = ReadString(settings, "sourceName", "SourceName", "source", "Source", "item", "Item");
            var visible = ReadBool(settings, "visible", "Visible", "enabled", "Enabled", "sceneItemEnabled");
            if (string.IsNullOrWhiteSpace(source))
            {
                return new ActionStep
                {
                    Type = ActionStepType.Skipped,
                    Note = "OBS source action had no source name (" + typeId + ")"
                };
            }

            return new ActionStep
            {
                Type = ActionStepType.Obs,
                ObsAction = visible == false ? ObsActionType.HideSource : ObsActionType.ShowSource,
                ObsScene = scene,
                ObsSource = source
            };
        }

        if (IsObsStreamType(id) && TryReadStartStop(settings, out var startStream))
        {
            return new ActionStep
            {
                Type = ActionStepType.Obs,
                ObsAction = startStream ? ObsActionType.StartStream : ObsActionType.StopStream
            };
        }

        if (IsObsRecordType(id) && TryReadStartStop(settings, out var startRecord))
        {
            return new ActionStep
            {
                Type = ActionStepType.Obs,
                ObsAction = startRecord ? ObsActionType.StartRecord : ObsActionType.StopRecord
            };
        }

        _ = title;
        return null;
    }

    private static bool IsMultiActionType(string? typeId)
    {
        if (string.IsNullOrWhiteSpace(typeId))
        {
            return false;
        }

        var id = typeId.Trim().ToLowerInvariant();
        if (IsDelayType(id) || id.Contains("random", StringComparison.Ordinal))
        {
            return false;
        }

        return id.Contains("multiaction", StringComparison.Ordinal)
               && (id.Contains("routine", StringComparison.Ordinal)
                   || id.EndsWith(".multiaction", StringComparison.Ordinal)
                   || id.EndsWith(".multiactions", StringComparison.Ordinal)
                   || id.Contains(".multiactions.", StringComparison.Ordinal)
                   || id.EndsWith(".system.multiaction", StringComparison.Ordinal));
    }

    private static bool IsDelayType(string id) =>
        id.Contains("multiactions.delay", StringComparison.Ordinal)
        || id.EndsWith(".delay", StringComparison.Ordinal);

    private static bool IsOpenType(string id) =>
        id.Contains("system.open", StringComparison.Ordinal)
        || id.Contains("system.website", StringComparison.Ordinal)
        || id.Contains("system.webpage", StringComparison.Ordinal)
        || id.EndsWith(".open", StringComparison.Ordinal)
        || id.EndsWith(".openurl", StringComparison.Ordinal)
        || id.Contains("openapplication", StringComparison.Ordinal)
        || id.Contains("system.openapp", StringComparison.Ordinal);

    private static bool IsObsSceneType(string id)
    {
        if (!id.Contains("obs", StringComparison.Ordinal))
        {
            return false;
        }

        if (id.Contains("collection", StringComparison.Ordinal)
            || id.Contains("transition", StringComparison.Ordinal)
            || id.Contains("source", StringComparison.Ordinal)
            || id.Contains("item", StringComparison.Ordinal))
        {
            return false;
        }

        return id.Contains(".scene", StringComparison.Ordinal)
               || id.Contains("setscene", StringComparison.Ordinal)
               || id.Contains("set-scene", StringComparison.Ordinal);
    }

    private static bool IsObsSourceType(string id) =>
        id.Contains("obs", StringComparison.Ordinal)
        && (id.Contains("sourcevisibility", StringComparison.Ordinal)
            || id.Contains("source-visibility", StringComparison.Ordinal)
            || id.Contains("showsource", StringComparison.Ordinal)
            || id.Contains("hidesource", StringComparison.Ordinal));

    private static bool IsStudioTransitionType(string id) =>
        id.Contains("obs", StringComparison.Ordinal)
        && (id.Contains("transitionstudio", StringComparison.Ordinal)
            || id.Contains("transition-studio", StringComparison.Ordinal)
            || id.Contains("studiomodetransition", StringComparison.Ordinal));

    private static bool IsObsStreamType(string id) =>
        id.Contains("obs", StringComparison.Ordinal)
        && (id.Contains(".stream", StringComparison.Ordinal) || id.Contains("streaming", StringComparison.Ordinal))
        && !id.Contains("scene", StringComparison.Ordinal);

    private static bool IsObsRecordType(string id) =>
        id.Contains("obs", StringComparison.Ordinal)
        && (id.Contains(".record", StringComparison.Ordinal) || id.Contains("recording", StringComparison.Ordinal));

    private static string? GetTypeId(JsonElement action)
    {
        var candidates = new List<string>();
        foreach (var name in new[] { "UUID", "uuid", "Uuid", "ActionID", "actionID", "ActionId", "actionId" })
        {
            var value = ReadString(action, name);
            if (!string.IsNullOrWhiteSpace(value))
            {
                candidates.Add(value);
            }
        }

        var plugin = candidates.FirstOrDefault(IsPluginTypeId);
        return plugin ?? candidates.FirstOrDefault();
    }

    private static bool IsPluginTypeId(string value) =>
        value.StartsWith("com.", StringComparison.OrdinalIgnoreCase)
        && value.Contains('.', StringComparison.Ordinal)
        && !Guid.TryParse(value, out _);

    private static string? ReadTitle(JsonElement action)
    {
        if (TryGetPropertyIgnoreCase(action, out var states, "States", "states")
            && states.ValueKind == JsonValueKind.Array)
        {
            foreach (var state in states.EnumerateArray())
            {
                var title = NormalizeTitle(ReadString(state, "Title", "title", "Name", "name"));
                if (!string.IsNullOrWhiteSpace(title))
                {
                    return title;
                }
            }
        }

        return NormalizeTitle(ReadString(action, "Title", "title", "Name", "name", "LinkedTitle"));
    }

    public static string? NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return title;
        }

        return Regex.Replace(title.Replace('\r', ' ').Replace('\n', ' '), @"\s+", " ").Trim();
    }

    private static string? ReadOpenPath(JsonElement settings)
    {
        var path = ReadString(settings, "path", "Path", "file", "File", "url", "URL", "Url", "uri", "Uri", "application", "Application", "appPath", "AppPath");
        if (!string.IsNullOrWhiteSpace(path))
        {
            return StripSurroundingQuotes(path);
        }

        if (TryGetPropertyIgnoreCase(settings, out var openInBrowser, "openInBrowser", "OpenInBrowser")
            && openInBrowser.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(openInBrowser.GetString()))
        {
            return StripSurroundingQuotes(openInBrowser.GetString());
        }

        return null;
    }

    public static string? StripSurroundingQuotes(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        value = value.Trim();
        if (value.Length >= 2
            && ((value[0] == '"' && value[^1] == '"')
                || (value[0] == '\'' && value[^1] == '\'')))
        {
            return value[1..^1].Trim();
        }

        return value;
    }

    private static string? ReadSceneName(JsonElement settings)
    {
        var scene = ReadString(settings, "sceneName", "SceneName", "scene", "Scene");
        if (!string.IsNullOrWhiteSpace(scene))
        {
            return scene.Trim();
        }

        foreach (var key in new[] { "scene", "Scene", "settings", "Settings" })
        {
            if (TryGetPropertyIgnoreCase(settings, out var nested, key) && nested.ValueKind == JsonValueKind.Object)
            {
                scene = ReadString(nested, "sceneName", "SceneName", "name", "Name", "scene", "Scene");
                if (!string.IsNullOrWhiteSpace(scene))
                {
                    return scene.Trim();
                }
            }
        }

        return null;
    }

    private static bool TryReadDelaySeconds(JsonElement settings, out double seconds)
    {
        seconds = 0;
        if (settings.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var unit = ReadString(settings, "unit", "Unit", "units", "Units", "delayUnit", "DelayUnit");
        foreach (var key in new[]
                 {
                     "Delay", "delay", "DelayMs", "delayMs", "milliseconds", "Milliseconds", "ms", "Ms",
                     "Duration", "duration", "seconds", "Seconds", "value", "Value"
                 })
        {
            if (!TryGetNumber(settings, key, out var value))
            {
                continue;
            }

            seconds = ConvertDelay(value, key, unit);
            if (seconds < 0)
            {
                seconds = 0;
            }

            return true;
        }

        return false;
    }

    private static double ConvertDelay(double value, string key, string? unit)
    {
        if (KeyLooksLikeSeconds(key) || UnitLooksLikeSeconds(unit))
        {
            return value;
        }

        if (KeyLooksLikeMilliseconds(key) || UnitLooksLikeMilliseconds(unit))
        {
            return value / 1000.0;
        }

        // Elgato documents Multi Action Delay in milliseconds.
        return value / 1000.0;
    }

    private static bool KeyLooksLikeSeconds(string key) =>
        key.Equals("seconds", StringComparison.OrdinalIgnoreCase)
        || key.Equals("Seconds", StringComparison.Ordinal);

    private static bool KeyLooksLikeMilliseconds(string key) =>
        key.Contains("ms", StringComparison.OrdinalIgnoreCase)
        || key.Contains("millisecond", StringComparison.OrdinalIgnoreCase);

    private static bool UnitLooksLikeSeconds(string? unit) =>
        !string.IsNullOrWhiteSpace(unit)
        && (unit.StartsWith("sec", StringComparison.OrdinalIgnoreCase) || unit.Equals("s", StringComparison.OrdinalIgnoreCase));

    private static bool UnitLooksLikeMilliseconds(string? unit) =>
        !string.IsNullOrWhiteSpace(unit)
        && (unit.StartsWith("ms", StringComparison.OrdinalIgnoreCase) || unit.Contains("milli", StringComparison.OrdinalIgnoreCase));

    private static bool TryReadStartStop(JsonElement settings, out bool start)
    {
        start = false;
        var text = ReadString(settings, "action", "Action", "mode", "Mode", "state", "State", "operation", "Operation");
        if (!string.IsNullOrWhiteSpace(text))
        {
            if (text.Contains("start", StringComparison.OrdinalIgnoreCase)
                || text.Equals("on", StringComparison.OrdinalIgnoreCase))
            {
                start = true;
                return true;
            }

            if (text.Contains("stop", StringComparison.OrdinalIgnoreCase)
                || text.Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                start = false;
                return true;
            }
        }

        if (ReadBool(settings, "start", "Start") is { } startFlag)
        {
            start = startFlag;
            return true;
        }

        return false;
    }

    private static bool? ReadBool(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var name in names)
        {
            if (!TryGetPropertyIgnoreCase(element, out var value, name))
            {
                continue;
            }

            if (value.ValueKind is JsonValueKind.True)
            {
                return true;
            }

            if (value.ValueKind is JsonValueKind.False)
            {
                return false;
            }

            if (value.ValueKind == JsonValueKind.String
                && bool.TryParse(value.GetString(), out var parsed))
            {
                return parsed;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            {
                return number != 0;
            }
        }

        return null;
    }

    private static bool TryGetNumber(JsonElement element, string name, out double value)
    {
        value = 0;
        if (element.ValueKind != JsonValueKind.Object
            || !TryGetPropertyIgnoreCase(element, out var property, name))
        {
            return false;
        }

        if (property.ValueKind == JsonValueKind.Number && property.TryGetDouble(out value))
        {
            return true;
        }

        if (property.ValueKind == JsonValueKind.String
            && double.TryParse(property.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        return false;
    }

    private static string? ReadString(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var name in names)
        {
            if (TryGetPropertyIgnoreCase(element, out var value, name)
                && value.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(value.GetString()))
            {
                return value.GetString();
            }
        }

        return null;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, out JsonElement value, params string[] names)
    {
        value = default;
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (var property in element.EnumerateObject())
        {
            foreach (var name in names)
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        return false;
    }

    private static string GuessProfileName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        try
        {
            var dir = Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(dir))
            {
                return string.Empty;
            }

            var name = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (name.EndsWith(".sdProfile", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFileNameWithoutExtension(name);
            }

            var parent = Path.GetDirectoryName(dir);
            if (!string.IsNullOrWhiteSpace(parent))
            {
                var parentName = Path.GetFileName(parent);
                if (parentName.EndsWith(".sdProfile", StringComparison.OrdinalIgnoreCase))
                {
                    return Path.GetFileNameWithoutExtension(parentName);
                }
            }

            return name;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static IEnumerable<string> PossibleAppDataBases()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                seen.Add(path);
            }
        }

        Add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        var env = Environment.GetEnvironmentVariable("APPDATA");
        if (!string.IsNullOrWhiteSpace(env))
        {
            Add(env);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
        {
            Add(Path.Combine(home, "AppData", "Roaming"));
            Add(Path.Combine(home, "Library", "Application Support", "com.elgato.StreamDeck"));
        }

        return seen;
    }
}
