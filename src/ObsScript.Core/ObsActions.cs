using System.Text.Json.Serialization;

namespace ObsScript;

public enum ObsActionType
{
    None = 0,
    SetCurrentProgramScene,
    SetCurrentPreviewScene,
    TriggerStudioModeTransition,
    ShowSource,
    HideSource,
    StartStream,
    StopStream,
    StartRecord,
    StopRecord,
    ToggleRecord
}

public static class ObsActionNames
{
    public static string DisplayName(ObsActionType action) => action switch
    {
        ObsActionType.None => "None",
        ObsActionType.SetCurrentProgramScene => "Switch program scene",
        ObsActionType.SetCurrentPreviewScene => "Switch preview scene",
        ObsActionType.TriggerStudioModeTransition => "Studio mode transition",
        ObsActionType.ShowSource => "Show source",
        ObsActionType.HideSource => "Hide source",
        ObsActionType.StartStream => "Start streaming",
        ObsActionType.StopStream => "Stop streaming",
        ObsActionType.StartRecord => "Start recording",
        ObsActionType.StopRecord => "Stop recording",
        ObsActionType.ToggleRecord => "Toggle recording",
        _ => action.ToString()
    };

    public static IReadOnlyList<(ObsActionType Value, string Label)> All { get; } =
    [
        (ObsActionType.None, DisplayName(ObsActionType.None)),
        (ObsActionType.SetCurrentProgramScene, DisplayName(ObsActionType.SetCurrentProgramScene)),
        (ObsActionType.SetCurrentPreviewScene, DisplayName(ObsActionType.SetCurrentPreviewScene)),
        (ObsActionType.TriggerStudioModeTransition, DisplayName(ObsActionType.TriggerStudioModeTransition)),
        (ObsActionType.ShowSource, DisplayName(ObsActionType.ShowSource)),
        (ObsActionType.HideSource, DisplayName(ObsActionType.HideSource)),
        (ObsActionType.StartStream, DisplayName(ObsActionType.StartStream)),
        (ObsActionType.StopStream, DisplayName(ObsActionType.StopStream)),
        (ObsActionType.StartRecord, DisplayName(ObsActionType.StartRecord)),
        (ObsActionType.StopRecord, DisplayName(ObsActionType.StopRecord))
    ];
}

public sealed class ObsConnectionInfo
{
    public string? ObsStudioVersion { get; init; }
    public string? ObsWebSocketVersion { get; init; }
    public IReadOnlyList<string> Scenes { get; init; } = Array.Empty<string>();
    public string? CurrentProgramScene { get; init; }

    public IReadOnlyList<string> Sources { get; init; } = Array.Empty<string>();

    public string Summary
    {
        get
        {
            var obs = string.IsNullOrWhiteSpace(ObsStudioVersion) ? "OBS" : "OBS Studio " + ObsStudioVersion;
            var socket = string.IsNullOrWhiteSpace(ObsWebSocketVersion) ? "" : $" (obs-websocket {ObsWebSocketVersion})";
            var scenes = Scenes.Count == 0 ? "no scenes" : string.Join(", ", Scenes);
            return $"Connected to {obs}{socket}. Scenes: {scenes}";
        }
    }
}

public sealed class ObsConnectionOptions
{
    public const string DefaultHost = "localhost";
    public const int DefaultPort = 4455;

    [JsonPropertyName("host")]
    public string Host { get; set; } = DefaultHost;

    [JsonPropertyName("port")]
    public int Port { get; set; } = DefaultPort;

    [JsonPropertyName("password")]
    public string? Password { get; set; }

    public string WebSocketUrl
    {
        get
        {
            var host = string.IsNullOrWhiteSpace(Host) ? DefaultHost : Host.Trim();
            if (host.StartsWith("ws://", StringComparison.OrdinalIgnoreCase) ||
                host.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
            {
                return host;
            }

            var port = Port is > 0 and <= 65535 ? Port : DefaultPort;
            return $"ws://{host}:{port}";
        }
    }

    public bool SameEndpoint(ObsConnectionOptions? other)
    {
        if (other is null)
        {
            return false;
        }

        return string.Equals(WebSocketUrl, other.WebSocketUrl, StringComparison.OrdinalIgnoreCase)
               && string.Equals(Password ?? string.Empty, other.Password ?? string.Empty, StringComparison.Ordinal);
    }

    public ObsConnectionOptions Clone() => new()
    {
        Host = Host,
        Port = Port,
        Password = Password
    };
}
