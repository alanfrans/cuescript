using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CueScript;

public sealed class CameraListResult
{
    public IReadOnlyList<CameraView> Cameras { get; init; } = Array.Empty<CameraView>();
}

public sealed class CameraView
{
    public string Name { get; init; } = "";

    public string Type { get; init; } = "";

    public string Ip { get; init; } = "";

    public int Port { get; init; }

    public int? Address { get; init; }

    public string Protocol { get; init; } = "";

    public string? Transport { get; init; }

    public bool HasLogin { get; init; }

    public bool HasAbsolute { get; init; }
}

public sealed class CameraTypesResult
{
    public IReadOnlyList<CameraTypeView> Types { get; init; } = Array.Empty<CameraTypeView>();
}

public sealed class CameraTypeView
{
    public string Name { get; init; } = "";

    public string Protocol { get; init; } = "";

    public string? Transport { get; init; }

    public int DefaultPort { get; init; }

    public string Auth { get; init; } = "none";

    public bool BuiltIn { get; init; }

    public bool OverridesBuiltIn { get; init; }

    public bool HasAbsolute { get; init; }

    public IReadOnlyList<string> Actions { get; init; } = Array.Empty<string>();
}

public sealed class CameraCommandResult
{
    public bool Ok { get; init; }

    public string Message { get; init; } = "";

    public string? Description { get; init; }

    public static CameraCommandResult Success(string message, string? description = null) =>
        new() { Ok = true, Message = message, Description = description };

    public static CameraCommandResult Fail(string message, string? description = null) =>
        new() { Ok = false, Message = message, Description = description };
}

public static partial class CueScriptMcpTools
{
    private const int MoveSecondsMaximum = 600;
    private const int DefaultPanTiltSpeed = 5;

    private const string CameraNameSchema = """
        {
          "type": "object",
          "properties": {
            "camera": { "type": "string", "description": "Camera name from list_cameras. Matching ignores case." },
            "preset": { "type": "integer", "minimum": 0, "maximum": 254, "description": "Preset number stored on the camera, 0 to 254." }
          },
          "required": ["camera", "preset"],
          "additionalProperties": false
        }
        """;

    private const string SavePresetSchema = """
        {
          "type": "object",
          "properties": {
            "camera": { "type": "string", "description": "Camera name from list_cameras. Matching ignores case." },
            "preset": { "type": "integer", "minimum": 0, "maximum": 254, "description": "Preset number to overwrite on the camera, 0 to 254." },
            "confirm": { "type": "boolean", "description": "Must be true. Saving a preset replaces the position stored in that slot." }
          },
          "required": ["camera", "preset", "confirm"],
          "additionalProperties": false
        }
        """;

    private const string MoveSchema = """
        {
          "type": "object",
          "properties": {
            "camera": { "type": "string", "description": "Camera name from list_cameras. Matching ignores case." },
            "action": {
              "type": "string",
              "description": "PanTilt, ZoomIn, ZoomOut, Home, Stop, or Absolute. Timed pan/tilt and zoom send a stop when the duration ends, the same as a Camera step."
            },
            "direction": {
              "type": "string",
              "description": "Required for PanTilt: Left, Right, Up, Down, UpLeft, UpRight, DownLeft, or DownRight."
            },
            "seconds": { "type": "number", "minimum": 0.001, "maximum": 600, "description": "How long to pan, tilt, or zoom before stop. Required for PanTilt, ZoomIn, and ZoomOut." },
            "panSpeed": { "type": "integer", "description": "Pan speed. Omitted uses 5, then the camera profile clamps it." },
            "tiltSpeed": { "type": "integer", "description": "Tilt speed. Omitted uses 5, then the camera profile clamps it." },
            "zoomSpeed": { "type": "integer", "description": "Zoom speed. Omitted uses 0, then the camera profile clamps it." },
            "panPosition": { "type": "string", "description": "Required for Absolute: 4 hex digits, for example 0000." },
            "tiltPosition": { "type": "string", "description": "Required for Absolute: 4 hex digits, for example 0000." }
          },
          "required": ["camera", "action"],
          "additionalProperties": false
        }
        """;

