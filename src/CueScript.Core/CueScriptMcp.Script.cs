using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CueScript;

public static partial class CueScriptMcpTools
{
    private const string NewScriptSchema = """
        {
          "type": "object",
          "properties": {
            "title": { "type": "string", "description": "Heading for the new cue list. Default Cue list." },
            "confirm": { "type": "boolean", "description": "Required true when the current list has cues or unsaved edits." }
          },
          "additionalProperties": false
        }
        """;

    private const string TitleSchema = """
        {
          "type": "object",
          "properties": {
            "title": { "type": "string", "description": "New heading for the cue list." }
          },
          "required": ["title"],
          "additionalProperties": false
        }
        """;

    private const string ConfirmSchema = """
        {
          "type": "object",
          "properties": {
            "confirm": { "type": "boolean", "description": "Must be true. Clears every cue. Unsaved work is discarded." }
          },
          "required": ["confirm"],
          "additionalProperties": false
        }
        """;

    private const string AddCueSchema = """
        {
          "type": "object",
          "properties": {
            "text": { "type": "string", "description": "Cue wording shown on the card." },
            "at": { "type": "integer", "minimum": 0, "description": "0-based insert position among cues (not Begin/End). Omit to append." },
            "time": { "type": "string", "description": "Optional clock time: HH:mm, HH:mm:ss, or ISO 8601." },
            "duration": { "type": ["string", "number"], "description": "Optional duration: seconds (90) or mm:ss (15:00)." }
          },
          "required": ["text"],
          "additionalProperties": false
        }
        """;

    private const string UpdateCueSchema = """
        {
          "type": "object",
          "properties": {
            "index": { "type": "integer", "minimum": 0, "description": "0-based index among cues, not including Begin or End." },
            "order": { "type": "number", "description": "Order number on the cue." },
            "text": { "type": "string", "description": "Replacement cue wording." },
            "time": { "type": ["string", "null"], "description": "Replacement clock time, or null to clear." },
            "duration": { "type": ["string", "number", "null"], "description": "Replacement duration, or null to clear." }
          },
          "additionalProperties": false
        }
        """;

    private const string MoveCueSchema = """
        {
          "type": "object",
          "properties": {
            "from": { "type": "integer", "minimum": 0, "description": "0-based index of the cue to move." },
            "to": { "type": "integer", "minimum": 0, "description": "0-based destination index among cues." }
          },
          "required": ["from", "to"],
          "additionalProperties": false
        }
        """;

    private const string RemoveCueSchema = """
        {
          "type": "object",
          "properties": {
            "index": { "type": "integer", "minimum": 0, "description": "0-based index among cues, not including Begin or End." },
            "order": { "type": "number", "description": "Order number on the cue." },
            "confirm": { "type": "boolean", "description": "Must be true. Removing a cue cannot be undone." }
          },
          "required": ["confirm"],
          "additionalProperties": false
        }
        """;

    private const string AddStepSchema = """
        {
          "type": "object",
          "properties": {
            "index": { "type": "integer", "minimum": 0, "description": "0-based cue index, not including Begin or End." },
            "order": { "type": "number", "description": "Order number on the cue." },
            "option": { "type": "string", "description": "Main (default) or Alt." },
            "type": { "type": "string", "description": "Camera, Delay, Mixer, Obs, Open, or PowerShell." },
            "camera": { "type": "string" },
            "cameraAction": { "type": "string", "description": "PresetCall, PresetSet, PanTilt, ZoomIn, ZoomOut, Home, Stop, or Absolute." },
            "preset": { "type": "integer" },
            "direction": { "type": "string" },
            "seconds": { "type": "number" },
            "endEarlyOnLeave": { "type": "boolean" },
            "panSpeed": { "type": "integer" },
            "tiltSpeed": { "type": "integer" },
            "zoomSpeed": { "type": "integer" },
            "panPosition": { "type": "string" },
            "tiltPosition": { "type": "string" },
            "obsAction": { "type": "string" },
            "obsScene": { "type": "string" },
            "obsSource": { "type": "string" },
            "path": { "type": "string" },
            "arguments": { "type": "string" },
            "scriptPath": { "type": "string" },
            "command": { "type": "string" },
            "mixerAction": { "type": "string" },
            "mixerChannel": { "type": "integer" },
            "mixerLevel": { "type": "number" },
            "mixerMuteGroup": { "type": "integer" },
            "mixerShow": { "type": "string" },
            "mixerSnapshot": { "type": "string" }
          },
          "required": ["type"],
          "additionalProperties": false
        }
        """;

