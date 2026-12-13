using System.Text.Json;
using System.Text.Json.Nodes;

namespace CueScript.Tests;

public class McpServerTests
{
    private readonly FakeTools _tools = new();
    private readonly McpServer _server;

    public McpServerTests()
    {
        _server = new McpServer(_tools);
    }

    [Theory]
    [InlineData("2025-06-18")]
    [InlineData("2025-03-26")]
    [InlineData("2024-11-05")]
    public async Task Initialize_echoes_a_supported_protocol_version(string version)
    {
        var response = await Call("""
            {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"VERSION","capabilities":{},"clientInfo":{"name":"test","version":"0"}}}
            """.Replace("VERSION", version));
        Assert.Equal(version, response["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.Equal("cuescript", response["result"]!["serverInfo"]!["name"]!.GetValue<string>());
        Assert.Equal(CueScriptInfo.Version, response["result"]!["serverInfo"]!["version"]!.GetValue<string>());
        Assert.NotNull(response["result"]!["capabilities"]!["tools"]);
        Assert.NotNull(response["result"]!["capabilities"]!["resources"]);
    }

    [Fact]
    public async Task Initialize_uses_latest_version_when_the_client_version_is_unknown()
    {
        var response = await Call("""
            {"jsonrpc":"2.0","id":"abc","method":"initialize","params":{"protocolVersion":"1999-01-01"}}
            """);
        Assert.Equal("abc", response["id"]!.GetValue<string>());
        Assert.Equal(McpProtocol.LatestVersion, response["result"]!["protocolVersion"]!.GetValue<string>());
    }

    [Fact]
    public async Task Initialize_requires_protocol_version()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":4,"method":"initialize","params":{}}""");
        Assert.Equal(McpErrorCodes.InvalidParams, response["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Initialized_notification_has_no_response()
    {
        var result = await _server.HandleMessageAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        Assert.Null(result.Json);
        Assert.Equal(202, result.HttpStatus);
    }

    [Fact]
    public async Task Ping_returns_an_empty_object_and_keeps_the_id_type()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":7,"method":"ping"}""");
        Assert.Equal(7, response["id"]!.GetValue<int>());
        Assert.Equal("{}", response["result"]!.ToJsonString());
        Assert.Null(response["error"]);
    }

    [Fact]
    public async Task Unknown_method_is_method_not_found()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":1,"method":"prompts/list"}""");
        Assert.Equal(McpErrorCodes.MethodNotFound, response["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Parse_error_uses_a_null_id()
    {
        var result = await _server.HandleMessageAsync("not json");
        Assert.Equal(400, result.HttpStatus);
        var response = JsonNode.Parse(result.Json!)!.AsObject();
        Assert.True(response.ContainsKey("id"));
        Assert.Null(response["id"]);
        Assert.Equal(McpErrorCodes.ParseError, response["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Missing_jsonrpc_version_is_invalid_request()
    {
        var response = await Call("""{"id":1,"method":"ping"}""");
        Assert.Equal(McpErrorCodes.InvalidRequest, response["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Tools_call_dispatches_to_the_provider_and_returns_text_content()
    {
        var response = await Call("""
            {"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"echo","arguments":{"value":"hi"}}}
            """);
        Assert.Equal("echo", _tools.LastName);
        Assert.Contains("hi", _tools.LastArguments, StringComparison.Ordinal);
        var result = response["result"]!;
        Assert.Equal("text", result["content"]![0]!["type"]!.GetValue<string>());
        Assert.Equal("hello hi", result["content"]![0]!["text"]!.GetValue<string>());
        Assert.True(result["structuredContent"]!["ok"]!.GetValue<bool>());
        Assert.Null(result["isError"]);
        Assert.Null(response["error"]);
    }

    [Fact]
    public async Task Tool_failure_sets_is_error_and_stays_a_successful_json_rpc_result()
    {
        var response = await Call("""
            {"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"echo","arguments":{"fail":true}}}
            """);
        Assert.Null(response["error"]);
        Assert.True(response["result"]!["isError"]!.GetValue<bool>());
        Assert.Equal("nope", response["result"]!["content"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task Unknown_tool_is_invalid_params()
    {
        var response = await Call("""
            {"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"missing","arguments":{}}}
            """);
        Assert.Equal(McpErrorCodes.InvalidParams, response["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Tools_call_without_a_name_is_invalid_params()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{}}""");
        Assert.Equal(McpErrorCodes.InvalidParams, response["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Tools_call_rejects_arguments_that_are_not_an_object()
    {
        var response = await Call("""
            {"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"echo","arguments":[1]}}
            """);
        Assert.Equal(McpErrorCodes.InvalidParams, response["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Tools_list_returns_name_description_and_object_schema()
    {
        var response = await Call("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""");
        var tools = response["result"]!["tools"]!.AsArray();
        Assert.Single(tools);
        Assert.Equal("echo", tools[0]!["name"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(tools[0]!["description"]!.GetValue<string>()));
        Assert.Equal("object", tools[0]!["inputSchema"]!["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task Batch_returns_only_the_responses_for_requests()
    {
        var result = await _server.HandleMessageAsync("""
            [
              {"jsonrpc":"2.0","id":1,"method":"ping"},
              {"jsonrpc":"2.0","method":"notifications/initialized"},
              {"jsonrpc":"2.0","id":2,"method":"nope"}
            ]
            """);
        Assert.Equal(200, result.HttpStatus);
        var batch = JsonNode.Parse(result.Json!)!.AsArray();
        Assert.Equal(2, batch.Count);
        Assert.Equal(1, batch[0]!["id"]!.GetValue<int>());
        Assert.Equal("{}", batch[0]!["result"]!.ToJsonString());
        Assert.Equal(McpErrorCodes.MethodNotFound, batch[1]!["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Unknown_notification_is_ignored()
    {
        var result = await _server.HandleMessageAsync("""{"jsonrpc":"2.0","method":"notifications/cancelled"}""");
        Assert.Null(result.Json);
    }

    private async Task<JsonObject> Call(string json)
    {
        var result = await _server.HandleMessageAsync(json);
        Assert.Equal(200, result.HttpStatus);
        Assert.False(string.IsNullOrWhiteSpace(result.Json));
        return JsonNode.Parse(result.Json!)!.AsObject();
    }

    private sealed class FakeTools : IMcpToolProvider
    {
        public string? LastName { get; private set; }

        public string LastArguments { get; private set; } = "";

        public IReadOnlyList<McpToolDefinition> ListTools() =>
        [
            new McpToolDefinition("echo", "Echoes arguments.", JsonNode.Parse("""{"type":"object","properties":{"value":{"type":"string"}}}""")!)
        ];

        public Task<McpToolCallResult> CallToolAsync(string name, JsonElement arguments, CancellationToken cancellationToken)
        {
            LastName = name;
            LastArguments = arguments.GetRawText();
            if (!string.Equals(name, "echo", StringComparison.Ordinal))
            {
                return Task.FromResult(McpToolCallResult.NotFound());
            }

            if (arguments.TryGetProperty("fail", out var fail) && fail.ValueKind == JsonValueKind.True)
            {
                return Task.FromResult(McpToolCallResult.Ok(McpToolResult.Failure("nope")));
            }

            var value = arguments.TryGetProperty("value", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString()
                : "";
            return Task.FromResult(McpToolCallResult.Ok(
                McpToolResult.Success("hello " + value, JsonNode.Parse("""{"ok":true}"""))));
        }
    }
}
