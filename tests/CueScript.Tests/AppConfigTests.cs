namespace CueScript.Tests;

public class AppConfigTests
{
    [Fact]
    public void Round_trips_json_and_clamps_negative_delay()
    {
        var json = """
            {
              "webPageUrl": "https://example.invalid/page",
              "delaySeconds": -4,
              "triggers": [
                { "word": "Song", "scriptPath": "scripts/example-song.ps1" }
              ]
            }
            """;
        var config = AppConfig.LoadFromJson(json, "/tmp/config.json");
        Assert.Equal(0, config.DelaySeconds);
        Assert.Equal(TimeSpan.Zero, config.Delay);
        Assert.Single(config.Triggers);
        Assert.Equal("Song", config.Triggers[0].Word);
        Assert.False(config.Triggers[0].FirstOfSeries);
        Assert.Contains("example-song.ps1", config.ToJson(), StringComparison.Ordinal);
    }

    [Fact]
    public void ResolveScriptPath_prefers_an_existing_file_next_to_the_config()
    {
        var root = Path.Combine(Path.GetTempPath(), "cuescript-test-" + Guid.NewGuid().ToString("N"));
        var configDir = Path.Combine(root, "cfg");
        var appDir = Path.Combine(root, "app");
        Directory.CreateDirectory(Path.Combine(configDir, "scripts"));
        Directory.CreateDirectory(Path.Combine(appDir, "scripts"));
        var configScript = Path.Combine(configDir, "scripts", "example-song.ps1");
        File.WriteAllText(configScript, "# config copy");
        File.WriteAllText(Path.Combine(appDir, "scripts", "example-song.ps1"), "# app copy");

        try
        {
            var resolved = AppConfig.ResolveScriptPath("scripts/example-song.ps1", configDir, appDir);
            Assert.Equal(Path.GetFullPath(configScript), resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void FirstOfSeries_round_trips_and_defaults_to_false_when_omitted()
    {
        var withFlag = AppConfig.LoadFromJson("""
            {
              "triggers": [
                { "word": "Song", "scriptPath": "scripts/example-song.ps1", "firstOfSeries": true },
                { "word": "Message", "scriptPath": "scripts/example-sermon.ps1", "firstOfSeries": false }
              ]
            }
            """);
        Assert.True(withFlag.Triggers[0].FirstOfSeries);
        Assert.False(withFlag.Triggers[1].FirstOfSeries);

        var json = withFlag.ToJson();
        Assert.Contains("\"firstOfSeries\": true", json, StringComparison.Ordinal);
        var reloaded = AppConfig.LoadFromJson(json);
        Assert.True(reloaded.Triggers[0].FirstOfSeries);
        Assert.False(reloaded.Triggers[1].FirstOfSeries);
    }

    [Fact]
    public void Mcp_settings_default_off_and_round_trip()
    {
        var defaults = AppConfig.LoadFromJson("{}");
        Assert.False(defaults.McpEnabled);
        Assert.Equal(AppConfig.DefaultMcpPort, defaults.McpPort);
        Assert.Null(defaults.McpToken);

        var saved = AppConfig.LoadFromJson("""
            {
              "mcpEnabled": true,
              "mcpPort": 9001,
              "mcpToken": " secret-token "
            }
            """);
        Assert.True(saved.McpEnabled);
        Assert.Equal(9001, saved.McpPort);
        Assert.Equal("secret-token", saved.McpToken);
        var json = saved.ToJson();
        Assert.Contains("\"mcpEnabled\": true", json, StringComparison.Ordinal);
        Assert.Contains("\"mcpPort\": 9001", json, StringComparison.Ordinal);
        Assert.Contains("\"mcpToken\": \"secret-token\"", json, StringComparison.Ordinal);

        var badPort = AppConfig.LoadFromJson("""{ "mcpPort": 999999 }""");
        Assert.Equal(AppConfig.DefaultMcpPort, badPort.McpPort);
        Assert.False(badPort.McpEnabled);
    }

    [Fact]
    public void Recording_stop_warning_seconds_default_and_clamp()
    {
        var defaults = AppConfig.LoadFromJson("{}");
        Assert.Equal(AppConfig.DefaultRecordingStopWarningSeconds, defaults.RecordingStopWarningSeconds);
        Assert.Equal(10, defaults.RecordingStopWarningSeconds);

        var saved = AppConfig.LoadFromJson("""{ "recordingStopWarningSeconds": 25 }""");
        Assert.Equal(25, saved.RecordingStopWarningSeconds);
        Assert.Contains("\"recordingStopWarningSeconds\": 25", saved.ToJson(), StringComparison.Ordinal);

        var immediate = AppConfig.LoadFromJson("""{ "recordingStopWarningSeconds": 0 }""");
        Assert.Equal(0, immediate.RecordingStopWarningSeconds);

        var negative = AppConfig.LoadFromJson("""{ "recordingStopWarningSeconds": -3 }""");
        Assert.Equal(AppConfig.DefaultRecordingStopWarningSeconds, negative.RecordingStopWarningSeconds);

        var huge = AppConfig.LoadFromJson("""{ "recordingStopWarningSeconds": 9999 }""");
        Assert.Equal(RecordingLeaveWatch.MaxWarningSeconds, huge.RecordingStopWarningSeconds);
    }

    [Fact]
    public void Timeouts_and_device_ports_default_when_omitted_and_round_trip()
    {
        var defaults = AppConfig.LoadFromJson("{}");
        Assert.Equal(TimeoutSettings.DefaultObsRequestSeconds, defaults.Timeouts.ObsRequestSeconds);
        Assert.Equal(TimeoutSettings.DefaultObsReconnectInitialMilliseconds, defaults.Timeouts.ObsReconnectInitialMilliseconds);
        Assert.Equal(TimeoutSettings.DefaultObsReconnectMaxMilliseconds, defaults.Timeouts.ObsReconnectMaxMilliseconds);
        Assert.Equal(TimeoutSettings.DefaultObsCloseSeconds, defaults.Timeouts.ObsCloseSeconds);
        Assert.Equal(TimeoutSettings.DefaultCameraHttpSeconds, defaults.Timeouts.CameraHttpSeconds);
        Assert.Equal(TimeoutSettings.DefaultMixerConnectSeconds, defaults.Timeouts.MixerConnectSeconds);
        Assert.Equal(TimeoutSettings.DefaultMixerMuteGroupWaitMilliseconds, defaults.Timeouts.MixerMuteGroupWaitMilliseconds);
        Assert.Equal(TimeoutSettings.DefaultBulletinFetchSeconds, defaults.Timeouts.BulletinFetchSeconds);
        Assert.Equal(TimeoutSettings.DefaultRecordingFileSeconds, defaults.Timeouts.RecordingFileSeconds);
        Assert.Equal(TimeoutSettings.DefaultRecordingPollMilliseconds, defaults.Timeouts.RecordingPollMilliseconds);
        Assert.Equal(TimeoutSettings.DefaultRecordingRemuxWatchSeconds, defaults.Timeouts.RecordingRemuxWatchSeconds);
        Assert.Equal(TimeoutSettings.DefaultRecordingRemuxPollMilliseconds, defaults.Timeouts.RecordingRemuxPollMilliseconds);
        Assert.Equal(TimeoutSettings.DefaultMcpHttpSeconds, defaults.Timeouts.McpHttpSeconds);
        Assert.Equal(MixerSettings.DefaultPort, defaults.Mixer.Port);

        var omittedPort = AppConfig.LoadFromJson("""
            { "cameras": [ { "name": "Wide", "ip": "192.168.1.100" } ], "mixer": { "ip": "192.168.1.50" } }
            """);
        Assert.Equal(CameraDevice.DefaultHttpPort, omittedPort.Cameras[0].Port);
        Assert.Equal(MixerSettings.DefaultPort, omittedPort.Mixer.Port);

        var saved = AppConfig.LoadFromJson("""
            {
              "cameras": [ { "name": "Wide", "type": "Fomaku", "ip": "192.168.1.100", "port": 8080 } ],
              "mixer": { "ip": "192.168.1.50", "port": 81 },
              "timeouts": {
                "obsRequestSeconds": 12,
                "obsReconnectInitialMilliseconds": 500,
                "obsReconnectMaxMilliseconds": 4000,
                "obsCloseSeconds": 2,
                "cameraHttpSeconds": 9,
                "mixerConnectSeconds": 7,
                "mixerMuteGroupWaitMilliseconds": 250,
                "bulletinFetchSeconds": 15,
                "recordingFileSeconds": 45,
                "recordingPollMilliseconds": 500,
                "recordingRemuxWatchSeconds": 90,
                "recordingRemuxPollMilliseconds": 1500,
                "mcpHttpSeconds": 30
              }
            }
            """);
        Assert.Equal(8080, saved.Cameras[0].Port);
        Assert.Equal(81, saved.Mixer.Port);
        Assert.Equal(12, saved.Timeouts.ObsRequestSeconds);
        Assert.Equal(500, saved.Timeouts.ObsReconnectInitialMilliseconds);
        Assert.Equal(4000, saved.Timeouts.ObsReconnectMaxMilliseconds);
        Assert.Equal(2, saved.Timeouts.ObsCloseSeconds);
        Assert.Equal(9, saved.Timeouts.CameraHttpSeconds);
        Assert.Equal(7, saved.Timeouts.MixerConnectSeconds);
        Assert.Equal(250, saved.Timeouts.MixerMuteGroupWaitMilliseconds);
        Assert.Equal(15, saved.Timeouts.BulletinFetchSeconds);
        Assert.Equal(45, saved.Timeouts.RecordingFileSeconds);
        Assert.Equal(500, saved.Timeouts.RecordingPollMilliseconds);
        Assert.Equal(90, saved.Timeouts.RecordingRemuxWatchSeconds);
        Assert.Equal(1500, saved.Timeouts.RecordingRemuxPollMilliseconds);
        Assert.Equal(30, saved.Timeouts.McpHttpSeconds);

        var reloaded = AppConfig.LoadFromJson(saved.ToJson());
        Assert.Equal(8080, reloaded.Cameras[0].Port);
        Assert.Equal(81, reloaded.Mixer.Port);
        Assert.Equal(12, reloaded.Timeouts.ObsRequestSeconds);
        Assert.Equal(30, reloaded.Timeouts.McpHttpSeconds);
        Assert.Equal(90, reloaded.Timeouts.RecordingRemuxWatchSeconds);
    }

    [Fact]
    public void Timeouts_below_one_and_invalid_ports_reset_to_defaults()
    {
        var loaded = AppConfig.LoadFromJson("""
            {
              "cameras": [ { "name": "Wide", "ip": "192.168.1.100", "port": 0 }, { "name": "Side", "ip": "192.168.1.102", "port": 70000 } ],
              "mixer": { "ip": "192.168.1.50", "port": -1 },
              "timeouts": { "cameraHttpSeconds": 0, "obsRequestSeconds": -3, "obsReconnectMaxMilliseconds": 100, "obsReconnectInitialMilliseconds": 5000 }
            }
            """);
        Assert.Equal(CameraDevice.DefaultHttpPort, loaded.Cameras[0].Port);
        Assert.Equal(CameraDevice.DefaultHttpPort, loaded.Cameras[1].Port);
        Assert.Equal(MixerSettings.DefaultPort, loaded.Mixer.Port);
        Assert.Equal(TimeoutSettings.DefaultCameraHttpSeconds, loaded.Timeouts.CameraHttpSeconds);
        Assert.Equal(TimeoutSettings.DefaultObsRequestSeconds, loaded.Timeouts.ObsRequestSeconds);
        Assert.Equal(TimeoutSettings.DefaultObsReconnectMaxMilliseconds, loaded.Timeouts.ObsReconnectMaxMilliseconds);
    }
}
