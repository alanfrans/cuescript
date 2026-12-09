using CueScript;

namespace CueScript.Tests;

public class AppearanceConfigTests
{
    [Fact]
    public void Old_config_defaults_to_dark_theme_and_bulletin_page_follows_bulletin_url()
    {
        var config = AppConfig.LoadFromJson("""{ "bulletinUrl": "https://example.invalid/b", "triggers": [] }""");
        Assert.False(config.IsLightTheme);
        Assert.Equal("https://example.invalid/b", config.EffectiveWebPageUrl);
        Assert.False(config.AutoAdvanceByTime);
        Assert.Empty(config.Cameras);
        Assert.Null(config.Window);
    }

    [Fact]
    public void Theme_bulletin_page_and_window_round_trip()
    {
        var config = AppConfig.CreateDefault();
        config.Theme = "light";
        config.WebPageUrl = "https://example.invalid/page";
        config.AutoAdvanceByTime = true;
        config.Window = new WindowPlacement { Width = 1100, Height = 720, Left = 40, Top = 30, Maximized = false };

        var loaded = AppConfig.LoadFromJson(config.ToJson());
        Assert.True(loaded.IsLightTheme);
        Assert.Equal("https://example.invalid/page", loaded.EffectiveWebPageUrl);
        Assert.True(loaded.AutoAdvanceByTime);
        Assert.Equal(1100, loaded.Window!.Width);
        Assert.Equal(720, loaded.Window.Height);
        Assert.Equal(40, loaded.Window.Left);
    }
}
