using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CueScript;

/// <summary>
/// Live cue-list, board, and camera operations. The WinForms app implements this
/// and marshals UI-touching calls onto the UI thread. Tools call it; they do not
/// touch the form themselves.
/// </summary>
public interface ICueListSession
{
    CueSessionSnapshot Snapshot();

    CueMoveResult MoveBy(int delta);

    CueMoveResult GoTo(double? order, int? index);

    CueRunResult RunCurrent();

    CueLoadResult Load(string? path, string? content);

    CueFlagResult SetAutoAdvance(bool enabled);

    BoardZonesResult ListBoardZones();

    BoardPressResult PressBoardZone(string name);

    CameraListResult ListCameras();

    CameraTypesResult ListCameraTypes();

    Task<CameraCommandResult> RunCameraAsync(ActionStep step, CancellationToken cancellationToken);

    CueEditResult NewScript(string? title, bool confirm);

    CueEditResult SetScriptTitle(string title);

    CueEditResult ClearScript(bool confirm);

    CueEditResult AddCue(string text, int? at, string? time, string? duration);

    CueEditResult UpdateCue(
        int? index,
        double? order,
        string? text,
        bool hasTime,
        string? time,
        bool hasDuration,
        string? duration);

    CueEditResult MoveCue(int from, int to);

    CueEditResult RemoveCue(int? index, double? order, bool confirm);

    CueEditResult AddStep(int? index, double? order, bool alt, ActionStep step);

    CueEditResult RemoveStep(int? index, double? order, bool alt, int stepIndex);

    CueScriptSnapshot GetScript();

    CueEditResult SaveScript(string path, bool confirm);

    CueRecordingResult KeepRecording();

    CueRecordingResult StopRecording();
}

public sealed class CueSessionSnapshot
{
    public required CueSessionStatus Status { get; init; }

    public required IReadOnlyList<CueSessionItem> Items { get; init; }

    public string CueListJson { get; init; } = "{}";
}

public sealed class CueSessionStatus
{
    public string? LoadedFile { get; init; }

    public string Title { get; init; } = "";

    public string Source { get; init; } = "";

    public int? CurrentIndex { get; init; }

    public int ItemCount { get; init; }

    public int LineCount { get; init; }

    public bool AutoAdvanceByTime { get; init; }

    public int DelaySeconds { get; init; }

    public bool ObsConnected { get; init; }

    public string ObsHost { get; init; } = "";

    public int ObsPort { get; init; }

    public int CamerasConfigured { get; init; }

    public bool MixerConfigured { get; init; }

    public bool CueListDirty { get; init; }

    public CueRecordingStatus Recording { get; init; } = new();
}

public sealed class CueRecordingStatus
{
    public bool Active { get; init; }

    public bool Warning { get; init; }

    public bool Held { get; init; }

    public bool CanStop { get; init; }

    public int? RemainingSeconds { get; init; }

    public int? OwnerIndex { get; init; }

    public string? OwnerText { get; init; }

    public static CueRecordingStatus FromWatch(RecordingLeaveSnapshot snap)
    {
        ArgumentNullException.ThrowIfNull(snap);
        var warning = snap.Phase == RecordingWatchPhase.Warning;
        int? remaining = warning ? (int)Math.Ceiling(snap.Remaining.TotalSeconds) : null;
        return new CueRecordingStatus
        {
            Active = snap.Phase != RecordingWatchPhase.Idle,
            Warning = warning,
            Held = snap.Held,
            CanStop = snap.CanStop && snap.Phase != RecordingWatchPhase.Idle,
            RemainingSeconds = remaining,
            OwnerIndex = snap.OwnerIndex,
            OwnerText = snap.OwnerText
        };
    }
}

public sealed class CueRecordingResult
{
    public bool Ok { get; init; }

    public string Message { get; init; } = "";

    public CueRecordingStatus Status { get; init; } = new();

    public static CueRecordingResult Success(string message, CueRecordingStatus status) =>
        new() { Ok = true, Message = message, Status = status };

    public static CueRecordingResult Fail(string message, CueRecordingStatus status) =>
        new() { Ok = false, Message = message, Status = status };
}

