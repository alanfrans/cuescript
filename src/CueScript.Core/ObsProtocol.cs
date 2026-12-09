using System.Text;
using System.Text.Json;

namespace CueScript;

public enum ObsOpCode
{
    Hello = 0,
    Identify = 1,
    Identified = 2,
    Reidentify = 3,
    Event = 5,
    Request = 6,
    RequestResponse = 7
}

public sealed class ObsHello
{
    public string? ObsStudioVersion { get; init; }
    public string? ObsWebSocketVersion { get; init; }
    public int RpcVersion { get; init; }
    public string? Challenge { get; init; }
    public string? Salt { get; init; }
    public bool AuthenticationRequired => Challenge is not null && Salt is not null;
}

public sealed class ObsIdentified
{
    public int NegotiatedRpcVersion { get; init; }
}

public sealed class ObsRequestResponse
{
    public string RequestType { get; init; } = string.Empty;
    public string RequestId { get; init; } = string.Empty;
    public bool Success { get; init; }
    public int Code { get; init; }
    public string? Comment { get; init; }
    public JsonElement? ResponseData { get; init; }

    public string StatusText =>
        Success
            ? "ok"
            : string.IsNullOrWhiteSpace(Comment)
                ? $"request failed (code {Code})"
                : $"request failed (code {Code}): {Comment}";
}

/// <summary>
/// Builds and parses obs-websocket v5 JSON messages (op / d envelopes).
/// </summary>
public static class ObsProtocol
{
    public const int RpcVersion = 1;
    public const string JsonSubProtocol = "obswebsocket.json";

    public static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public static string BuildIdentify(string? authentication, int rpcVersion = RpcVersion, int eventSubscriptions = 0)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("op", (int)ObsOpCode.Identify);
            writer.WriteStartObject("d");
            writer.WriteNumber("rpcVersion", rpcVersion);
            writer.WriteNumber("eventSubscriptions", eventSubscriptions);
            if (authentication is not null)
            {
                writer.WriteString("authentication", authentication);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string BuildRequest(string requestType, string requestId, object? requestData = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestType);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestId);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("op", (int)ObsOpCode.Request);
            writer.WriteStartObject("d");
            writer.WriteString("requestType", requestType);
            writer.WriteString("requestId", requestId);
            if (requestData is not null)
            {
                writer.WritePropertyName("requestData");
                JsonSerializer.Serialize(writer, requestData, SerializerOptions);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static (int Op, JsonElement Data) ParseEnvelope(string json)
    {
        using var document = JsonDocument.Parse(json, DocumentOptions);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("op", out var opElement) ||
            !root.TryGetProperty("d", out var dataElement))
        {
            throw new InvalidOperationException("OBS message is missing op or d.");
        }

        return (opElement.GetInt32(), dataElement.Clone());
    }

    public static ObsHello ParseHello(string json)
    {
        var (op, data) = ParseEnvelope(json);
        if (op != (int)ObsOpCode.Hello)
        {
            throw new InvalidOperationException($"Expected Hello (op 0), received op {op}.");
        }

        return ParseHelloData(data);
    }

    public static ObsHello ParseHelloData(JsonElement data)
    {
        string? challenge = null;
        string? salt = null;
        if (data.TryGetProperty("authentication", out var auth) && auth.ValueKind == JsonValueKind.Object)
        {
            challenge = GetString(auth, "challenge");
            salt = GetString(auth, "salt");
        }

        return new ObsHello
        {
            ObsStudioVersion = GetString(data, "obsStudioVersion"),
            ObsWebSocketVersion = GetString(data, "obsWebSocketVersion"),
            RpcVersion = GetInt(data, "rpcVersion"),
            Challenge = challenge,
            Salt = salt
        };
    }

    public static ObsIdentified ParseIdentified(string json)
    {
        var (op, data) = ParseEnvelope(json);
        if (op != (int)ObsOpCode.Identified)
        {
            throw new InvalidOperationException($"Expected Identified (op 2), received op {op}.");
        }

        return new ObsIdentified { NegotiatedRpcVersion = GetInt(data, "negotiatedRpcVersion") };
    }

    public static ObsRequestResponse ParseRequestResponse(string json)
    {
        var (op, data) = ParseEnvelope(json);
        if (op != (int)ObsOpCode.RequestResponse)
        {
            throw new InvalidOperationException($"Expected RequestResponse (op 7), received op {op}.");
        }

        return ParseRequestResponseData(data);
    }

    public static ObsRequestResponse ParseRequestResponseData(JsonElement data)
    {
        var success = false;
        var code = 0;
        string? comment = null;
        if (data.TryGetProperty("requestStatus", out var status) && status.ValueKind == JsonValueKind.Object)
        {
            if (status.TryGetProperty("result", out var result) && result.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                success = result.GetBoolean();
            }

            code = GetInt(status, "code");
            comment = GetString(status, "comment");
        }

        JsonElement? responseData = null;
        if (data.TryGetProperty("responseData", out var payload) && payload.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined)
        {
            responseData = payload.Clone();
        }

        return new ObsRequestResponse
        {
            RequestType = GetString(data, "requestType") ?? string.Empty,
            RequestId = GetString(data, "requestId") ?? string.Empty,
            Success = success,
            Code = code,
            Comment = comment,
            ResponseData = responseData
        };
    }

    public static IReadOnlyList<string> ReadSceneNames(JsonElement? responseData)
    {
        var names = new List<string>();
        if (responseData is not { } data ||
            !data.TryGetProperty("scenes", out var scenes) ||
            scenes.ValueKind != JsonValueKind.Array)
        {
            return names;
        }

        foreach (var scene in scenes.EnumerateArray())
        {
            var name = scene.ValueKind == JsonValueKind.Object ? GetString(scene, "sceneName") : scene.GetString();
            if (!string.IsNullOrWhiteSpace(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    public static int? ReadSceneItemId(JsonElement? responseData)
    {
        if (responseData is { } data && data.TryGetProperty("sceneItemId", out var id) && id.TryGetInt32(out var value))
        {
            return value;
        }

        if (responseData is { } data64 && data64.TryGetProperty("sceneItemId", out var id64) && id64.TryGetInt64(out var longValue))
        {
            return (int)longValue;
        }

        return null;
    }

    public static IReadOnlyList<string> ReadSourceNames(JsonElement? responseData)
    {
        var names = new List<string>();
        if (responseData is not { } data || data.ValueKind != JsonValueKind.Object)
        {
            return names;
        }

        if (!data.TryGetProperty("sceneItems", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return names;
        }

        foreach (var item in items.EnumerateArray())
        {
            var name = item.ValueKind == JsonValueKind.Object ? GetString(item, "sourceName") : item.GetString();
            if (!string.IsNullOrWhiteSpace(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    public static string? GetString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
    }

    public static int GetInt(JsonElement element, string name)
    {
        if (element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number))
        {
            return number;
        }

        return 0;
    }
}
