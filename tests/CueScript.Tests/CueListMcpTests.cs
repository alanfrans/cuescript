using System.Text.Json.Nodes;

namespace CueScript.Tests;

public class CueListMcpTests
{
    private readonly FakeCueSession _session = new();
    private readonly McpServer _server;

    public CueListMcpTests()
    {
        _server = new McpServer(
            CueScriptMcpTools.CreateRegistry(_session),
            new CueListResourceProvider(_session),
            instructions: CueScriptMcpTools.Instructions);
    }

    [Fact]
    public async Task Tools_list_has_a_description_and_object_schema_for_every_cue_tool()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""");
        var tools = response["result"]!["tools"]!.AsArray();
        var names = tools.Select(tool => tool!["name"]!.GetValue<string>()).ToArray();
        Assert.Equal(CueScriptMcpTools.ToolNames, names);
        foreach (var tool in tools)
        {
            Assert.False(string.IsNullOrWhiteSpace(tool!["description"]!.GetValue<string>()));
            Assert.Equal("object", tool["inputSchema"]!["type"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task Next_and_previous_move_by_one_and_do_not_claim_to_run_steps()
    {
        var next = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"next_item","arguments":{}}}""");
        var previous = await Call("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"previous_item"}}""");
        Assert.Equal(new[] { "move:1", "move:-1" }, _session.Calls);
        Assert.True(next["result"]!["structuredContent"]!["moved"]!.GetValue<bool>());
        Assert.Contains("Highlighted", next["result"]!["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null(previous["result"]!["isError"]);
    }

    [Fact]
    public async Task Go_to_requires_exactly_one_of_order_or_index()
    {
        var neither = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"go_to_item","arguments":{}}}""");
        var both = await Call("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"go_to_item","arguments":{"order":1,"index":1}}}""");
        Assert.True(neither["result"]!["isError"]!.GetValue<bool>());
        Assert.True(both["result"]!["isError"]!.GetValue<bool>());
        Assert.Empty(_session.Calls);

        var byIndex = await Call("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"go_to_item","arguments":{"index":1}}}""");
        Assert.Equal("goto:index:1", Assert.Single(_session.Calls));
        Assert.Null(byIndex["result"]!["isError"]);
        Assert.Equal("Welcome", byIndex["result"]!["structuredContent"]!["item"]!["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task Run_current_steps_dispatches_and_auto_advance_requires_a_boolean()
    {
        var run = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"run_current_steps"}}""");
        Assert.Equal("run", Assert.Single(_session.Calls));
        Assert.True(run["result"]!["structuredContent"]!["started"]!.GetValue<bool>());

        var bad = await Call("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"set_auto_advance","arguments":{}}}""");
        Assert.True(bad["result"]!["isError"]!.GetValue<bool>());

        var off = await Call("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"set_auto_advance","arguments":{"enabled":false}}}""");
        Assert.Contains("auto:False", _session.Calls);
        Assert.False(off["result"]!["structuredContent"]!["enabled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Load_rejects_both_sources_and_accepts_content()
    {
        var both = await Call("""
            {"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"load_cue_list","arguments":{"path":"a.json","content":"[]"}}}
            """);
        Assert.True(both["result"]!["isError"]!.GetValue<bool>());
        Assert.Empty(_session.Calls);

        var loaded = await Call("""
            {"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"load_cue_list","arguments":{"content":"Welcome"}}}
            """);
        Assert.Equal("load:content", _session.Calls[0]);
        Assert.Equal(1, loaded["result"]!["structuredContent"]!["itemCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task Get_status_does_not_include_secrets()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"get_status"}}""");
        var raw = response.ToJsonString();
        Assert.DoesNotContain("password", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", raw, StringComparison.OrdinalIgnoreCase);
        var status = response["result"]!["structuredContent"]!;
        Assert.Equal("Show", status["title"]!.GetValue<string>());
        Assert.Equal(1, status["currentIndex"]!.GetValue<int>());
        Assert.False(status["obs"]!["connected"]!.GetValue<bool>());
        Assert.Equal("localhost", status["obs"]!["host"]!.GetValue<string>());
        Assert.False(status["mixerConfigured"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Resources_list_and_read_the_cue_list()
    {
        var list = await Call("""{"jsonrpc":"2.0","id":1,"method":"resources/list"}""");
        Assert.Equal(CueScriptMcpTools.CueListUri, list["result"]!["resources"]![0]!["uri"]!.GetValue<string>());

        var read = await Call("""
            {"jsonrpc":"2.0","id":2,"method":"resources/read","params":{"uri":"cuescript://cuelist"}}
            """);
        var text = read["result"]!["contents"]![0]!["text"]!.GetValue<string>();
        Assert.Contains("Welcome", text, StringComparison.Ordinal);
        Assert.Equal("application/json", read["result"]!["contents"]![0]!["mimeType"]!.GetValue<string>());

        var missing = await Call("""
            {"jsonrpc":"2.0","id":3,"method":"resources/read","params":{"uri":"cuescript://missing"}}
            """);
        Assert.Equal(McpErrorCodes.ResourceNotFound, missing["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public void Cue_list_resource_omits_inline_commands_and_open_arguments()
    {
        var list = CueListParser.Parse("""
            {
              "title": "Show",
              "items": [
                {
                  "order": 1,
                  "text": "Welcome",
                  "time": "19:00",
                  "steps": [
                    { "type": "PowerShell", "command": "secret-inline", "scriptPath": "scripts/a.ps1" },
                    { "type": "Open", "path": "C:\\\\show\\\\a.bat", "arguments": "password=hunter2" }
                  ]
                }
              ]
            }
            """, "memory");
        var json = CueListResourceWriter.Write(list);
        Assert.Contains("Welcome", json, StringComparison.Ordinal);
        Assert.Contains("scripts/a.ps1", json, StringComparison.Ordinal);
        Assert.Contains("a.bat", json, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-inline", json, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"command\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"arguments\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<JsonObject> Call(string json)
    {
        var result = await _server.HandleMessageAsync(json);
        Assert.False(string.IsNullOrWhiteSpace(result.Json));
        return JsonNode.Parse(result.Json!)!.AsObject();
    }

    [Fact]
    public async Task List_board_zones_returns_names_scripts_and_normalized_rects()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"list_board_zones","arguments":{}}}""");
        Assert.Equal("board:list", Assert.Single(_session.Calls));
        Assert.Null(response["result"]!["isError"]);
        var zones = response["result"]!["structuredContent"]!["zones"]!.AsArray();
        Assert.Equal(2, zones.Count);
        Assert.Equal("Welcome", zones[0]!["name"]!.GetValue<string>());
        Assert.Equal("Welcome", zones[0]!["scriptWord"]!.GetValue<string>());
        Assert.Null(zones[1]!["scriptWord"]);
        Assert.Equal(0.3, zones[0]!["rect"]!["width"]!.GetValue<double>(), precision: 6);
        Assert.Contains("Welcome (script: Welcome)", response["result"]!["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Press_board_zone_needs_a_name_and_reports_unknown_zones_as_errors()
    {
        var missing = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"press_board_zone","arguments":{}}}""");
        Assert.True(missing["result"]!["isError"]!.GetValue<bool>());
        Assert.Empty(_session.Calls);

        var unknown = await Call("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"press_board_zone","arguments":{"name":"Nope"}}}""");
        Assert.True(unknown["result"]!["isError"]!.GetValue<bool>());
        Assert.Equal("board:press:Nope", Assert.Single(_session.Calls));
    }

    [Fact]
    public async Task Press_board_zone_starts_the_named_zone_and_ignores_case()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"press_board_zone","arguments":{"name":"welcome"}}}""");
        Assert.Equal("board:press:welcome", Assert.Single(_session.Calls));
        Assert.Null(response["result"]!["isError"]);
        Assert.True(response["result"]!["structuredContent"]!["started"]!.GetValue<bool>());
        Assert.Equal("Welcome", response["result"]!["structuredContent"]!["zone"]!.GetValue<string>());
    }

    [Fact]
    public async Task List_cameras_omits_logins_and_does_not_include_a_password_field()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"list_cameras","arguments":{}}}""");
        Assert.Equal("cameras:list", Assert.Single(_session.Calls));
        var raw = response.ToJsonString();
        Assert.DoesNotContain("password", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"user\"", raw, StringComparison.OrdinalIgnoreCase);
        var cameras = response["result"]!["structuredContent"]!["cameras"]!.AsArray();
        Assert.Equal(2, cameras.Count);
        Assert.Equal("Wide", cameras[0]!["name"]!.GetValue<string>());
        Assert.True(cameras[0]!["hasLogin"]!.GetValue<bool>());
        Assert.Equal("192.0.2.10", cameras[0]!["ip"]!.GetValue<string>());
        Assert.Equal("visca", cameras[1]!["protocol"]!.GetValue<string>());
        Assert.Equal("udp-sony", cameras[1]!["transport"]!.GetValue<string>());
        Assert.Equal(1, cameras[1]!["address"]!.GetValue<int>());
    }

    [Fact]
    public async Task List_camera_types_returns_profiles_without_command_templates()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"list_camera_types","arguments":{}}}""");
        Assert.Equal("cameras:types", Assert.Single(_session.Calls));
        var raw = response.ToJsonString();
        Assert.DoesNotContain("password", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("{user}", raw, StringComparison.Ordinal);
        var types = response["result"]!["structuredContent"]!["types"]!.AsArray();
        Assert.Equal("Fomaku", types[0]!["name"]!.GetValue<string>());
        Assert.Equal("none", types[0]!["auth"]!.GetValue<string>());
        Assert.Contains("presetRecall", types[0]!["actions"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.True(types[1]!["hasAbsolute"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Recall_camera_preset_requires_camera_and_preset_then_sends_preset_call()
    {
        var missing = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"recall_camera_preset","arguments":{}}}""");
        Assert.True(missing["result"]!["isError"]!.GetValue<bool>());
        Assert.Empty(_session.Calls);

        var badPreset = await Call("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"recall_camera_preset","arguments":{"camera":"Wide","preset":300}}}""");
        Assert.True(badPreset["result"]!["isError"]!.GetValue<bool>());
        Assert.Empty(_session.Calls);

        var ok = await Call("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"recall_camera_preset","arguments":{"camera":"Wide","preset":2}}}""");
        Assert.Null(ok["result"]!["isError"]);
        Assert.Equal("camera:PresetCall:Wide:2", Assert.Single(_session.Calls));
        Assert.True(ok["result"]!["structuredContent"]!["sent"]!.GetValue<bool>());
        Assert.Equal(CameraAction.PresetCall, _session.LastCameraStep!.CameraAction);
        Assert.Equal(2, _session.LastCameraStep.Preset);
        Assert.DoesNotContain("password", ok.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Save_camera_preset_requires_confirm_true_and_does_not_send_without_it()
    {
        var noConfirm = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"save_camera_preset","arguments":{"camera":"Wide","preset":1}}}""");
        Assert.True(noConfirm["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("confirm", noConfirm["result"]!["content"]![0]!["text"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_session.Calls);

        var denied = await Call("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"save_camera_preset","arguments":{"camera":"Wide","preset":1,"confirm":false}}}""");
        Assert.True(denied["result"]!["isError"]!.GetValue<bool>());
        Assert.Empty(_session.Calls);

        var ok = await Call("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"save_camera_preset","arguments":{"camera":"Wide","preset":1,"confirm":true}}}""");
        Assert.Null(ok["result"]!["isError"]);
        Assert.Equal("camera:PresetSet:Wide:1", Assert.Single(_session.Calls));
        Assert.Equal(CameraAction.PresetSet, _session.LastCameraStep!.CameraAction);
    }

    [Fact]
    public async Task Move_camera_validates_action_direction_and_seconds_then_sends_a_camera_step()
    {
        var noAction = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"move_camera","arguments":{"camera":"Wide"}}}""");
        Assert.True(noAction["result"]!["isError"]!.GetValue<bool>());
        Assert.Empty(_session.Calls);

        var panNoDirection = await Call("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"move_camera","arguments":{"camera":"Wide","action":"PanTilt","seconds":1}}}""");
        Assert.True(panNoDirection["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("direction", panNoDirection["result"]!["content"]![0]!["text"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_session.Calls);

        var panNoSeconds = await Call("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"move_camera","arguments":{"camera":"Wide","action":"PanTilt","direction":"Left"}}}""");
        Assert.True(panNoSeconds["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("seconds", panNoSeconds["result"]!["content"]![0]!["text"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_session.Calls);

        var pan = await Call("""{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"move_camera","arguments":{"camera":"Wide","action":"pan","direction":"up-left","seconds":1.5,"panSpeed":8}}}""");
        Assert.Null(pan["result"]!["isError"]);
        Assert.Equal(CameraAction.PanTilt, _session.LastCameraStep!.CameraAction);
        Assert.Equal(PanTiltDirection.UpLeft, _session.LastCameraStep.Direction);
        Assert.Equal(1.5, _session.LastCameraStep.Seconds);
        Assert.Equal(8, _session.LastCameraStep.PanSpeed);
        Assert.Equal(5, _session.LastCameraStep.TiltSpeed);

        var home = await Call("""{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"move_camera","arguments":{"camera":"Wide","action":"Home"}}}""");
        Assert.Null(home["result"]!["isError"]);
        Assert.Equal(CameraAction.Home, _session.LastCameraStep.CameraAction);

        var unknown = await Call("""{"jsonrpc":"2.0","id":6,"method":"tools/call","params":{"name":"move_camera","arguments":{"camera":"Missing","action":"Stop"}}}""");
        Assert.True(unknown["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("not in Settings", unknown["result"]!["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stdio_bridge_initialize_lists_tools_and_reports_unknown_tool_errors()
    {
        using var host = McpLoopbackHost.StartOnFreePort(
            new McpServer(
                CueScriptMcpTools.CreateRegistry(_session),
                new CueListResourceProvider(_session),
                serverVersion: CueScriptInfo.Version,
                instructions: CueScriptMcpTools.Instructions));
        var input = new StringReader(string.Join('\n',
        [
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"0"}}}""",
            """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
            """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"list_cameras","arguments":{}}}""",
            """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"no_such_tool","arguments":{}}}"""
        ]) + "\n");
        var output = new StringWriter();
        var code = await McpStdioBridge.RunAsync(
            input,
            output,
            () => new McpClientEndpoint { Url = new Uri(host.Url), Enabled = true });

        Assert.Equal(0, code);
        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, lines.Length);
        var initialize = JsonNode.Parse(lines[0])!.AsObject();
        Assert.Equal("2025-06-18", initialize["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.Equal(CueScriptInfo.Version, initialize["result"]!["serverInfo"]!["version"]!.GetValue<string>());
        var names = JsonNode.Parse(lines[1])!["result"]!["tools"]!.AsArray()
            .Select(tool => tool!["name"]!.GetValue<string>())
            .ToArray();
        Assert.Equal(CueScriptMcpTools.ToolNames, names);
        Assert.Contains("list_cameras", names);
        var cameras = JsonNode.Parse(lines[2])!;
        Assert.Null(cameras["error"]);
        Assert.DoesNotContain("password", cameras.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        var missing = JsonNode.Parse(lines[3])!;
        Assert.Equal(McpErrorCodes.InvalidParams, missing["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Move_camera_absolute_normalizes_hex_positions()
    {
        var missing = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"move_camera","arguments":{"camera":"Wide","action":"Absolute"}}}""");
        Assert.True(missing["result"]!["isError"]!.GetValue<bool>());
        Assert.Empty(_session.Calls);

        var bad = await Call("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"move_camera","arguments":{"camera":"Wide","action":"Absolute","panPosition":"zzzz","tiltPosition":"0001"}}}""");
        Assert.True(bad["result"]!["isError"]!.GetValue<bool>());
        Assert.Empty(_session.Calls);

        var ok = await Call("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"move_camera","arguments":{"camera":"Wide","action":"Absolute","panPosition":"0x1a","tiltPosition":"2"}}}""");
        Assert.Null(ok["result"]!["isError"]);
        Assert.Equal("001A", _session.LastCameraStep!.PanPositionHex);
        Assert.Equal("0002", _session.LastCameraStep.TiltPositionHex);
    }

    private sealed class FakeCueSession : ICueListSession
    {
        public List<string> Calls { get; } = new();

        public CueSessionSnapshot Snapshot()
        {
            return new CueSessionSnapshot
            {
                Status = new CueSessionStatus
                {
                    Title = "Show",
                    Source = "memory",
                    CurrentIndex = 1,
                    ItemCount = 1,
                    LineCount = 3,
                    DelaySeconds = 3,
                    ObsHost = "localhost",
                    ObsPort = 4455
                },
                Items =
                [
                    new CueSessionItem { Index = 0, Kind = "begin", Text = "Begin" },
                    new CueSessionItem
                    {
                        Index = 1,
                        Kind = "item",
                        Order = 1,
                        Text = "Welcome",
                        Time = "19:00",
                        HasSteps = true,
                        IsCurrent = true,
                        Option = "Main"
                    },
                    new CueSessionItem { Index = 2, Kind = "end", Text = "End" }
                ],
                CueListJson = """{"title":"Show","source":"memory","items":[{"order":1,"text":"Welcome"}]}"""
            };
        }

        public CueMoveResult MoveBy(int delta)
        {
            Calls.Add("move:" + delta);
            return CueMoveResult.Success("Highlighted Welcome.", true, Snapshot().Items[1]);
        }

        public CueMoveResult GoTo(double? order, int? index)
        {
            Calls.Add(order is double value
                ? "goto:order:" + value
                : "goto:index:" + index);
            return CueMoveResult.Success("Highlighted Welcome.", true, Snapshot().Items[1]);
        }

        public CueRunResult RunCurrent()
        {
            Calls.Add("run");
            return CueRunResult.StartedNow("Running Main steps for Welcome.", "Main", Snapshot().Items[1]);
        }

        public CueLoadResult Load(string? path, string? content)
        {
            Calls.Add(path is null ? "load:content" : "load:path");
            return CueLoadResult.Success("Loaded.", "Show", 1);
        }

        public CueFlagResult SetAutoAdvance(bool enabled)
        {
            Calls.Add("auto:" + enabled);
            return new CueFlagResult { Ok = true, Enabled = enabled, Message = enabled ? "on" : "off" };
        }

        public BoardZonesResult ListBoardZones()
        {
            Calls.Add("board:list");
            return new BoardZonesResult
            {
                ImagePath = "C:/show/board.png",
                Zones =
                [
                    new BoardZoneView { Name = "Welcome", ScriptWord = "Welcome", Rect = new BoardRect(0.1, 0.2, 0.3, 0.1) },
                    new BoardZoneView { Name = "Silent", ScriptWord = null, Rect = new BoardRect(0.5, 0.5, 0.2, 0.2) }
                ]
            };
        }

        public BoardPressResult PressBoardZone(string name)
        {
            Calls.Add("board:press:" + name);
            return name.Equals("Welcome", StringComparison.OrdinalIgnoreCase)
                ? BoardPressResult.Started("Welcome", "Welcome")
                : BoardPressResult.Fail("No zone named " + name + ".", zoneName: null);
        }

        public CameraListResult ListCameras()
        {
            Calls.Add("cameras:list");
            return new CameraListResult
            {
                Cameras =
                [
                    new CameraView
                    {
                        Name = "Wide",
                        Type = "Fomaku",
                        Ip = "192.0.2.10",
                        Port = 80,
                        Protocol = "http",
                        HasLogin = true,
                        HasAbsolute = false
                    },
                    new CameraView
                    {
                        Name = "Side",
                        Type = "VISCA over IP",
                        Ip = "192.0.2.12",
                        Port = 52381,
                        Address = 1,
                        Protocol = "visca",
                        Transport = "udp-sony",
                        HasLogin = false,
                        HasAbsolute = false
                    }
                ]
            };
        }

        public CameraTypesResult ListCameraTypes()
        {
            Calls.Add("cameras:types");
            return new CameraTypesResult
            {
                Types =
                [
                    new CameraTypeView
                    {
                        Name = "Fomaku",
                        Protocol = "http",
                        DefaultPort = 80,
                        Auth = "none",
                        BuiltIn = true,
                        HasAbsolute = false,
                        Actions = ["presetRecall", "presetSet", "home", "stop"]
                    },
                    new CameraTypeView
                    {
                        Name = "PTZOptics",
                        Protocol = "http",
                        DefaultPort = 80,
                        Auth = "digest",
                        BuiltIn = true,
                        HasAbsolute = true,
                        Actions = ["presetRecall", "absolute", "home"]
                    }
                ]
            };
        }

        public Task<CameraCommandResult> RunCameraAsync(ActionStep step, CancellationToken cancellationToken)
        {
            Calls.Add("camera:" + step.CameraAction + ":" + step.CameraName + ":" + step.Preset);
            LastCameraStep = step;
            if (string.Equals(step.CameraName, "Missing", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(CameraCommandResult.Fail("Camera “Missing” is not in Settings."));
            }

            var description = CameraProtocol.Describe(step);
            return Task.FromResult(CameraCommandResult.Success(description + ".", description));
        }

        public ActionStep? LastCameraStep { get; private set; }
    }
}