public sealed class CueSessionItem
{
    public int Index { get; init; }

    public string Kind { get; init; } = "item";

    public double? Order { get; init; }

    public string Text { get; init; } = "";

    public string? Time { get; init; }

    public string? Duration { get; init; }

    public bool HasSteps { get; init; }

    public bool HasAltSteps { get; init; }

    public bool IsCurrent { get; init; }

    public string Option { get; init; } = "Main";
}

public sealed class CueMoveResult
{
    public bool Ok { get; init; }

    public bool Moved { get; init; }

    public string Message { get; init; } = "";

    public CueSessionItem? Item { get; init; }

    public static CueMoveResult Success(string message, bool moved, CueSessionItem? item) =>
        new() { Ok = true, Message = message, Moved = moved, Item = item };

    public static CueMoveResult Fail(string message) => new() { Ok = false, Message = message };
}

public sealed class CueRunResult
{
    public bool Ok { get; init; }

    public bool Started { get; init; }

    public string Message { get; init; } = "";

    public string? Option { get; init; }

    public CueSessionItem? Item { get; init; }

    public static CueRunResult StartedNow(string message, string option, CueSessionItem? item) =>
        new() { Ok = true, Started = true, Message = message, Option = option, Item = item };

    public static CueRunResult NoSteps(string message, string option, CueSessionItem? item) =>
        new() { Ok = true, Started = false, Message = message, Option = option, Item = item };

    public static CueRunResult Fail(string message) => new() { Ok = false, Message = message };
}

public sealed class CueLoadResult
{
    public bool Ok { get; init; }

    public string Message { get; init; } = "";

    public string? Title { get; init; }

    public int ItemCount { get; init; }

    public static CueLoadResult Success(string message, string? title, int itemCount) =>
        new() { Ok = true, Message = message, Title = title, ItemCount = itemCount };

    public static CueLoadResult Fail(string message) => new() { Ok = false, Message = message };
}

public sealed class CueFlagResult
{
    public bool Ok { get; init; }

    public bool Enabled { get; init; }

    public string Message { get; init; } = "";
}

public sealed class BoardZonesResult
{
    public string? ImagePath { get; init; }

    public IReadOnlyList<BoardZoneView> Zones { get; init; } = Array.Empty<BoardZoneView>();
}

public sealed class BoardZoneView
{
    public string Name { get; init; } = "";

    public string? ScriptWord { get; init; }

    /// <summary>Position and size in 0..1, relative to the image.</summary>
    public BoardRect Rect { get; init; }
}

public sealed class BoardPressResult
{
    /// <summary>True when the zone's script was started.</summary>
    public bool Ok { get; init; }

    public string Message { get; init; } = "";

    public string? ZoneName { get; init; }

    public string? ScriptWord { get; init; }

    public static BoardPressResult Started(string zoneName, string scriptWord) => new()
    {
        Ok = true,
        Message = "Running " + scriptWord + " for zone " + zoneName + ".",
        ZoneName = zoneName,
        ScriptWord = scriptWord
    };

    public static BoardPressResult Fail(string message, string? zoneName = null, string? scriptWord = null) => new()
    {
        Ok = false,
        Message = message,
        ZoneName = zoneName,
        ScriptWord = scriptWord
    };
}

/// <summary>
/// Cue-list tools and the cuescript://cuelist resource. Replace this file when copying
/// the MCP protocol classes into another app.
/// </summary>
public static partial class CueScriptMcpTools
{
    public const string CueListUri = "cuescript://cuelist";