    private const string RemoveStepSchema = """
        {
          "type": "object",
          "properties": {
            "index": { "type": "integer", "minimum": 0, "description": "0-based cue index, not including Begin or End." },
            "order": { "type": "number", "description": "Order number on the cue." },
            "option": { "type": "string", "description": "Main (default) or Alt." },
            "step": { "type": "integer", "minimum": 0, "description": "0-based index in that Main or Alt step list." }
          },
          "required": ["step"],
          "additionalProperties": false
        }
        """;

    private const string SaveScriptSchema = """
        {
          "type": "object",
          "properties": {
            "path": { "type": "string", "description": "Destination .json file on this computer." },
            "confirm": { "type": "boolean", "description": "Required true when that file already exists." }
          },
          "required": ["path"],
          "additionalProperties": false
        }
        """;

    private static void RegisterScriptTools(McpToolRegistry registry, ICueListSession session)
    {
        registry.Register(
            "new_script",
            "Start a blank cue list in the live window. Does not load a JSON file. If the current list has cues or unsaved edits, pass confirm true. Clears visited state and the highlight.",
            NewScriptSchema,
            (args, _) => Task.FromResult(NewScript(session, args)));
        registry.Register(
            "set_script_title",
            "Set the heading of the live cue list without changing cues.",
            TitleSchema,
            (args, _) => Task.FromResult(SetScriptTitle(session, args)));
        registry.Register(
            "clear_script",
            "Remove every cue from the live list. Pass confirm true. Unsaved work is discarded. Begin and End stay.",
            ConfirmSchema,
            (args, _) => Task.FromResult(ClearScript(session, args)));
        registry.Register(
            "add_cue",
            "Append or insert one cue by wording, without writing JSON. Optional at (0-based insert index), time, and duration. Inline steps can be added afterward with add_step. Replaces the live list (clears visited and highlight).",
            AddCueSchema,
            (args, _) => Task.FromResult(AddCue(session, args)));
        registry.Register(
            "update_cue",
            "Change one cue's text, time, and/or duration. Pass index (0-based among cues) or order. Pass time or duration as null to clear that field. Does not change steps.",
            UpdateCueSchema,
            (args, _) => Task.FromResult(UpdateCue(session, args)));
        registry.Register(
            "move_cue",
            "Reorder one cue. from and to are 0-based indexes among cues, not including Begin or End. Order numbers are rewritten 1..n.",
            MoveCueSchema,
            (args, _) => Task.FromResult(MoveCue(session, args)));
        registry.Register(
            "remove_cue",
            "Delete one cue. Pass index or order, and confirm true.",
            RemoveCueSchema,
            (args, _) => Task.FromResult(RemoveCue(session, args)));
        registry.Register(
            "add_step",
            "Add a Main or Alt step to one cue. Pass index or order, type, and type-specific fields (for example Camera with camera and preset, Delay with seconds, Obs with obsAction). Does not run the step. Image board zones stay on the Board tab; this edits the cue list.",
            AddStepSchema,
            (args, _) => Task.FromResult(AddStep(session, args)));
        registry.Register(
            "remove_step",
            "Remove one Main or Alt step from a cue. Pass index or order, optional option (Main or Alt), and step (0-based).",
            RemoveStepSchema,
            (args, _) => Task.FromResult(RemoveStep(session, args)));
        registry.Register(
            "get_script",
            "Return the live cue list as JSON you can keep editing: title, dirty, file path, cues, and inline steps. Includes PowerShell command text and Open arguments so you can edit them. Does not include passwords, camera logins, the mixer IP, or the MCP token.",
            EmptySchema,
            (_, _) => Task.FromResult(GetScript(session)));
        registry.Register(
            "save_script",
            "Write the live cue list to a JSON file on this computer. If the file already exists, pass confirm true. Remembers the path for Reload. Does not include passwords or camera logins.",
            SaveScriptSchema,
            (args, _) => Task.FromResult(SaveScript(session, args)));
    }

    private static McpToolResult NewScript(ICueListSession session, JsonElement args)
    {
        TryGetOptionalString(args, "title", out var title);
        var confirm = TryGetOptionalBoolean(args, "confirm", out var flag) && flag;
        return FromEdit(session.NewScript(title, confirm));
    }

    private static McpToolResult SetScriptTitle(ICueListSession session, JsonElement args)
    {
        if (!TryGetOptionalString(args, "title", out var title) || string.IsNullOrWhiteSpace(title))
        {
            return McpToolResult.Failure("Pass title, the cue list heading.");
        }

        return FromEdit(session.SetScriptTitle(title));
    }

