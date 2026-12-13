using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CueScript;

/// <summary>
/// Transport-agnostic MCP JSON-RPC endpoint. HTTP and stdio both call
/// <see cref="HandleMessageAsync"/> and write the returned JSON, or nothing
/// when the message is a notification.
/// </summary>
public sealed class McpServer
{
    private static readonly JsonDocument EmptyArgumentsDocument = JsonDocument.Parse("{}");

    private readonly IMcpToolProvider _tools;
    private readonly IMcpResourceProvider _resources;
    private readonly string _serverName;
    private readonly string _serverVersion;
    private readonly string _instructions;

    public McpServer(
        IMcpToolProvider tools,
        IMcpResourceProvider? resources = null,
        string? serverName = null,
        string? serverVersion = null,
        string? instructions = null)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _resources = resources ?? EmptyResourceProvider.Instance;
        _serverName = string.IsNullOrWhiteSpace(serverName) ? "cuescript" : serverName.Trim();
        _serverVersion = string.IsNullOrWhiteSpace(serverVersion) ? CueScriptInfo.Version : serverVersion.Trim();
        _instructions = instructions ?? "MCP server.";
    }

    public async Task<McpMessageResult> HandleMessageAsync(string? message, CancellationToken cancellationToken = default)
    {
        JsonNode? root;
        try
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return McpMessageResult.ParseError(McpJson.Error(null, McpErrorCodes.ParseError, "Parse error"));
            }

            root = JsonNode.Parse(message.Trim('\uFEFF', ' ', '\t', '\r', '\n'));
        }
        catch (JsonException)
        {
            return McpMessageResult.ParseError(McpJson.Error(null, McpErrorCodes.ParseError, "Parse error"));
        }

        if (root is null)
        {
            return McpMessageResult.ParseError(McpJson.Error(null, McpErrorCodes.ParseError, "Parse error"));
        }

        if (root is JsonArray batch)
        {
            return await HandleBatchAsync(batch, cancellationToken).ConfigureAwait(false);
        }

        if (root is not JsonObject request)
        {
            return McpMessageResult.Reply(McpJson.Error(null, McpErrorCodes.InvalidRequest, "Invalid request"));
        }

        var json = await HandleObjectAsync(request, cancellationToken).ConfigureAwait(false);
        return json is null ? McpMessageResult.Notification() : McpMessageResult.Reply(json);
    }

    private async Task<McpMessageResult> HandleBatchAsync(JsonArray batch, CancellationToken cancellationToken)
    {
        if (batch.Count == 0)
        {
            return McpMessageResult.Reply(McpJson.Error(null, McpErrorCodes.InvalidRequest, "Invalid request"));
        }

        var responses = new JsonArray();
        foreach (var item in batch)
        {
            if (item is not JsonObject obj)
            {
                responses.Add(JsonNode.Parse(McpJson.Error(null, McpErrorCodes.InvalidRequest, "Invalid request")));
                continue;
            }

            var response = await HandleObjectAsync(obj, cancellationToken).ConfigureAwait(false);
            if (response is not null)
            {
                responses.Add(JsonNode.Parse(response));
            }
        }

        if (responses.Count == 0)
        {
            return McpMessageResult.Notification();
        }

        return McpMessageResult.Reply(responses.ToJsonString());
    }

    private async Task<string?> HandleObjectAsync(JsonObject request, CancellationToken cancellationToken)
    {
        var hasId = request.ContainsKey("id");
        JsonNode? id = hasId ? request["id"]?.DeepClone() : null;
        if (hasId && !IsValidId(request["id"]))
        {
            return McpJson.Error(null, McpErrorCodes.InvalidRequest, "Invalid request");
        }

        if (!IsJsonRpc2(request) || !TryGetMethod(request, out var method))
        {
            return hasId
                ? McpJson.Error(id, McpErrorCodes.InvalidRequest, "Invalid request")
                : null;
        }

        if (!hasId)
        {
            return null;
        }

        try
        {
            var result = await DispatchAsync(method, request, cancellationToken).ConfigureAwait(false);
            return McpJson.Result(id, result);
        }
        catch (McpProtocolException ex)
        {
            return McpJson.Error(id, ex.Code, ex.Message);
        }
        catch (Exception)
        {
            return McpJson.Error(id, McpErrorCodes.InternalError, "Internal error");
        }
    }

    private async Task<JsonNode> DispatchAsync(string method, JsonObject request, CancellationToken cancellationToken)
    {
        switch (method)
        {
            case "initialize":
                return Initialize(request);
            case "ping":
                OptionalParams(request);
                return new JsonObject();
            case "tools/list":
                OptionalParams(request);
                return ListTools();
            case "tools/call":
                return await CallToolAsync(request, cancellationToken).ConfigureAwait(false);
            case "resources/list":
                OptionalParams(request);
                return ListResources();
            case "resources/read":
                return await ReadResourceAsync(request, cancellationToken).ConfigureAwait(false);
            default:
                throw new McpProtocolException(McpErrorCodes.MethodNotFound, "Method not found");
        }
    }

    private JsonObject Initialize(JsonObject request)
    {
        var parameters = RequiredParams(request);
        if (!TryGetString(parameters, "protocolVersion", out var clientVersion))
        {
            throw new McpProtocolException(McpErrorCodes.InvalidParams, "protocolVersion is required");
        }

        return new JsonObject
        {
            ["protocolVersion"] = McpProtocol.Negotiate(clientVersion),
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject { ["listChanged"] = false },
                ["resources"] = new JsonObject
                {
                    ["subscribe"] = false,
                    ["listChanged"] = false
                }
            },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = _serverName,
                ["version"] = _serverVersion
            },
            ["instructions"] = _instructions
        };
    }

    private JsonObject ListTools()
    {
        var tools = new JsonArray();
        foreach (var tool in _tools.ListTools())
        {
            tools.Add(new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["inputSchema"] = tool.InputSchema.DeepClone()
            });
        }

        return new JsonObject { ["tools"] = tools };
    }

    private async Task<JsonObject> CallToolAsync(JsonObject request, CancellationToken cancellationToken)
    {
        var parameters = RequiredParams(request);
        if (!TryGetString(parameters, "name", out var name))
        {
            throw new McpProtocolException(McpErrorCodes.InvalidParams, "tools/call requires a tool name");
        }

        var arguments = EmptyArgumentsDocument.RootElement;
        if (parameters.TryGetPropertyValue("arguments", out var argumentsNode) && argumentsNode is not null)
        {
            if (argumentsNode is not JsonObject)
            {
                throw new McpProtocolException(McpErrorCodes.InvalidParams, "arguments must be an object");
            }

            arguments = JsonSerializer.SerializeToElement(argumentsNode);
        }

        McpToolCallResult call;
        try
        {
            call = await _tools.CallToolAsync(name, arguments, cancellationToken).ConfigureAwait(false);
        }
        catch (McpProtocolException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ToolResult(McpToolResult.Failure(ex.Message));
        }

        if (!call.Found || call.Result is null)
        {
            throw new McpProtocolException(McpErrorCodes.InvalidParams, "Unknown tool: " + name);
        }

        return ToolResult(call.Result);
    }

    private static JsonObject ToolResult(McpToolResult result)
    {
        var payload = new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = result.Text ?? string.Empty
                }
            }
        };
        if (result.StructuredContent is not null)
        {
            payload["structuredContent"] = result.StructuredContent.DeepClone();
        }

        if (result.IsError)
        {
            payload["isError"] = true;
        }

        return payload;
    }

    private JsonObject ListResources()
    {
        var resources = new JsonArray();
        foreach (var resource in _resources.ListResources())
        {
            resources.Add(new JsonObject
            {
                ["uri"] = resource.Uri,
                ["name"] = resource.Name,
                ["description"] = resource.Description,
                ["mimeType"] = resource.MimeType
            });
        }

        return new JsonObject { ["resources"] = resources };
    }

    private async Task<JsonObject> ReadResourceAsync(JsonObject request, CancellationToken cancellationToken)
    {
        var parameters = RequiredParams(request);
        if (!TryGetString(parameters, "uri", out var uri))
        {
            throw new McpProtocolException(McpErrorCodes.InvalidParams, "resources/read requires a uri");
        }

        var read = await _resources.ReadAsync(uri, cancellationToken).ConfigureAwait(false);
        if (!read.Found || read.Contents is null)
        {
            throw new McpProtocolException(McpErrorCodes.ResourceNotFound, "Resource not found: " + uri);
        }

        return new JsonObject
        {
            ["contents"] = new JsonArray
            {
                new JsonObject
                {
                    ["uri"] = read.Contents.Uri,
                    ["mimeType"] = read.Contents.MimeType,
                    ["text"] = read.Contents.Text
                }
            }
        };
    }

    private static bool IsJsonRpc2(JsonObject request)
    {
        return TryGetString(request, "jsonrpc", out var version) && version == "2.0";
    }

    private static bool TryGetMethod(JsonObject request, out string method) =>
        TryGetString(request, "method", out method);

    private static JsonObject RequiredParams(JsonObject request)
    {
        if (!request.TryGetPropertyValue("params", out var node) || node is null)
        {
            throw new McpProtocolException(McpErrorCodes.InvalidParams, "params are required");
        }

        if (node is JsonObject obj)
        {
            return obj;
        }

        throw new McpProtocolException(McpErrorCodes.InvalidParams, "params must be an object");
    }

    private static void OptionalParams(JsonObject request)
    {
        if (!request.TryGetPropertyValue("params", out var node) || node is null)
        {
            return;
        }

        if (node is not JsonObject)
        {
            throw new McpProtocolException(McpErrorCodes.InvalidParams, "params must be an object");
        }
    }

    private static bool TryGetString(JsonObject obj, string name, out string value)
    {
        value = string.Empty;
        if (!obj.TryGetPropertyValue(name, out var node) || node is not JsonValue jsonValue)
        {
            return false;
        }

        if (!jsonValue.TryGetValue<string>(out var text) || string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        value = text.Trim();
        return true;
    }

    private static bool IsValidId(JsonNode? id)
    {
        if (id is null)
        {
            return true;
        }

        if (id is not JsonValue)
        {
            return false;
        }

        var raw = id.ToJsonString();
        if (raw.Length >= 2 && raw[0] == '"')
        {
            return true;
        }

        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    }

    private sealed class EmptyResourceProvider : IMcpResourceProvider
    {
        public static readonly EmptyResourceProvider Instance = new();

        public IReadOnlyList<McpResourceDefinition> ListResources() => Array.Empty<McpResourceDefinition>();

        public Task<McpResourceReadResult> ReadAsync(string uri, CancellationToken cancellationToken) =>
            Task.FromResult(McpResourceReadResult.NotFound());
    }
}
