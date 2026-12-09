using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CueScript;

public sealed class McpClientEndpoint
{
    public required Uri Url { get; init; }

    public string? BearerToken { get; init; }

    public bool Enabled { get; init; }
}

public readonly record struct McpForwardResponse(int StatusCode, string? Body);

public delegate Task<McpForwardResponse> McpForwardAsync(
    Uri url,
    string? bearerToken,
    string body,
    CancellationToken cancellationToken);

/// <summary>
/// Reads newline-delimited JSON-RPC from a text reader, forwards each message to the
/// running app's loopback MCP endpoint, and writes responses to a text writer.
/// Nothing except those response lines is written to the writer.
/// </summary>
public static class McpStdioBridge
{
    public const int MaxMessageChars = 2_000_000;

    public static McpClientEndpoint EndpointFromConfig(string applicationDirectory)
    {
        var config = AppConfig.LoadOrDefault(applicationDirectory);
        var port = config.McpPort is >= 1 and <= 65535 ? config.McpPort : AppConfig.DefaultMcpPort;
        return new McpClientEndpoint
        {
            Url = new Uri($"http://127.0.0.1:{port}/mcp"),
            BearerToken = string.IsNullOrWhiteSpace(config.McpToken) ? null : config.McpToken,
            Enabled = config.McpEnabled
        };
    }

    public static async Task<int> RunAsync(
        TextReader input,
        TextWriter output,
        Func<McpClientEndpoint> endpointFactory,
        McpForwardAsync? forward = null,
        CancellationToken cancellationToken = default,
        TimeSpan? httpTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(endpointFactory);

        using var client = new HttpClient
        {
            Timeout = httpTimeout is { } limit && limit > TimeSpan.Zero
                ? limit
                : TimeSpan.FromSeconds(TimeoutSettings.DefaultMcpHttpSeconds)
        };
        client.DefaultRequestHeaders.ExpectContinue = false;
        forward ??= (url, token, body, ct) => HttpForwardAsync(client, url, token, body, ct);

        var buffer = new StringBuilder();
        while (!cancellationToken.IsCancellationRequested)
        {
            string? line;
            try
            {
                line = await input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (IOException)
            {
                break;
            }

            if (line is null)
            {
                break;
            }

            if (buffer.Length == 0 && string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (buffer.Length > 0)
            {
                buffer.Append('\n');
            }

            buffer.Append(line);
            if (!TryTakeMessage(buffer, out var json))
            {
                if (buffer.Length > MaxMessageChars)
                {
                    await WriteAsync(output, McpJson.Error(null, McpErrorCodes.ParseError, "Parse error"), cancellationToken)
                        .ConfigureAwait(false);
                    buffer.Clear();
                }

                continue;
            }

            buffer.Clear();
            await ForwardOneAsync(output, endpointFactory, forward, json, cancellationToken).ConfigureAwait(false);
        }

        if (buffer.Length > 0 && !string.IsNullOrWhiteSpace(buffer.ToString()))
        {
            await WriteAsync(output, McpJson.Error(null, McpErrorCodes.ParseError, "Parse error"), cancellationToken)
                .ConfigureAwait(false);
        }

        return 0;
    }

    public static async Task<McpForwardResponse> HttpForwardAsync(
        HttpClient client,
        Uri url,
        string? bearerToken,
        string body,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrEmpty(bearerToken))
        {
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearerToken);
        }

        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return new McpForwardResponse((int)response.StatusCode, text);
    }

