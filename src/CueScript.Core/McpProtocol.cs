using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace CueScript;

/// <summary>
/// MCP protocol versions this server speaks. Copy this file with the other Mcp* types
/// into a sibling app; the cue-list tools live in <see cref="CueScriptMcpTools"/>.
/// </summary>
public static class McpProtocol
{
    public const string LatestVersion = "2025-06-18";

    public static readonly string[] SupportedVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    public static string Negotiate(string? clientVersion)
    {
        if (clientVersion is not null &&
            SupportedVersions.Contains(clientVersion.Trim(), StringComparer.Ordinal))
        {
            return clientVersion.Trim();
        }

        return LatestVersion;
    }
}

public static class McpErrorCodes
{
    public const int ParseError = -32700;
    public const int InvalidRequest = -32600;
    public const int MethodNotFound = -32601;
    public const int InvalidParams = -32602;
    public const int InternalError = -32603;
    public const int ServerNotRunning = -32000;
    public const int ResourceNotFound = -32002;
}

public sealed class McpProtocolException : Exception
{
    public McpProtocolException(int code, string message) : base(message)
    {
        Code = code;
    }

    public int Code { get; }
}

/// <summary>One JSON-RPC message after dispatch. Notifications have a null body and status 202.</summary>
public sealed class McpMessageResult
{
    public string? Json { get; init; }

    public int HttpStatus { get; init; } = 200;

    public static McpMessageResult Notification() => new() { HttpStatus = 202 };

    public static McpMessageResult ParseError(string json) => new() { Json = json, HttpStatus = 400 };

    public static McpMessageResult Reply(string json) => new() { Json = json, HttpStatus = 200 };
}

public static class McpJson
{
    public static string Error(JsonNode? id, int code, string message)
    {
        var obj = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["error"] = new JsonObject
            {
                ["code"] = code,
                ["message"] = message
            }
        };
        return obj.ToJsonString();
    }

    public static string Result(JsonNode? id, JsonNode result)
    {
        var obj = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["result"] = result
        };
        return obj.ToJsonString();
    }
}

/// <summary>Rejects non-localhost Origin values so a remote page cannot drive the loopback server.</summary>
public static class McpOrigin
{
    public static bool IsAllowed(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin))
        {
            return true;
        }

        var value = origin.Trim();
        if (value.Equals("null", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return IsLoopbackHost(uri.Host);
    }

    public static bool IsAllowedHost(string? hostHeader)
    {
        if (string.IsNullOrWhiteSpace(hostHeader))
        {
            return true;
        }

        var host = hostHeader.Trim();
        if (host.StartsWith('['))
        {
            var end = host.IndexOf(']');
            if (end <= 1)
            {
                return false;
            }

            host = host[1..end];
        }
        else
        {
            var colon = host.LastIndexOf(':');
            if (colon > 0 && host.IndexOf(':') == colon && int.TryParse(host[(colon + 1)..], out _))
            {
                host = host[..colon];
            }
        }

        return IsLoopbackHost(host);
    }

    public static bool IsLoopbackHost(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.Equals("127.0.0.1", StringComparison.Ordinal) ||
            host.Equals("::1", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
    }

    public static bool IsMcpPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        return path.Equals("/mcp", StringComparison.OrdinalIgnoreCase)
               || path.Equals("/mcp/", StringComparison.OrdinalIgnoreCase);
    }
}

public static class McpBearer
{
    public static bool IsAuthorized(string? authorizationHeader, string? expectedToken)
    {
        if (string.IsNullOrEmpty(expectedToken))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(authorizationHeader))
        {
            return false;
        }

        const string prefix = "Bearer ";
        if (!authorizationHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var presented = authorizationHeader[prefix.Length..].Trim();
        var left = SHA256.HashData(Encoding.UTF8.GetBytes(presented));
        var right = SHA256.HashData(Encoding.UTF8.GetBytes(expectedToken));
        return CryptographicOperations.FixedTimeEquals(left, right);
    }
}