    private static McpToolResult ClearScript(ICueListSession session, JsonElement args)
    {
        var confirm = TryGetOptionalBoolean(args, "confirm", out var flag) && flag;
        return FromEdit(session.ClearScript(confirm));
    }

    private static McpToolResult AddCue(ICueListSession session, JsonElement args)
    {
        if (!TryGetOptionalString(args, "text", out var text) || string.IsNullOrWhiteSpace(text))
        {
            return McpToolResult.Failure("Pass text, the cue wording.");
        }

        int? at = null;
        if (HasProperty(args, "at"))
        {
            if (!TryGetOptionalInt(args, "at", out var index))
            {
                return McpToolResult.Failure("at must be an integer, 0-based insert position.");
            }

            at = index;
        }

        TryGetOptionalString(args, "time", out var time);
        if (!TryReadDuration(args, "duration", out var duration, out var durationError))
        {
            return McpToolResult.Failure(durationError);
        }

        return FromEdit(session.AddCue(text, at, NullIfEmpty(time), duration));
    }

    private static McpToolResult UpdateCue(ICueListSession session, JsonElement args)
    {
        if (!TryReadCueId(args, out var index, out var order, out var idError))
        {
            return McpToolResult.Failure(idError);
        }

        var hasText = TryGetOptionalString(args, "text", out var text);
        var hasTime = HasProperty(args, "time");
        var hasDuration = HasProperty(args, "duration");
        string? time = null;
        if (hasTime && !IsJsonNull(args, "time"))
        {
            if (!TryGetOptionalString(args, "time", out time))
            {
                return McpToolResult.Failure("time must be a string or null.");
            }
        }

        string? duration = null;
        if (hasDuration && !IsJsonNull(args, "duration"))
        {
            if (!TryReadDuration(args, "duration", out duration, out var durationError))
            {
                return McpToolResult.Failure(durationError);
            }
        }

        return FromEdit(session.UpdateCue(
            index,
            order,
            hasText ? text : null,
            hasTime,
            hasTime ? time : null,
            hasDuration,
            hasDuration ? duration : null));
    }

    private static McpToolResult MoveCue(ICueListSession session, JsonElement args)
    {
        if (!TryGetOptionalInt(args, "from", out var from) || !TryGetOptionalInt(args, "to", out var to))
        {
            return McpToolResult.Failure("Pass from and to, 0-based indexes among cues.");
        }

        return FromEdit(session.MoveCue(from, to));
    }

    private static McpToolResult RemoveCue(ICueListSession session, JsonElement args)
    {
        if (!TryReadCueId(args, out var index, out var order, out var idError))
        {
            return McpToolResult.Failure(idError);
        }

        var confirm = TryGetOptionalBoolean(args, "confirm", out var flag) && flag;
        return FromEdit(session.RemoveCue(index, order, confirm));
    }

    private static McpToolResult AddStep(ICueListSession session, JsonElement args)
    {
        if (!TryReadCueId(args, out var index, out var order, out var idError))
        {
            return McpToolResult.Failure(idError);
        }

        if (!TryReadOption(args, out var alt, out var optionError))
        {
            return McpToolResult.Failure(optionError);
        }

        if (!ActionStepBuilder.TryBuild(args, out var step, out var stepError))
        {
            return McpToolResult.Failure(stepError);
        }

        return FromEdit(session.AddStep(index, order, alt, step));
    }

    private static McpToolResult RemoveStep(ICueListSession session, JsonElement args)
    {
        if (!TryReadCueId(args, out var index, out var order, out var idError))
        {
            return McpToolResult.Failure(idError);
        }

        if (!TryReadOption(args, out var alt, out var optionError))
        {
            return McpToolResult.Failure(optionError);
        }

        if (!TryGetOptionalInt(args, "step", out var stepIndex))
        {
            return McpToolResult.Failure("Pass step, the 0-based index in that cue's Main or Alt list.");
        }

        return FromEdit(session.RemoveStep(index, order, alt, stepIndex));
    }