    private static void RegisterCameraTools(McpToolRegistry registry, ICueListSession session)
    {
        registry.Register(
            "list_cameras",
            "List the cameras in Settings: name, type, IP, port, optional VISCA address, protocol, and whether a login is stored. Does not include user names, passwords, or the mixer IP.",
            EmptySchema,
            (_, _) => Task.FromResult(ListCameras(session)));
        registry.Register(
            "list_camera_types",
            "List camera profiles (built-in and any JSON in the camera-types folder): name, protocol, VISCA transport, default port, auth kind (none or digest), and action keys such as presetRecall. Does not include command templates or credentials.",
            EmptySchema,
            (_, _) => Task.FromResult(ListCameraTypes(session)));
        registry.Register(
            "recall_camera_preset",
            "Recall a stored preset on one camera, the same as a Camera step with action PresetCall (Test now). Pass camera and preset. Does not move the cue list highlight.",
            CameraNameSchema,
            (args, ct) => RecallPreset(session, args, ct));
        registry.Register(
            "save_camera_preset",
            "Save the camera's current position into a preset slot, the same as a Camera step with action PresetSet. This overwrites that preset on the camera. Pass camera, preset, and confirm true. Does not move the cue list highlight.",
            SavePresetSchema,
            (args, ct) => SavePreset(session, args, ct));
        registry.Register(
            "move_camera",
            "Move one camera now, the same as a Camera step (Test now): PanTilt with a direction, ZoomIn, ZoomOut, Home, Stop, or Absolute. Timed pan/tilt and zoom wait, then send stop. Does not move the cue list highlight.",
            MoveSchema,
            (args, ct) => MoveCamera(session, args, ct));
    }

    private static McpToolResult ListCameras(ICueListSession session)
    {
        var listed = session.ListCameras();
        var text = new StringBuilder();
        text.Append(listed.Cameras.Count).Append(listed.Cameras.Count == 1 ? " camera" : " cameras").Append(" in Settings.");
        var array = new JsonArray();
        foreach (var camera in listed.Cameras)
        {
            text.Append("\n- ").Append(camera.Name)
                .Append(" (").Append(camera.Type);
            if (!string.IsNullOrEmpty(camera.Protocol))
            {
                text.Append(", ").Append(camera.Protocol);
                if (!string.IsNullOrEmpty(camera.Transport))
                {
                    text.Append(' ').Append(camera.Transport);
                }
            }

            text.Append(')');
            if (string.IsNullOrWhiteSpace(camera.Ip))
            {
                text.Append(" has no IP");
            }
            else
            {
                text.Append(' ').Append(camera.Ip);
                if (camera.Port is > 0 and not CameraDevice.DefaultHttpPort)
                {
                    text.Append(':').Append(camera.Port.ToString(CultureInfo.InvariantCulture));
                }
            }

            if (camera.Address is int address)
            {
                text.Append(" address ").Append(address.ToString(CultureInfo.InvariantCulture));
            }

            if (camera.HasLogin)
            {
                text.Append(" (login stored)");
            }

            array.Add(CameraJson(camera));
        }

        return McpToolResult.Success(text.ToString(), new JsonObject { ["cameras"] = array });
    }

    private static McpToolResult ListCameraTypes(ICueListSession session)
    {
        var listed = session.ListCameraTypes();
        var text = new StringBuilder();
        text.Append(listed.Types.Count).Append(listed.Types.Count == 1 ? " camera type" : " camera types").Append('.');
        var array = new JsonArray();
        foreach (var type in listed.Types)
        {
            text.Append("\n- ").Append(type.Name)
                .Append(" (").Append(type.Protocol);
            if (!string.IsNullOrEmpty(type.Transport))
            {
                text.Append(' ').Append(type.Transport);
            }

            text.Append(", port ").Append(type.DefaultPort.ToString(CultureInfo.InvariantCulture)).Append(')');
            if (type.BuiltIn)
            {
                text.Append(type.OverridesBuiltIn ? " built-in, overridden by a file" : " built-in");
            }

            if (type.HasAbsolute)
            {
                text.Append(", absolute position");
            }

            array.Add(TypeJson(type));
        }

        return McpToolResult.Success(text.ToString(), new JsonObject { ["types"] = array });
    }

