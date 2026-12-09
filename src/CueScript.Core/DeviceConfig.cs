using System.Text.Json.Serialization;

namespace CueScript;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CameraType
{
    Fomaku,
    PTZOptics
}

/// <summary>One PTZ camera. Credentials are stored like the OBS password and are blank in samples.</summary>
public sealed class CameraDevice
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public CameraType Type { get; set; } = CameraType.PTZOptics;

    public const int DefaultHttpPort = 80;

    [JsonPropertyName("ip")]
    public string Ip { get; set; } = string.Empty;

    /// <summary>HTTP port. 80 is left off the request URL, which matches cameras that were addressed by IP only.</summary>
    [JsonPropertyName("port")]
    public int Port { get; set; } = DefaultHttpPort;

    [JsonPropertyName("user")]
    public string? User { get; set; }

    [JsonPropertyName("password")]
    public string? Password { get; set; }

    public CameraDevice Clone() => new()
    {
        Name = Name,
        Type = Type,
        Ip = Ip,
        Port = Port,
        User = User,
        Password = Password
    };
}

public sealed class MixerSettings
{
    public const int DefaultPort = 80;

    [JsonPropertyName("ip")]
    public string Ip { get; set; } = string.Empty;

    /// <summary>WebSocket port. 80 is left off the URL (<c>ws://ip</c>), which is how the mixer was addressed before.</summary>
    [JsonPropertyName("port")]
    public int Port { get; set; } = DefaultPort;

    public MixerSettings Clone() => new() { Ip = Ip, Port = Port };
}