    public const string Instructions =
        "CueScript is showing a live cue list. next_item, previous_item, and go_to_item highlight a row the same way the arrow keys do and do not run steps immediately. Steps run after the highlight delay, or immediately when you call run_current_steps (the same as Enter). Moving the highlight with those tools, or with load_cue_list, ends a Delay that has endEarlyOnLeave set, and the steps after it run immediately. Auto-advance by time does the same when it moves the highlight. The cue list resource is cuescript://cuelist. Passwords, camera logins, the mixer IP, and the MCP token are not available. The image board is separate from the cue list: list_board_zones lists its zones by name, and press_board_zone runs one zone's script now, the same as clicking it in run mode. Cameras: list_cameras and list_camera_types describe the live Settings list and profiles without credentials. recall_camera_preset, save_camera_preset, and move_camera send the same commands as a Camera step (Test now). save_camera_preset overwrites that preset on the camera and requires confirm true. To build a cue list without pasting JSON, use new_script, add_cue, add_step, update_cue, move_cue, remove_cue, get_script, and save_script. new_script (when replacing cues or unsaved edits), clear_script, remove_cue, and overwriting a file with save_script require confirm true. Cue indexes are 0-based and do not include Begin or End. When a cue starts OBS recording and the highlight moves away, get_status.recording reports the leave warning; keep_recording cancels the auto-stop, and stop_recording sends OBS StopRecord now.";

    public static readonly string[] ToolNames =
    [
        "get_status",
        "list_items",
        "get_current_item",
        "next_item",
        "previous_item",
        "go_to_item",
        "run_current_steps",
        "load_cue_list",
        "set_auto_advance",
        "list_board_zones",
        "press_board_zone",
        "list_cameras",
        "list_camera_types",
        "recall_camera_preset",
        "save_camera_preset",
        "move_camera",
        "new_script",
        "set_script_title",
        "clear_script",
        "add_cue",
        "update_cue",
        "move_cue",
        "remove_cue",
        "add_step",
        "remove_step",
        "get_script",
        "save_script",
        "keep_recording",
        "stop_recording"
    ];

    private const string EmptySchema = """{"type":"object","properties":{},"additionalProperties":false}""";

    private const string PressSchema = """
        {
          "type": "object",
          "properties": {
            "name": { "type": "string", "description": "Zone name from list_board_zones. Matching ignores case." }
          },
          "required": ["name"],
          "additionalProperties": false
        }
        """;

    private const string GoToSchema = """
        {
          "type": "object",
          "properties": {
            "order": { "type": "number", "description": "Order number from the cue list file." },
            "index": { "type": "integer", "minimum": 0, "description": "0-based index in the on-screen list. Begin is 0 when it is shown." }
          },
          "additionalProperties": false
        }
        """;

    private const string LoadSchema = """
        {
          "type": "object",
          "properties": {
            "path": { "type": "string", "description": "Path to a .json or .txt cue list on this computer." },
            "content": { "type": "string", "description": "Cue list JSON, or plain text with one cue per line." }
          },
          "additionalProperties": false
        }
        """;

    private const string AutoSchema = """
        {
          "type": "object",
          "properties": {
            "enabled": { "type": "boolean", "description": "True highlights a cue when its clock time arrives. Duration does not advance the list." }
          },
          "required": ["enabled"],
          "additionalProperties": false
        }
        """;

