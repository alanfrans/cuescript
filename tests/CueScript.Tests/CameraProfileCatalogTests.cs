using CueScript;

namespace CueScript.Tests;

public class CameraProfileCatalogTests
{
    [Fact]
    public void User_file_adds_a_type_and_a_same_name_file_overrides_a_built_in()
    {
        var folder = NewFolder();
        try
        {
            File.WriteAllText(Path.Combine(folder, "Chapel.json"), """
                {
                  "name": "Chapel",
                  "protocol": "http",
                  "defaultPort": 80,
                  "auth": "none",
                  "actions": {
                    "presetRecall": {
                      "commands": [ { "method": "GET", "template": "http://{host}/chapel?preset={preset}" } ]
                    }
                  }
                }
                """);
            File.WriteAllText(Path.Combine(folder, "Fomako.json"), """
                {
                  "name": "Fomako",
                  "protocol": "http",
                  "defaultPort": 80,
                  "auth": "none",
                  "actions": {
                    "presetRecall": {
                      "commands": [ { "method": "POST", "template": "http://{host}/override-marker?preset={preset}" } ]
                    }
                  }
                }
                """);
            File.WriteAllText(Path.Combine(folder, "broken.json"), "{");

            var catalog = CameraProfileCatalog.Load(folder);
            Assert.NotNull(catalog.Find("Chapel"));
            Assert.False(catalog.Find("Chapel")!.BuiltIn);
            Assert.True(catalog.Find("Fomaku")!.OverridesBuiltIn);
            Assert.False(catalog.Find("Fomaku")!.BuiltIn);
            Assert.Contains("broken.json", string.Join("\n", catalog.LoadErrors), StringComparison.Ordinal);
            Assert.Contains("not valid", string.Join("\n", catalog.LoadErrors), StringComparison.OrdinalIgnoreCase);

            var chapel = CameraProtocol.BuildRequests(Preset("Chapel"), Cameras("Chapel"), catalog);
            Assert.Equal("http://192.0.2.10/chapel?preset=4", chapel[0].Url);

            var config = AppConfig.LoadFromJson("""
                { "cameras": [ { "name": "Wide", "type": "Fomako", "ip": "192.0.2.10" } ] }
                """);
            Assert.Equal(CameraType.Fomaku, config.Cameras[0].Type);
            var overridden = CameraProtocol.BuildRequests(Preset("Wide"), config.Cameras, catalog);
            Assert.Equal("http://192.0.2.10/override-marker?preset=4", overridden[0].Url);

            var builtIn = CameraProtocol.BuildRequests(Preset("Wide"), config.Cameras, CameraProfileCatalog.BuiltIn);
            Assert.Equal(CameraProtocol.FomakuUrl("192.0.2.10", "preset_call", 4), builtIn[0].Url);
            Assert.Contains("preset_call", CameraProfileCatalog.BuiltIn.Find(CameraType.Fomaku)!.ToJson(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Missing_folder_is_the_built_in_profiles_only()
    {
        var catalog = CameraProfileCatalog.Load(Path.Combine(Path.GetTempPath(), "cuescript-missing-" + Guid.NewGuid().ToString("N")));
        Assert.Equal(4, catalog.Profiles.Count);
        Assert.Empty(catalog.LoadErrors);
        Assert.NotNull(catalog.Find("Fomako"));
    }

    [Fact]
    public void Save_and_delete_round_trip_a_user_profile()
    {
        var folder = NewFolder();
        try
        {
            var profile = new CameraProfile
            {
                Name = "Hall",
                Protocol = "http",
                DefaultPort = 80,
                Auth = "none",
                Actions = new Dictionary<string, CameraActionDefinition>(StringComparer.OrdinalIgnoreCase)
                {
                    ["home"] = new()
                    {
                        Commands = [new CameraCommandTemplate { Method = "GET", Template = "http://{host}/hall-home" }]
                    }
                }
            };
            var path = CameraProfileCatalog.Save(folder, profile);
            Assert.Equal(Path.Combine(folder, "Hall.json"), path);
            var loaded = CameraProfileCatalog.Load(folder);
            Assert.Equal("http://192.0.2.10/hall-home", CameraProtocol.BuildRequests(
                new ActionStep { Type = ActionStepType.Camera, CameraName = "Hall", CameraAction = CameraAction.Home },
                Cameras("Hall"),
                loaded)[0].Url);

            CameraProfileCatalog.Delete(loaded.Find("Hall")!);
            var after = CameraProfileCatalog.Load(folder);
            Assert.Null(after.Find("Hall"));
            Assert.NotNull(after.Find(CameraType.Fomaku));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "cuescript-profiles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static ActionStep Preset(string camera) => new()
    {
        Type = ActionStepType.Camera,
        CameraName = camera,
        CameraAction = CameraAction.PresetCall,
        Preset = 4
    };

    private static List<CameraDevice> Cameras(string type) =>
    [
        new CameraDevice { Name = type, Type = type, Ip = "192.0.2.10" }
    ];
}
