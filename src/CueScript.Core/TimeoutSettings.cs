using System.Text.Json.Serialization;

namespace CueScript;

/// <summary>
/// Network and file timeouts. Missing keys in an older config.json keep these defaults,
/// so behavior stays the same until a value is changed.
/// </summary>
public sealed class TimeoutSettings
{
    public const int DefaultObsRequestSeconds = 8;
    public const int DefaultObsReconnectInitialMilliseconds = 2000;
    public const int DefaultObsReconnectMaxMilliseconds = 15000;
    public const int DefaultObsCloseSeconds = 1;
    public const int DefaultCameraHttpSeconds = 5;
    public const int DefaultMixerConnectSeconds = 5;
    public const int DefaultMixerMuteGroupWaitMilliseconds = 400;
    public const int DefaultBulletinFetchSeconds = 20;
    public const int DefaultRecordingFileSeconds = 30;
    public const int DefaultRecordingPollMilliseconds = 1000;
    public const int DefaultRecordingRemuxWatchSeconds = 120;
    public const int DefaultRecordingRemuxPollMilliseconds = 2000;
    public const int DefaultMcpHttpSeconds = 60;

    [JsonPropertyName("obsRequestSeconds")]
    public int ObsRequestSeconds { get; set; } = DefaultObsRequestSeconds;

    [JsonPropertyName("obsReconnectInitialMilliseconds")]
    public int ObsReconnectInitialMilliseconds { get; set; } = DefaultObsReconnectInitialMilliseconds;

    [JsonPropertyName("obsReconnectMaxMilliseconds")]
    public int ObsReconnectMaxMilliseconds { get; set; } = DefaultObsReconnectMaxMilliseconds;

    [JsonPropertyName("obsCloseSeconds")]
    public int ObsCloseSeconds { get; set; } = DefaultObsCloseSeconds;

    [JsonPropertyName("cameraHttpSeconds")]
    public int CameraHttpSeconds { get; set; } = DefaultCameraHttpSeconds;

    [JsonPropertyName("mixerConnectSeconds")]
    public int MixerConnectSeconds { get; set; } = DefaultMixerConnectSeconds;

    [JsonPropertyName("mixerMuteGroupWaitMilliseconds")]
    public int MixerMuteGroupWaitMilliseconds { get; set; } = DefaultMixerMuteGroupWaitMilliseconds;

    [JsonPropertyName("bulletinFetchSeconds")]
    public int BulletinFetchSeconds { get; set; } = DefaultBulletinFetchSeconds;

    [JsonPropertyName("recordingFileSeconds")]
    public int RecordingFileSeconds { get; set; } = DefaultRecordingFileSeconds;

    [JsonPropertyName("recordingPollMilliseconds")]
    public int RecordingPollMilliseconds { get; set; } = DefaultRecordingPollMilliseconds;

    [JsonPropertyName("recordingRemuxWatchSeconds")]
    public int RecordingRemuxWatchSeconds { get; set; } = DefaultRecordingRemuxWatchSeconds;

    [JsonPropertyName("recordingRemuxPollMilliseconds")]
    public int RecordingRemuxPollMilliseconds { get; set; } = DefaultRecordingRemuxPollMilliseconds;

    [JsonPropertyName("mcpHttpSeconds")]
    public int McpHttpSeconds { get; set; } = DefaultMcpHttpSeconds;

    public void Normalize()
    {
        ObsRequestSeconds = AtLeastOne(ObsRequestSeconds, DefaultObsRequestSeconds);
        ObsReconnectInitialMilliseconds = AtLeastOne(ObsReconnectInitialMilliseconds, DefaultObsReconnectInitialMilliseconds);
        ObsReconnectMaxMilliseconds = AtLeastOne(ObsReconnectMaxMilliseconds, DefaultObsReconnectMaxMilliseconds);
        if (ObsReconnectMaxMilliseconds < ObsReconnectInitialMilliseconds)
        {
            ObsReconnectMaxMilliseconds = DefaultObsReconnectMaxMilliseconds;
        }

        ObsCloseSeconds = AtLeastOne(ObsCloseSeconds, DefaultObsCloseSeconds);
        CameraHttpSeconds = AtLeastOne(CameraHttpSeconds, DefaultCameraHttpSeconds);
        MixerConnectSeconds = AtLeastOne(MixerConnectSeconds, DefaultMixerConnectSeconds);
        MixerMuteGroupWaitMilliseconds = AtLeastOne(MixerMuteGroupWaitMilliseconds, DefaultMixerMuteGroupWaitMilliseconds);
        BulletinFetchSeconds = AtLeastOne(BulletinFetchSeconds, DefaultBulletinFetchSeconds);
        RecordingFileSeconds = AtLeastOne(RecordingFileSeconds, DefaultRecordingFileSeconds);
        RecordingPollMilliseconds = AtLeastOne(RecordingPollMilliseconds, DefaultRecordingPollMilliseconds);
        RecordingRemuxWatchSeconds = AtLeastOne(RecordingRemuxWatchSeconds, DefaultRecordingRemuxWatchSeconds);
        RecordingRemuxPollMilliseconds = AtLeastOne(RecordingRemuxPollMilliseconds, DefaultRecordingRemuxPollMilliseconds);
        McpHttpSeconds = AtLeastOne(McpHttpSeconds, DefaultMcpHttpSeconds);
    }

    public TimeoutSettings Clone() => new()
    {
        ObsRequestSeconds = ObsRequestSeconds,
        ObsReconnectInitialMilliseconds = ObsReconnectInitialMilliseconds,
        ObsReconnectMaxMilliseconds = ObsReconnectMaxMilliseconds,
        ObsCloseSeconds = ObsCloseSeconds,
        CameraHttpSeconds = CameraHttpSeconds,
        MixerConnectSeconds = MixerConnectSeconds,
        MixerMuteGroupWaitMilliseconds = MixerMuteGroupWaitMilliseconds,
        BulletinFetchSeconds = BulletinFetchSeconds,
        RecordingFileSeconds = RecordingFileSeconds,
        RecordingPollMilliseconds = RecordingPollMilliseconds,
        RecordingRemuxWatchSeconds = RecordingRemuxWatchSeconds,
        RecordingRemuxPollMilliseconds = RecordingRemuxPollMilliseconds,
        McpHttpSeconds = McpHttpSeconds
    };

    private static int AtLeastOne(int value, int fallback) => value < 1 ? fallback : value;
}