    public static McpToolRegistry CreateRegistry(ICueListSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var registry = new McpToolRegistry();
        registry.Register(
            "get_status",
            "Read the live cue list: title, source, loaded file, current index, cue count, on-screen row count, delay, auto-advance, and whether OBS is connected. Also reports how many cameras are configured, whether a mixer IP is set, and whether a cue-started OBS recording is active or in the leave-warning countdown. Does not include passwords, the MCP token, camera logins, or the mixer IP.",
            EmptySchema,
            (_, _) => Task.FromResult(GetStatus(session)));
        registry.Register(
            "list_items",
            "List every on-screen row, including Begin and End. Each row has a 0-based index, the file order when the row is a cue, text, time, duration, and whether Main or Alt steps will run. Index 0 is Begin when bookends are shown.",
            EmptySchema,
            (_, _) => Task.FromResult(ListItems(session)));
        registry.Register(
            "get_current_item",
            "Return the highlighted row. Highlighting does not run steps by itself. Steps run after the highlight delay, or immediately if you call run_current_steps.",
            EmptySchema,
            (_, _) => Task.FromResult(GetCurrent(session)));
        registry.Register(
            "next_item",
            "Highlight the next row, the same as the Down arrow. Lands on Main. Does not run steps immediately. Moving the highlight ends a Delay that has endEarlyOnLeave set, and the steps after it run immediately.",
            EmptySchema,
            (_, _) => Task.FromResult(Move(session, 1)));
        registry.Register(
            "previous_item",
            "Highlight the previous row, the same as the Up arrow. Lands on Main. Does not run steps immediately. Moving the highlight ends a Delay that has endEarlyOnLeave set, and the steps after it run immediately.",
            EmptySchema,
            (_, _) => Task.FromResult(Move(session, -1)));
        registry.Register(
            "go_to_item",
            "Highlight one row, the same as clicking it. Pass order (the cue's order number from the file) or index (0-based position in the on-screen list, where Begin is 0). Pass one of them, not both. Lands on Main and does not run steps immediately. Moving the highlight ends a Delay that has endEarlyOnLeave set, and the steps after it run immediately.",
            GoToSchema,
            (args, _) => Task.FromResult(GoTo(session, args)));
        registry.Register(
            "run_current_steps",
            "Run the highlighted row's steps now, the same as pressing Enter. Uses whichever of Main or Alt is selected. If the row has no steps, it is marked visited and nothing is launched.",
            EmptySchema,
            (_, _) => Task.FromResult(RunCurrent(session)));
        registry.Register(
            "load_cue_list",
            "Replace the cue list from a file path, or from inline JSON or plain text (one cue per line). Clears visited state and the highlight, which ends a Delay that has endEarlyOnLeave set. Does not run steps.",
            LoadSchema,
            (args, _) => Task.FromResult(Load(session, args)));
        registry.Register(
            "set_auto_advance",
            "Turn auto-advance by time on or off. When on, the latest cue whose clock time has arrived is highlighted. Moving away stays until the next cue's time. When that move happens, a Delay with endEarlyOnLeave ends and the steps after it run immediately. Duration does not advance the list.",
            AutoSchema,
            (args, _) => Task.FromResult(SetAutoAdvance(session, args)));
        registry.Register(
            "list_board_zones",
            "List the zones on the image board: name, the script each zone runs (a trigger word, Begin, or End), and its position as a 0 to 1 rectangle relative to the image. Does not run anything.",
            EmptySchema,
            (_, _) => Task.FromResult(ListBoardZones(session)));
        registry.Register(
            "press_board_zone",
            "Run the script assigned to one image board zone now, the same as clicking the zone in run mode. Pass the zone's name. Does not move the cue list highlight.",
            PressSchema,
            (args, _) => Task.FromResult(PressBoardZone(session, args)));
        RegisterCameraTools(registry, session);
        RegisterScriptTools(registry, session);
        registry.Register(
            "keep_recording",
            "Cancel the auto-stop countdown after leaving a cue that started an OBS recording. The recording keeps running while you move to other cues. Returning to the recording cue and leaving again starts a new countdown. No-op with an error if no recording is tracked.",
            EmptySchema,
            (_, _) => Task.FromResult(KeepRecording(session)));
        registry.Register(
            "stop_recording",
            "Stop the OBS recording that a cue started, the same as the on-screen Stop now control or an OBS StopRecord step. Works during the leave warning or while the recording is still held. No-op with an error if CueScript is not tracking a stoppable recording.",
            EmptySchema,
            (_, _) => Task.FromResult(StopRecording(session)));
        return registry;
    }

    private static McpToolResult ListBoardZones(ICueListSession session)
    {
        var board = session.ListBoardZones();
        var text = new StringBuilder();
        text.Append(board.Zones.Count).Append(board.Zones.Count == 1 ? " zone" : " zones").Append(" on the image board.");
        var zones = new JsonArray();
        foreach (var zone in board.Zones)
        {
            text.Append("\n- ").Append(zone.Name)
                .Append(" (script: ").Append(zone.ScriptWord ?? "none").Append(')')
                .Append(" at ").Append(FormatRect(zone.Rect)).Append('.');
            zones.Add(new JsonObject
            {
                ["name"] = zone.Name,
                ["scriptWord"] = zone.ScriptWord,
                ["rect"] = new JsonObject
                {
                    ["x"] = zone.Rect.X,
                    ["y"] = zone.Rect.Y,
                    ["width"] = zone.Rect.Width,
                    ["height"] = zone.Rect.Height
                }
            });
        }

        return McpToolResult.Success(text.ToString(), new JsonObject
        {
            ["imagePath"] = board.ImagePath,
            ["zones"] = zones
        });
    }

