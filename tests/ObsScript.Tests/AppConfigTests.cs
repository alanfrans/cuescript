namespace ObsScript.Tests;

public class AppConfigTests
{
    [Fact]
    public void Round_trips_json_and_clamps_negative_delay()
    {
        var json = """
            {
              "bulletinUrl": "https://bulletin.lpcc.us",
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
        Assert.Contains("example-song.ps1", config.ToJson(), StringComparison.Ordinal);
    }

    [Fact]
    public void ResolveScriptPath_prefers_an_existing_file_next_to_the_config()
    {
        var root = Path.Combine(Path.GetTempPath(), "obsscript-test-" + Guid.NewGuid().ToString("N"));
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
}