    private static async Task ForwardOneAsync(
        TextWriter output,
        Func<McpClientEndpoint> endpointFactory,
        McpForwardAsync forward,
        string json,
        CancellationToken cancellationToken)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            await WriteAsync(output, McpJson.Error(null, McpErrorCodes.ParseError, "Parse error"), cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        McpClientEndpoint endpoint;
        try
        {
            endpoint = endpointFactory();
        }
        catch (Exception ex)
        {
            await WriteRequestErrorAsync(output, root, McpErrorCodes.InternalError, "Could not read CueScript settings: " + ex.Message, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        McpForwardResponse response;
        try
        {
            response = await forward(endpoint.Url, endpoint.BearerToken, json, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            await WriteRequestErrorAsync(output, root, McpErrorCodes.ServerNotRunning, UnreachableMessage(endpoint), cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        if (response.StatusCode == 202 || string.IsNullOrWhiteSpace(response.Body))
        {
            return;
        }

        if (TryCompactJsonRpc(response.Body, out var compact))
        {
            await WriteAsync(output, compact, cancellationToken).ConfigureAwait(false);
            return;
        }

        await WriteRequestErrorAsync(
            output,
            root,
            McpErrorCodes.InternalError,
            "CueScript MCP returned HTTP " + response.StatusCode + ".",
            cancellationToken).ConfigureAwait(false);
    }

    private static string UnreachableMessage(McpClientEndpoint endpoint)
    {
        if (!endpoint.Enabled)
        {
            return "CueScript is not running, or the MCP server is off. Start CueScript and turn on MCP in Settings (" + endpoint.Url + ").";
        }

        return "CueScript is not running, or nothing is listening at " + endpoint.Url + ". Start CueScript and leave the MCP server enabled in Settings.";
    }

    private static async Task WriteRequestErrorAsync(
        TextWriter output,
        JsonNode? root,
        int code,
        string message,
        CancellationToken cancellationToken)
    {
        if (root is JsonArray)
        {
            await WriteAsync(output, McpJson.Error(null, code, message), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (root is not JsonObject obj || !obj.ContainsKey("id"))
        {
            return;
        }

        await WriteAsync(output, McpJson.Error(obj["id"], code, message), cancellationToken).ConfigureAwait(false);
    }

    private static bool TryTakeMessage(StringBuilder buffer, out string json)
    {
        var text = buffer.ToString();
        var trimmed = text.TrimStart();
        if (trimmed.Length == 0)
        {
            json = string.Empty;
            return false;
        }

        if (trimmed[0] is not '{' and not '[')
        {
            json = text;
            return true;
        }

        var bytes = Encoding.UTF8.GetBytes(text);
        var reader = new Utf8JsonReader(bytes, isFinalBlock: true, state: default);
        try
        {
            if (!reader.Read())
            {
                json = string.Empty;
                return false;
            }

            reader.Skip();
            if (reader.BytesConsumed < bytes.Length &&
                !string.IsNullOrWhiteSpace(Encoding.UTF8.GetString(bytes[(int)reader.BytesConsumed..])))
            {
                json = text;
                return true;
            }

            json = text.Trim();
            return true;
        }
        catch (JsonException)
        {
            json = string.Empty;
            return false;
        }
    }

    private static bool TryCompactJsonRpc(string body, out string compact)
    {
        try
        {
            var node = JsonNode.Parse(body);
            if (node is JsonObject obj && (obj.ContainsKey("result") || obj.ContainsKey("error") || obj.ContainsKey("jsonrpc")))
            {
                compact = obj.ToJsonString();
                return true;
            }

            if (node is JsonArray array)
            {
                compact = array.ToJsonString();
                return true;
            }
        }
        catch (JsonException)
        {
            // Not JSON-RPC.
        }

        compact = string.Empty;
        return false;
    }

    private static async Task WriteAsync(TextWriter output, string json, CancellationToken cancellationToken)
    {
        var line = json.IndexOfAny(['\r', '\n']) >= 0 ? OneLine(json) : json;
        await output.WriteAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        await output.WriteAsync("\n".AsMemory(), cancellationToken).ConfigureAwait(false);
        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string OneLine(string json)
    {
        try
        {
            return JsonNode.Parse(json)?.ToJsonString() ?? json.Replace("\r", string.Empty).Replace("\n", string.Empty);
        }
        catch (JsonException)
        {
            return json.Replace("\r", string.Empty).Replace("\n", string.Empty);
        }
    }
}
