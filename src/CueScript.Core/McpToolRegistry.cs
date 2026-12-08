using System.Text.Json;
using System.Text.Json.Nodes;

namespace CueScript;

public sealed class McpToolDefinition
{
    public McpToolDefinition(string name, string description, JsonNode inputSchema)
    {
        Name = name;
        Description = description;
        InputSchema = inputSchema;
    }

    public string Name { get; }

    public string Description { get; }

    public JsonNode InputSchema { get; }
}

public sealed class McpToolResult
{
    public required string Text { get; init; }

    public bool IsError { get; init; }

    public JsonNode? StructuredContent { get; init; }

    public static McpToolResult Success(string text, JsonNode? structured = null) =>
        new() { Text = text, StructuredContent = structured };

    public static McpToolResult Failure(string text, JsonNode? structured = null) =>
        new() { Text = text, IsError = true, StructuredContent = structured };
}

public sealed class McpToolCallResult
{
    private McpToolCallResult(bool found, McpToolResult? result)
    {
        Found = found;
        Result = result;
    }

    public bool Found { get; }

    public McpToolResult? Result { get; }

    public static McpToolCallResult NotFound() => new(false, null);

    public static McpToolCallResult Ok(McpToolResult result) => new(true, result);
}

/// <summary>App-specific tools. The WinForms app implements this against the live cue list.</summary>
public interface IMcpToolProvider
{
    IReadOnlyList<McpToolDefinition> ListTools();

    Task<McpToolCallResult> CallToolAsync(string name, JsonElement arguments, CancellationToken cancellationToken);
}

public sealed class McpResourceDefinition
{
    public McpResourceDefinition(string uri, string name, string description, string mimeType)
    {
        Uri = uri;
        Name = name;
        Description = description;
        MimeType = mimeType;
    }

    public string Uri { get; }

    public string Name { get; }

    public string Description { get; }

    public string MimeType { get; }
}

public sealed class McpResourceContents
{
    public required string Uri { get; init; }

    public required string MimeType { get; init; }

    public required string Text { get; init; }
}

public sealed class McpResourceReadResult
{
    private McpResourceReadResult(bool found, McpResourceContents? contents)
    {
        Found = found;
        Contents = contents;
    }

    public bool Found { get; }

    public McpResourceContents? Contents { get; }

    public static McpResourceReadResult NotFound() => new(false, null);

    public static McpResourceReadResult Ok(McpResourceContents contents) => new(true, contents);
}

public interface IMcpResourceProvider
{
    IReadOnlyList<McpResourceDefinition> ListResources();

    Task<McpResourceReadResult> ReadAsync(string uri, CancellationToken cancellationToken);
}

/// <summary>Named tools with JSON Schema input and a handler. Safe to call after registration finishes.</summary>
public sealed class McpToolRegistry : IMcpToolProvider
{
    private readonly Dictionary<string, Entry> _tools = new(StringComparer.Ordinal);
    private readonly List<string> _order = new();

    public McpToolRegistry Register(
        string name,
        string description,
        string inputSchemaJson,
        Func<JsonElement, CancellationToken, Task<McpToolResult>> handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(handler);
        var schema = JsonNode.Parse(inputSchemaJson)
                     ?? throw new ArgumentException("Tool inputSchema must be a JSON value.", nameof(inputSchemaJson));
        if (_tools.ContainsKey(name))
        {
            throw new InvalidOperationException("Tool already registered: " + name);
        }

        _tools.Add(name, new Entry(new McpToolDefinition(name, description, schema), handler));
        _order.Add(name);
        return this;
    }

    public IReadOnlyList<McpToolDefinition> ListTools()
    {
        var list = new List<McpToolDefinition>(_order.Count);
        foreach (var name in _order)
        {
            list.Add(_tools[name].Definition);
        }

        return list;
    }

    public async Task<McpToolCallResult> CallToolAsync(string name, JsonElement arguments, CancellationToken cancellationToken)
    {
        if (!_tools.TryGetValue(name, out var entry))
        {
            return McpToolCallResult.NotFound();
        }

        var result = await entry.Handler(arguments, cancellationToken).ConfigureAwait(false);
        return McpToolCallResult.Ok(result);
    }

    private sealed record Entry(
        McpToolDefinition Definition,
        Func<JsonElement, CancellationToken, Task<McpToolResult>> Handler);
}