    private static Task<McpToolResult> RecallPreset(ICueListSession session, JsonElement args, CancellationToken cancellationToken)
    {
        if (!TryGetCameraName(args, out var camera))
        {
            return Task.FromResult(McpToolResult.Failure("Pass camera, the camera name from list_cameras."));
        }

        if (!TryGetPreset(args, out var preset, out var presetError))
        {
            return Task.FromResult(McpToolResult.Failure(presetError));
        }

        var step = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = camera,
            CameraAction = CameraAction.PresetCall,
            Preset = preset
        };
        return RunCamera(session, step, cancellationToken);
    }

    private static Task<McpToolResult> SavePreset(ICueListSession session, JsonElement args, CancellationToken cancellationToken)
    {
        if (!TryGetCameraName(args, out var camera))
        {
            return Task.FromResult(McpToolResult.Failure("Pass camera, the camera name from list_cameras."));
        }

        if (!TryGetPreset(args, out var preset, out var presetError))
        {
            return Task.FromResult(McpToolResult.Failure(presetError));
        }

        if (!TryGetBoolean(args, "confirm", out var confirm) || !confirm)
        {
            return Task.FromResult(McpToolResult.Failure(
                "Saving a preset overwrites that slot on the camera. Pass confirm true to continue."));
        }

        var step = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = camera,
            CameraAction = CameraAction.PresetSet,
            Preset = preset
        };
        return RunCamera(session, step, cancellationToken);
    }

    private static Task<McpToolResult> MoveCamera(ICueListSession session, JsonElement args, CancellationToken cancellationToken)
    {
        if (!TryGetCameraName(args, out var camera))
        {
            return Task.FromResult(McpToolResult.Failure("Pass camera, the camera name from list_cameras."));
        }

        if (!TryGetString(args, "action", out var actionText) || !TryParseMoveAction(actionText, out var action))
        {
            return Task.FromResult(McpToolResult.Failure(
                "Pass action: PanTilt, ZoomIn, ZoomOut, Home, Stop, or Absolute."));
        }

        var step = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = camera,
            CameraAction = action,
            PanSpeed = TryGetInt(args, "panSpeed", out var pan) ? pan : DefaultPanTiltSpeed,
            TiltSpeed = TryGetInt(args, "tiltSpeed", out var tilt) ? tilt : DefaultPanTiltSpeed,
            ZoomSpeed = TryGetInt(args, "zoomSpeed", out var zoom) ? zoom : 0
        };

        if (action == CameraAction.PanTilt)
        {
            if (!TryGetString(args, "direction", out var directionText) ||
                !TryParseDirection(directionText, out var direction))
            {
                return Task.FromResult(McpToolResult.Failure(
                    "Pass direction for PanTilt: Left, Right, Up, Down, UpLeft, UpRight, DownLeft, or DownRight."));
            }

            step.Direction = direction;
        }

        if (action is CameraAction.PanTilt or CameraAction.ZoomIn or CameraAction.ZoomOut)
        {
            if (!TryGetPositiveSeconds(args, out var seconds, out var secondsError))
            {
                return Task.FromResult(McpToolResult.Failure(secondsError));
            }

            step.Seconds = seconds;
        }

        if (action == CameraAction.Absolute)
        {
            if (!TryGetString(args, "panPosition", out var panPosition) ||
                !TryGetString(args, "tiltPosition", out var tiltPosition))
            {
                return Task.FromResult(McpToolResult.Failure(
                    "Absolute needs panPosition and tiltPosition as 4 hex digits, for example 0000."));
            }

            try
            {
                step.PanPositionHex = CameraProtocol.NormalizeHex(panPosition);
                step.TiltPositionHex = CameraProtocol.NormalizeHex(tiltPosition);
            }
            catch (InvalidOperationException ex)
            {
                return Task.FromResult(McpToolResult.Failure(ex.Message));
            }
        }

        return RunCamera(session, step, cancellationToken);
    }

    private static async Task<McpToolResult> RunCamera(
        ICueListSession session,
        ActionStep step,
        CancellationToken cancellationToken)
    {
        CameraCommandResult result;
        try
        {
            result = await session.RunCameraAsync(step, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return McpToolResult.Failure(ex.Message);
        }

        var structured = new JsonObject
        {
            ["sent"] = result.Ok,
            ["description"] = result.Description ?? CameraProtocol.Describe(step)
        };
        return result.Ok
            ? McpToolResult.Success(result.Message, structured)
            : McpToolResult.Failure(result.Message, structured);
    }

    private static JsonObject CameraJson(CameraView camera)
    {
        return new JsonObject
        {
            ["name"] = camera.Name,
            ["type"] = camera.Type,
            ["ip"] = camera.Ip,
            ["port"] = camera.Port,
            ["address"] = camera.Address is int address ? JsonValue.Create(address) : null,
            ["protocol"] = camera.Protocol,
            ["transport"] = camera.Transport,
            ["hasLogin"] = camera.HasLogin,
            ["hasAbsolute"] = camera.HasAbsolute
        };
    }

    private static JsonObject TypeJson(CameraTypeView type)
    {
        var actions = new JsonArray();
        foreach (var key in type.Actions)
        {
            actions.Add(key);
        }

        return new JsonObject
        {
            ["name"] = type.Name,
            ["protocol"] = type.Protocol,
            ["transport"] = type.Transport,
            ["defaultPort"] = type.DefaultPort,
            ["auth"] = type.Auth,
            ["builtIn"] = type.BuiltIn,
            ["overridesBuiltIn"] = type.OverridesBuiltIn,
            ["hasAbsolute"] = type.HasAbsolute,
            ["actions"] = actions
        };
    }

    private static bool TryGetCameraName(JsonElement args, out string name) =>
        TryGetString(args, "camera", out name);

    private static bool TryGetString(JsonElement args, string property, out string value)
    {
        value = string.Empty;
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty(property, out var element) ||
            element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var text = element.GetString();
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        value = text.Trim();
        return true;
    }

    private static bool TryGetBoolean(JsonElement args, string property, out bool value)
    {
        value = false;
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty(property, out var element) ||
            element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = element.GetBoolean();
        return true;
    }

    private static bool TryGetInt(JsonElement args, string property, out int value)
    {
        value = 0;
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty(property, out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            return false;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out value))
        {
            return false;
        }

        return true;
    }

    private static bool TryGetPreset(JsonElement args, out int preset, out string error)
    {
        preset = 0;
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty("preset", out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            error = "Pass preset, an integer from 0 to 254.";
            return false;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out preset))
        {
            error = "preset must be an integer.";
            return false;
        }

        if (preset is < CameraProtocol.PresetMinimum or > CameraProtocol.PresetMaximum)
        {
            error = "preset must be from 0 to 254.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryGetPositiveSeconds(JsonElement args, out double seconds, out string error)
    {
        seconds = 0;
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty("seconds", out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            error = "Pass seconds greater than 0 for a timed move (up to 600).";
            return false;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out seconds) ||
            double.IsNaN(seconds) || double.IsInfinity(seconds))
        {
            error = "seconds must be a number.";
            return false;
        }

        if (seconds <= 0 || seconds > MoveSecondsMaximum)
        {
            error = "seconds must be greater than 0 and at most 600.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryParseMoveAction(string text, out CameraAction action)
    {
        var key = Compact(text);
        if (key.Equals("pantilt", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("pan", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("tilt", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.PanTilt;
            return true;
        }

        if (key.Equals("zoomin", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("zoomtele", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.ZoomIn;
            return true;
        }

        if (key.Equals("zoomout", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("zoomwide", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.ZoomOut;
            return true;
        }

        if (key.Equals("home", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.Home;
            return true;
        }

        if (key.Equals("stop", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.Stop;
            return true;
        }

        if (key.Equals("absolute", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("position", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.Absolute;
            return true;
        }

        action = default;
        return false;
    }

    private static bool TryParseDirection(string text, out PanTiltDirection direction)
    {
        var key = Compact(text);
        if (Enum.TryParse(key, ignoreCase: true, out direction))
        {
            return true;
        }

        direction = default;
        return false;
    }

    private static string Compact(string text) =>
        text.Trim().Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("/", string.Empty, StringComparison.Ordinal);
}
