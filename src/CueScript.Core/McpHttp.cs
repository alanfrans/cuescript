using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace CueScript;

public sealed class McpHttpRequest
{
    public string Method { get; init; } = "POST";

    public string Path { get; init; } = "/mcp";

    public string? Origin { get; init; }

    public string? Host { get; init; }

    public string? Authorization { get; init; }

    public string? ContentType { get; init; }

    public string? Body { get; init; }
}

public sealed class McpHttpResponse
{
    public int StatusCode { get; init; }

    public string? Body { get; init; }

    public string? ContentType { get; init; }

    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    public static McpHttpResponse Json(int statusCode, string body, IReadOnlyDictionary<string, string>? headers = null) =>
        new()
        {
            StatusCode = statusCode,
            Body = body,
            ContentType = "application/json; charset=utf-8",
            Headers = headers
        };
}

/// <summary>
/// Streamable-HTTP checks that do not need a live socket: Origin, Host, bearer token, and POST body.
/// </summary>
public sealed class McpHttpProcessor
{
    public const int MaxBodyChars = 2_000_000;

    private readonly McpServer _server;
    private readonly Func<string?> _token;

    public McpHttpProcessor(McpServer server, Func<string?>? token = null)
    {
        _server = server ?? throw new ArgumentNullException(nameof(server));
        _token = token ?? (() => null);
    }

    public async Task<McpHttpResponse> ProcessAsync(McpHttpRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!McpOrigin.IsAllowed(request.Origin) || !McpOrigin.IsAllowedHost(request.Host))
        {
            return McpHttpResponse.Json(
                403,
                McpJson.Error(TryReadId(request.Body), McpErrorCodes.InvalidRequest, "Forbidden origin"));
        }

        if (!McpOrigin.IsMcpPath(request.Path))
        {
            return McpHttpResponse.Json(404, McpJson.Error(null, McpErrorCodes.InvalidRequest, "Not found"));
        }

        if (!string.Equals(request.Method, "POST", StringComparison.OrdinalIgnoreCase))
        {
            return McpHttpResponse.Json(
                405,
                McpJson.Error(null, McpErrorCodes.InvalidRequest, "Method not allowed"),
                new Dictionary<string, string> { ["Allow"] = "POST" });
        }

        var expected = _token();
        if (!McpBearer.IsAuthorized(request.Authorization, string.IsNullOrWhiteSpace(expected) ? null : expected.Trim()))
        {
            return McpHttpResponse.Json(
                401,
                McpJson.Error(TryReadId(request.Body), McpErrorCodes.InvalidRequest, "Unauthorized"),
                new Dictionary<string, string> { ["WWW-Authenticate"] = "Bearer" });
        }

        if (!IsJsonContentType(request.ContentType))
        {
            return McpHttpResponse.Json(415, McpJson.Error(null, McpErrorCodes.InvalidRequest, "Content-Type must be application/json"));
        }

        if (request.Body is { Length: > MaxBodyChars })
        {
            return McpHttpResponse.Json(413, McpJson.Error(null, McpErrorCodes.InvalidRequest, "Request body is too large"));
        }

        var result = await _server.HandleMessageAsync(request.Body, cancellationToken).ConfigureAwait(false);
        if (result.Json is null)
        {
            return new McpHttpResponse { StatusCode = 202 };
        }

        return McpHttpResponse.Json(result.HttpStatus, result.Json);
    }

    private static bool IsJsonContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return true;
        }

        var media = contentType.Split(';')[0].Trim();
        return media.Equals("application/json", StringComparison.OrdinalIgnoreCase);
    }

    private static JsonNode? TryReadId(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            if (JsonNode.Parse(body) is JsonObject obj && obj.ContainsKey("id"))
            {
                return obj["id"]?.DeepClone();
            }
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }

        return null;
    }
}

/// <summary>
/// HTTP MCP endpoint bound only to 127.0.0.1. The prefix is the host root so both
/// /mcp and /mcp/ are received; every other path returns 404.
/// </summary>
public sealed class McpLoopbackHost : IDisposable
{
    private readonly HttpListener _listener;
    private readonly McpHttpProcessor _processor;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    private McpLoopbackHost(HttpListener listener, int port, McpHttpProcessor processor)
    {
        _listener = listener;
        Port = port;
        _processor = processor;
        _loop = Task.Run(AcceptLoopAsync);
    }

    public int Port { get; }

    public string Url => "http://127.0.0.1:" + Port + "/mcp";

    public static McpLoopbackHost Start(McpServer server, int port, string? bearerToken)
    {
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        return new McpLoopbackHost(listener, port, new McpHttpProcessor(server, () => bearerToken));
    }

    public static McpLoopbackHost StartOnFreePort(McpServer server, string? bearerToken = null)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var port = FreePort();
            try
            {
                return Start(server, port, bearerToken);
            }
            catch (HttpListenerException ex)
            {
                last = ex;
            }
        }

        throw new InvalidOperationException("Could not bind an MCP listener on 127.0.0.1.", last);
    }

    public static int FreePort()
    {
        var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        try
        {
            return ((IPEndPoint)tcp.LocalEndpoint).Port;
        }
        finally
        {
            tcp.Stop();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        try
        {
            _listener.Stop();
        }
        catch (ObjectDisposedException)
        {
            // Already closed.
        }
        catch (HttpListenerException)
        {
            // Already stopped.
        }

        try
        {
            _listener.Close();
        }
        catch (ObjectDisposedException)
        {
            // Already closed.
        }
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (HttpListenerException)
            {
                break;
            }

            try
            {
                await HandleContextAsync(context).ConfigureAwait(false);
            }
            catch (Exception)
            {
                try
                {
                    context.Response.Abort();
                }
                catch (Exception)
                {
                    // The client is already gone.
                }
            }
        }
    }

    private async Task HandleContextAsync(HttpListenerContext context)
    {
        string body;
        using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
        {
            body = await reader.ReadToEndAsync().ConfigureAwait(false);
        }

        var response = await _processor.ProcessAsync(new McpHttpRequest
        {
            Method = context.Request.HttpMethod ?? "GET",
            Path = context.Request.Url?.AbsolutePath ?? string.Empty,
            Origin = context.Request.Headers["Origin"],
            Host = context.Request.Headers["Host"],
            Authorization = context.Request.Headers["Authorization"],
            ContentType = context.Request.ContentType,
            Body = body
        }).ConfigureAwait(false);

        context.Response.StatusCode = response.StatusCode;
        context.Response.Headers["Cache-Control"] = "no-store";
        if (response.Headers is not null)
        {
            foreach (var header in response.Headers)
            {
                context.Response.Headers[header.Key] = header.Value;
            }
        }

        if (string.IsNullOrEmpty(response.Body))
        {
            context.Response.ContentLength64 = 0;
            context.Response.Close();
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(response.Body);
        context.Response.ContentType = response.ContentType ?? "application/json; charset=utf-8";
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        context.Response.Close();
    }
}