    private static McpToolResult PressBoardZone(ICueListSession session, JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty("name", out var nameElement) ||
            nameElement.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(nameElement.GetString()))
        {
            return McpToolResult.Failure("Pass name, the zone name from list_board_zones.");
        }

        var result = session.PressBoardZone(nameElement.GetString()!);
        var structured = new JsonObject
        {
            ["started"] = result.Ok,
            ["zone"] = result.ZoneName,
            ["scriptWord"] = result.ScriptWord
        };
        return result.Ok
            ? McpToolResult.Success(result.Message, structured)
            : McpToolResult.Failure(result.Message, structured);
    }

    private static string FormatRect(BoardRect rect) =>
        FormattableString.Invariant($"x {rect.X:0.000}, y {rect.Y:0.000}, width {rect.Width:0.000}, height {rect.Height:0.000}");

    private static McpToolResult GetStatus(ICueListSession session)
    {
        var snapshot = session.Snapshot();
        var current = snapshot.Items.FirstOrDefault(item => item.IsCurrent);
        return McpToolResult.Success(DescribeStatus(snapshot.Status, current), StatusJson(snapshot.Status, current));
    }

    private static McpToolResult KeepRecording(ICueListSession session)
    {
        var result = session.KeepRecording();
        var structured = RecordingJson(result.Status);
        return result.Ok
            ? McpToolResult.Success(result.Message, structured)
            : McpToolResult.Failure(result.Message, structured);
    }

    private static McpToolResult StopRecording(ICueListSession session)
    {
        var result = session.StopRecording();
        var structured = RecordingJson(result.Status);
        return result.Ok
            ? McpToolResult.Success(result.Message, structured)
            : McpToolResult.Failure(result.Message, structured);
    }

    private static McpToolResult ListItems(ICueListSession session)
    {
        var items = session.Snapshot().Items;
        var text = new StringBuilder();
        text.Append(items.Count).Append(items.Count == 1 ? " row." : " rows.");
        foreach (var item in items)
        {
            text.Append('\n');
            text.Append(item.Index);
            text.Append(item.IsCurrent ? " * " : "   ");
            text.Append(item.Kind);
            if (item.Order is double order)
            {
                text.Append(" order ").Append(order.ToString(CultureInfo.InvariantCulture));
            }

            text.Append(' ').Append(item.Text);
            if (!string.IsNullOrEmpty(item.Time))
            {
                text.Append(" time ").Append(item.Time);
            }

            if (!string.IsNullOrEmpty(item.Duration))
            {
                text.Append(" duration ").Append(item.Duration);
            }

            if (item.HasSteps)
            {
                text.Append(" [steps]");
            }

            if (item.HasAltSteps)
            {
                text.Append(" [alt]");
            }
        }

        var array = new JsonArray();
        foreach (var item in items)
        {
            array.Add(ItemJson(item));
        }

        return McpToolResult.Success(text.ToString(), new JsonObject { ["items"] = array });
    }

    private static McpToolResult GetCurrent(ICueListSession session)
    {
        var current = session.Snapshot().Items.FirstOrDefault(item => item.IsCurrent);
        if (current is null)
        {
            return McpToolResult.Success("No cue is highlighted.", new JsonObject { ["item"] = null });
        }

        return McpToolResult.Success(
            "Highlighted " + current.Text + " (index " + current.Index + ", " + current.Option + ").",
            new JsonObject { ["item"] = ItemJson(current) });
    }

    private static McpToolResult Move(ICueListSession session, int delta)
    {
        var result = session.MoveBy(delta);
        return FromMove(result);
    }

    private static McpToolResult GoTo(ICueListSession session, JsonElement args)
    {
        var hasOrder = false;
        var hasIndex = false;
        double order = 0;
        var index = 0;
        if (args.ValueKind == JsonValueKind.Object)
        {
            if (args.TryGetProperty("order", out var orderElement) && orderElement.ValueKind != JsonValueKind.Null)
            {
                if (orderElement.ValueKind != JsonValueKind.Number || !orderElement.TryGetDouble(out order))
                {
                    return McpToolResult.Failure("order must be a number.");
                }

                hasOrder = true;
            }

            if (args.TryGetProperty("index", out var indexElement) && indexElement.ValueKind != JsonValueKind.Null)
            {
                if (indexElement.ValueKind != JsonValueKind.Number || !indexElement.TryGetInt32(out index))
                {
                    return McpToolResult.Failure("index must be an integer.");
                }

                hasIndex = true;
            }
        }

        if (hasOrder && hasIndex)
        {
            return McpToolResult.Failure("Pass order or index, not both.");
        }

        if (!hasOrder && !hasIndex)
        {
            return McpToolResult.Failure("Pass order (the cue's order number) or index (0-based, Begin is 0).");
        }

        return FromMove(session.GoTo(hasOrder ? order : null, hasIndex ? index : null));
    }

    private static McpToolResult RunCurrent(ICueListSession session)
    {
        var result = session.RunCurrent();
        var structured = new JsonObject
        {
            ["started"] = result.Started,
            ["option"] = result.Option,
            ["item"] = result.Item is null ? null : ItemJson(result.Item)
        };
        return result.Ok
            ? McpToolResult.Success(result.Message, structured)
            : McpToolResult.Failure(result.Message, structured);
    }

    private static McpToolResult Load(ICueListSession session, JsonElement args)
    {
        string? path = null;
        string? content = null;
        var hasPathProperty = false;
        var hasContentProperty = false;
        if (args.ValueKind == JsonValueKind.Object)
        {
            if (args.TryGetProperty("path", out var pathElement) && pathElement.ValueKind != JsonValueKind.Null)
            {
                if (pathElement.ValueKind != JsonValueKind.String)
                {
                    return McpToolResult.Failure("path must be a string.");
                }

                path = pathElement.GetString();
                hasPathProperty = true;
            }

            if (args.TryGetProperty("content", out var contentElement) && contentElement.ValueKind != JsonValueKind.Null)
            {
                if (contentElement.ValueKind != JsonValueKind.String)
                {
                    return McpToolResult.Failure("content must be a string.");
                }

                content = contentElement.GetString();
                hasContentProperty = true;
            }
        }

        var hasPath = hasPathProperty && !string.IsNullOrWhiteSpace(path);
        var hasContent = hasContentProperty && content is not null;
        if (hasPath && hasContent)
        {
            return McpToolResult.Failure("Pass a file path or inline content, not both.");
        }

        if (!hasPath && !hasContent)
        {
            return McpToolResult.Failure("Pass path (a cue list file) or content (JSON or plain text).");
        }

        var result = session.Load(hasPath ? path : null, hasContent ? content : null);
        var structured = new JsonObject
        {
            ["title"] = result.Title,
            ["itemCount"] = result.ItemCount
        };
        return result.Ok
            ? McpToolResult.Success(result.Message, structured)
            : McpToolResult.Failure(result.Message, structured);
    }

    private static McpToolResult SetAutoAdvance(ICueListSession session, JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty("enabled", out var enabled) ||
            enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return McpToolResult.Failure("enabled must be true or false.");
        }

        var result = session.SetAutoAdvance(enabled.GetBoolean());
        var structured = new JsonObject { ["enabled"] = result.Enabled };
        return result.Ok
            ? McpToolResult.Success(result.Message, structured)
            : McpToolResult.Failure(result.Message, structured);
    }

    private static McpToolResult FromMove(CueMoveResult result)
    {
        var structured = new JsonObject
        {
            ["moved"] = result.Moved,
            ["item"] = result.Item is null ? null : ItemJson(result.Item)
        };
        return result.Ok
            ? McpToolResult.Success(result.Message, structured)
            : McpToolResult.Failure(result.Message, structured);
    }

    private static string DescribeStatus(CueSessionStatus status, CueSessionItem? current)
    {
        var where = current is null
            ? "nothing highlighted"
            : "highlighted index " + current.Index + " (" + current.Text + ")";
        var file = string.IsNullOrWhiteSpace(status.LoadedFile) ? "no file" : status.LoadedFile;
        var obs = status.ObsConnected
            ? "OBS connected (" + status.ObsHost + ":" + status.ObsPort + ")"
            : "OBS not connected (" + status.ObsHost + ":" + status.ObsPort + ")";
        var cameras = status.CamerasConfigured == 1
            ? "1 camera configured"
            : status.CamerasConfigured + " cameras configured";
        var mixer = status.MixerConfigured ? "mixer IP is set" : "mixer IP is blank";
        var advance = status.AutoAdvanceByTime ? "on" : "off";
        var recording = DescribeRecording(status.Recording ?? new CueRecordingStatus());
        return status.Title + ": " + status.ItemCount + " cues, " + status.LineCount + " rows, " + where
               + ". Source: " + status.Source + ". File: " + file + ". Auto-advance " + advance
               + ". Delay " + status.DelaySeconds + "s. " + obs + ". " + cameras + ". " + mixer
               + ". " + recording + ". Cameras and the mixer are not kept connected.";
    }

    private static string DescribeRecording(CueRecordingStatus recording)
    {
        if (!recording.Active)
        {
            return "no cue-started recording";
        }

        var item = string.IsNullOrWhiteSpace(recording.OwnerText) ? "a cue" : "“" + recording.OwnerText + "”";
        if (recording.Warning)
        {
            var seconds = recording.RemainingSeconds ?? 0;
            return "recording from " + item + " will auto-stop in " + seconds + "s";
        }

        return recording.Held
            ? "keeping the recording from " + item
            : "recording from " + item + " is active";
    }

    private static JsonObject StatusJson(CueSessionStatus status, CueSessionItem? current)
    {
        return new JsonObject
        {
            ["loadedFile"] = status.LoadedFile,
            ["title"] = status.Title,
            ["source"] = status.Source,
            ["currentIndex"] = status.CurrentIndex is int index ? JsonValue.Create(index) : null,
            ["currentText"] = current?.Text,
            ["currentOption"] = current?.Option,
            ["itemCount"] = status.ItemCount,
            ["lineCount"] = status.LineCount,
            ["autoAdvanceByTime"] = status.AutoAdvanceByTime,
            ["delaySeconds"] = status.DelaySeconds,
            ["obs"] = new JsonObject
            {
                ["connected"] = status.ObsConnected,
                ["host"] = status.ObsHost,
                ["port"] = status.ObsPort
            },
            ["camerasConfigured"] = status.CamerasConfigured,
            ["mixerConfigured"] = status.MixerConfigured,
            ["dirty"] = status.CueListDirty,
            ["recording"] = RecordingJson(status.Recording ?? new CueRecordingStatus())
        };
    }

    private static JsonObject RecordingJson(CueRecordingStatus recording)
    {
        return new JsonObject
        {
            ["active"] = recording.Active,
            ["warning"] = recording.Warning,
            ["held"] = recording.Held,
            ["canStop"] = recording.CanStop,
            ["remainingSeconds"] = recording.RemainingSeconds is int seconds
                ? JsonValue.Create(seconds)
                : null,
            ["ownerIndex"] = recording.OwnerIndex is int index ? JsonValue.Create(index) : null,
            ["ownerText"] = recording.OwnerText
        };
    }

    private static JsonObject ItemJson(CueSessionItem item)
    {
        return new JsonObject
        {
            ["index"] = item.Index,
            ["kind"] = item.Kind,
            ["order"] = item.Order is double order ? JsonValue.Create(order) : null,
            ["text"] = item.Text,
            ["time"] = item.Time,
            ["duration"] = item.Duration,
            ["hasSteps"] = item.HasSteps,
            ["hasAltSteps"] = item.HasAltSteps,
            ["isCurrent"] = item.IsCurrent,
            ["option"] = item.Option
        };
    }
}