    private static McpToolResult GetScript(ICueListSession session)
    {
        var script = session.GetScript();
        var json = CueListEditing.WriteFileJson(new CueList(script.Title, script.Source, script.Items));
        var text = new StringBuilder();
        text.Append(script.Title).Append(": ").Append(script.Items.Count)
            .Append(script.Items.Count == 1 ? " cue" : " cues");
        if (script.Dirty)
        {
            text.Append(", unsaved edits");
        }

        if (!string.IsNullOrWhiteSpace(script.Path))
        {
            text.Append(", file ").Append(script.Path);
        }
        else
        {
            text.Append(", not saved to a file");
        }

        text.Append('.');
        var structured = JsonNode.Parse(json)!.AsObject();
        structured["dirty"] = script.Dirty;
        structured["path"] = script.Path;
        structured["source"] = script.Source;
        return McpToolResult.Success(text.ToString(), structured);
    }

    private static McpToolResult SaveScript(ICueListSession session, JsonElement args)
    {
        if (!TryGetOptionalString(args, "path", out var path) || string.IsNullOrWhiteSpace(path))
        {
            return McpToolResult.Failure("Pass path, the .json file to write.");
        }

        var confirm = TryGetOptionalBoolean(args, "confirm", out var flag) && flag;
        return FromEdit(session.SaveScript(path, confirm));
    }

    private static McpToolResult FromEdit(CueEditResult result)
    {
        var structured = new JsonObject
        {
            ["title"] = result.List.Title,
            ["itemCount"] = result.List.Items.Count,
            ["cueIndex"] = result.CueIndex is int cue ? JsonValue.Create(cue) : null,
            ["stepIndex"] = result.StepIndex is int step ? JsonValue.Create(step) : null
        };
        return result.Ok
            ? McpToolResult.Success(result.Message, structured)
            : McpToolResult.Failure(result.Message, structured);
    }

    private static bool TryReadCueId(JsonElement args, out int? index, out double? order, out string error)
    {
        index = null;
        order = null;
        error = string.Empty;
        var hasIndex = HasProperty(args, "index") && !IsJsonNull(args, "index");
        var hasOrder = HasProperty(args, "order") && !IsJsonNull(args, "order");
        if (hasIndex && hasOrder)
        {
            error = "Pass index or order, not both.";
            return false;
        }

        if (!hasIndex && !hasOrder)
        {
            error = "Pass index (0-based among cues) or order (the cue's order number).";
            return false;
        }

        if (hasIndex)
        {
            if (!TryGetOptionalInt(args, "index", out var value))
            {
                error = "index must be an integer.";
                return false;
            }

            index = value;
            return true;
        }

        if (!TryGetOptionalDouble(args, "order", out var orderValue))
        {
            error = "order must be a number.";
            return false;
        }

        order = orderValue;
        return true;
    }

    private static bool TryReadOption(JsonElement args, out bool alt, out string error)
    {
        alt = false;
        error = string.Empty;
        if (!HasProperty(args, "option") || IsJsonNull(args, "option"))
        {
            return true;
        }

        if (!TryGetOptionalString(args, "option", out var text))
        {
            error = "option must be Main or Alt.";
            return false;
        }

        if (text.Equals("alt", StringComparison.OrdinalIgnoreCase))
        {
            alt = true;
            return true;
        }

        if (text.Equals("main", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        error = "option must be Main or Alt.";
        return false;
    }

    private static bool TryReadDuration(JsonElement args, string name, out string? duration, out string error)
    {
        duration = null;
        error = string.Empty;
        if (!HasProperty(args, name) || IsJsonNull(args, name))
        {
            return true;
        }

        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var element))
        {
            return true;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out var seconds))
        {
            duration = seconds.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            duration = element.GetString();
            return true;
        }

        error = "duration must be seconds (90) or mm:ss (15:00).";
        return false;
    }

    private static bool HasProperty(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out _);

    private static bool IsJsonNull(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object &&
        args.TryGetProperty(name, out var element) &&
        element.ValueKind == JsonValueKind.Null;

    private static bool TryGetOptionalString(JsonElement args, string name, out string value)
    {
        value = string.Empty;
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty(name, out var element) ||
            element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = element.GetString() ?? string.Empty;
        return true;
    }

    private static bool TryGetOptionalBoolean(JsonElement args, string name, out bool value)
    {
        value = false;
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty(name, out var element) ||
            element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = element.GetBoolean();
        return true;
    }

    private static bool TryGetOptionalInt(JsonElement args, string name, out int value)
    {
        value = 0;
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty(name, out var element) ||
            element.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        return element.TryGetInt32(out value);
    }

    private static bool TryGetOptionalDouble(JsonElement args, string name, out double value)
    {
        value = 0;
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty(name, out var element) ||
            element.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        return element.TryGetDouble(out value);
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
