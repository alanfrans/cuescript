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

    [JsonPropertyName("ip")]
    public string Ip { get; set; } = string.Empty;

    [JsonPropertyName("user")]
    public string? User { get; set; }

    [JsonPropertyName("password")]
    public string? Password { get; set; }

    public CameraDevice Clone() => new()
    {
        Name = Name,
        Type = Type,
        Ip = Ip,
        User = User,
        Password = Password
    };
}

public sealed class MixerSettings
{
    [JsonPropertyName("ip")]
    public string Ip { get; set; } = string.Empty;

    public MixerSettings Clone() => new() { Ip = Ip };
}