public sealed class CueListResourceProvider : IMcpResourceProvider
{
    private readonly ICueListSession _session;

    public CueListResourceProvider(ICueListSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public IReadOnlyList<McpResourceDefinition> ListResources() =>
    [
        new McpResourceDefinition(
            CueScriptMcpTools.CueListUri,
            "Cue list",
            "The cue list currently loaded in CueScript, as JSON. Begin and End are not included. Inline script text and Open-step arguments are omitted. Passwords are not included.",
            "application/json")
    ];

    public Task<McpResourceReadResult> ReadAsync(string uri, CancellationToken cancellationToken)
    {
        if (!string.Equals(uri, CueScriptMcpTools.CueListUri, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(McpResourceReadResult.NotFound());
        }

        var json = _session.Snapshot().CueListJson;
        return Task.FromResult(McpResourceReadResult.Ok(new McpResourceContents
        {
            Uri = CueScriptMcpTools.CueListUri,
            MimeType = "application/json",
            Text = string.IsNullOrWhiteSpace(json) ? CueListResourceWriter.Write(null) : json
        }));
    }
}

/// <summary>Cue-list JSON for resources/read. Omits inline script text and Open arguments.</summary>
public static class CueListResourceWriter
{
    public static string Write(CueList? list)
    {
        var items = new JsonArray();
        if (list is not null)
        {
            foreach (var item in list.Items)
            {
                items.Add(WriteItem(item));
            }
        }

        var root = new JsonObject
        {
            ["title"] = list?.Title ?? "Cue list",
            ["source"] = list?.Source ?? "",
            ["items"] = items
        };
        return root.ToJsonString();
    }

    private static JsonObject WriteItem(CueItem item)
    {
        var obj = new JsonObject
        {
            ["order"] = item.Order,
            ["text"] = item.Text,
            ["time"] = item.Time,
            ["duration"] = item.Duration,
            ["hasSteps"] = item.Steps is { Count: > 0 },
            ["hasAltSteps"] = item.AltSteps is { Count: > 0 }
        };
        if (item.Steps is { Count: > 0 })
        {
            obj["steps"] = WriteSteps(item.Steps);
        }

        if (item.AltSteps is { Count: > 0 })
        {
            obj["altSteps"] = WriteSteps(item.AltSteps);
        }

        return obj;
    }

    private static JsonArray WriteSteps(IReadOnlyList<ActionStep> steps)
    {
        var array = new JsonArray();
        foreach (var step in steps)
        {
            array.Add(WriteStep(step));
        }

        return array;
    }

    private static JsonObject WriteStep(ActionStep step)
    {
        var obj = new JsonObject { ["type"] = step.Type.ToString() };
        if (step.Type == ActionStepType.Obs && step.ObsAction != ObsActionType.None)
        {
            obj["obsAction"] = step.ObsAction.ToString();
        }

        AddText(obj, "obsScene", step.ObsScene);
        AddText(obj, "obsSource", step.ObsSource);
        AddText(obj, "path", step.Path);
        if (step.Type == ActionStepType.Delay)
        {
            obj["seconds"] = step.Seconds;
            if (step.EndEarlyOnLeave)
            {
                obj["endEarlyOnLeave"] = true;
            }
        }

        AddText(obj, "scriptPath", step.ScriptPath);
        AddText(obj, "camera", step.CameraName);
        if (step.CameraNames is { Count: > 0 })
        {
            var names = new JsonArray();
            foreach (var name in step.CameraNames)
            {
                names.Add(name);
            }

            obj["cameras"] = names;
        }

        if (step.Type == ActionStepType.Camera)
        {
            obj["cameraAction"] = step.CameraAction.ToString();
            obj["preset"] = step.Preset;
        }

        if (step.Type == ActionStepType.Mixer)
        {
            obj["mixerAction"] = step.MixerAction.ToString();
            obj["mixerChannel"] = step.MixerChannel;
            obj["mixerLevel"] = step.MixerLevel;
            obj["mixerMuteGroup"] = step.MixerMuteGroup;
            AddText(obj, "mixerShow", step.MixerShow);
            AddText(obj, "mixerSnapshot", step.MixerSnapshot);
        }

        AddText(obj, "note", step.Note);
        return obj;
    }

    private static void AddText(JsonObject obj, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            obj[name] = value;
        }
    }
}
