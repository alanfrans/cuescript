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
}
