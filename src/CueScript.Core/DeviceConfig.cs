using System.Text.Json.Serialization;

namespace CueScript;

/// <summary>
/// Camera profile names stored on a camera. "Fomako" is an old spelling of Fomaku and loads as Fomaku.
/// Any other name is a camera profile (built-in or a file in the camera-types folder).
/// </summary>
public static class CameraType
{
    public const string Fomaku = "Fomaku";
    public const string PTZOptics = "PTZOptics";
    public const string ViscaOverIp = "VISCA over IP";
    public const string ViscaTcp = "VISCA TCP";

    public static string Canonical(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Equals("Fomako", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals(Fomaku, StringComparison.OrdinalIgnoreCase))
        {
            return Fomaku;
        }

        if (trimmed.Equals(PTZOptics, StringComparison.OrdinalIgnoreCase))
        {
            return PTZOptics;
        }

        if (trimmed.Equals(ViscaOverIp, StringComparison.OrdinalIgnoreCase))
        {
            return ViscaOverIp;
        }

        if (trimmed.Equals(ViscaTcp, StringComparison.OrdinalIgnoreCase))
        {
            return ViscaTcp;
        }

        return trimmed;
    }
}

/// <summary>One PTZ camera. Credentials are stored like the OBS password and are blank in samples.</summary>
public sealed class CameraDevice
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Profile name. "Fomaku", "Fomako", and "PTZOptics" keep their old behavior.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = CameraType.PTZOptics;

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

    /// <summary>VISCA camera address, 1-7. Omitted from config when unset; the profile default is used.</summary>
    [JsonPropertyName("address")]
    public int? Address { get; set; }

    public CameraDevice Clone() => new()
    {
        Name = Name,
        Type = Type,
        Ip = Ip,
        Port = Port,
        User = User,
        Password = Password,
        Address = Address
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
