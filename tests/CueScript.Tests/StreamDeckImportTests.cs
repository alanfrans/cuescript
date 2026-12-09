namespace CueScript.Tests;

public class StreamDeckImportTests
{
    // Best-guess V2/V3 page manifest: ActionID is the type, children live in Settings.Routine.
    // Delay is milliseconds. Open uses Settings.path. OBS scene uses Settings.sceneName.
    private const string V2OpeningManifest = """
        {
          "Name": "Sample",
          "Actions": {
            "0,0": {
              "ActionID": "com.elgato.streamdeck.multiactions.routine",
              "Name": "Multi Action",
              "States": [ { "Title": "Opening" } ],
              "UUID": "11111111-1111-1111-1111-111111111111",
              "Settings": {
                "Routine": [
                  {
                    "ActionID": "com.elgato.obsstudio.scene",
                    "Settings": { "sceneName": "Wide" }
                  },
                  {
                    "ActionID": "com.elgato.streamdeck.system.open",
                    "Settings": { "path": "c:\\show\\wide-preset.bat", "openInBrowser": false }
                  },
                  {
                    "ActionID": "com.elgato.streamdeck.multiactions.delay",
                    "Settings": { "Delay": 3000 }
                  },
                  {
                    "UUID": "com.elgato.obsstudio.scene",
                    "Settings": { "scene": "Wide" }
                  },
                  {
                    "UUID": "com.elgato.streamdeck.system.open",
                    "Settings": { "path": "c:\\show\\main-preset.bat" }
                  },
                  {
                    "UUID": "com.elgato.streamdeck.multiactions.delay",
                    "Settings": { "Delay": 1000 }
                  },
                  {
                    "ActionID": "com.elgato.obsstudio.scene",
                    "Settings": { "sceneName": "Host" }
                  },
                  {
                    "ActionID": "com.elgato.streamdeck.system.hotkey",
                    "Name": "Hotkey",
                    "Settings": { "Hotkeys": [ { "KeyCmd": false, "KeyCtrl": true } ] }
                  }
                ]
              }
            }
          }
        }
        """;

    // Older top-level manifest style: UUID is the type, Actions is a map, Routine uses UUID.
    private const string OlderFormatManifest = """
        {
          "Actions": {
            "1,2": {
              "UUID": "com.elgato.streamdeck.multiaction",
              "Name": "Welcome",
              "Settings": {
                "Routine": [
                  { "UUID": "com.elgato.obsstudio.scene", "Settings": { "sceneName": "Program" } }
                ],
                "RoutineAlt": [
                  { "UUID": "com.elgato.streamdeck.system.open", "Settings": { "path": "c:\\show\\alt.bat" } }
                ]
              }
            }
          }
        }
        """;

    private const string ControllersPageManifest = """
        {
          "Controllers": [
            {
              "Type": "Keypad",
              "Actions": {
                "2,0": {
                  "ActionID": "com.elgato.streamdeck.multiactions.routine2",
                  "States": [ { "Title": "SwitchCam" } ],
                  "Settings": {
                    "routine": [
                      { "UUID": "com.elgato.obsstudio.scene", "Settings": { "SceneName": "Host" } }
                    ]
                  }
                }
              }
            }
          ]
        }
        """;

    [Fact]
    public void V2_routine_maps_opening_steps_and_keeps_unknown_actions_as_skipped()
    {
        var result = StreamDeckProfileImporter.ImportManifestJson(V2OpeningManifest, @"C:\fake\Sample.sdProfile\manifest.json");
        var opening = Assert.Single(result.MultiActions);
        Assert.Equal("Opening", opening.Title);
        Assert.Equal(8, opening.Steps.Count);

        Assert.Equal(ActionStepType.Obs, opening.Steps[0].Step.Type);
        Assert.Equal("Wide", opening.Steps[0].Step.ObsScene);
        Assert.Equal(@"c:\show\wide-preset.bat", opening.Steps[1].Step.Path);
        Assert.Equal(3, opening.Steps[2].Step.Seconds);
        Assert.Equal("Wide", opening.Steps[3].Step.ObsScene);
        Assert.Equal(@"c:\show\main-preset.bat", opening.Steps[4].Step.Path);
        Assert.Equal(1, opening.Steps[5].Step.Seconds);
        Assert.Equal("Host", opening.Steps[6].Step.ObsScene);

        Assert.Equal(ActionStepType.Skipped, opening.Steps[7].Step.Type);
        Assert.Contains("hotkey", opening.Steps[7].Step.Note, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(7, opening.ToActionSteps().Count(step => step.IsRunnable));
        Assert.Contains(opening.ToActionSteps(), step => !step.IsRunnable);
    }

    [Fact]
    public void Older_uuid_format_reads_Routine_and_RoutineAlt()
    {
        var result = StreamDeckProfileImporter.ImportManifestJson(OlderFormatManifest, "manifest.json", "Classic");
        var action = Assert.Single(result.MultiActions);
        Assert.Equal("Welcome", action.Title);
        Assert.Equal("Program", action.Steps[0].Step.ObsScene);
        Assert.Equal(@"c:\show\alt.bat", Assert.Single(action.AltSteps).Step.Path);
    }

    [Fact]
    public void Controllers_page_manifest_is_scanned()
    {
        var result = StreamDeckProfileImporter.ImportManifestJson(ControllersPageManifest, "page/manifest.json");
        var action = Assert.Single(result.MultiActions);
        Assert.Equal("SwitchCam", action.Title);
        Assert.Equal("Host", action.Steps[0].Step.ObsScene);
    }

    [Fact]
    public void Nested_profile_folder_manifests_are_found()
    {
        var root = Path.Combine(Path.GetTempPath(), "cuescript-sd-" + Guid.NewGuid().ToString("N"));
        try
        {
            var nested = Path.Combine(root, "ABC.sdProfile", "Profiles", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(nested);
            File.WriteAllText(Path.Combine(nested, "manifest.json"), ControllersPageManifest);
            var result = StreamDeckProfileImporter.ImportFromFolder(root);
            Assert.Contains(result.ManifestsRead, path => path.EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase));
            Assert.Equal("SwitchCam", Assert.Single(result.MultiActions).Title);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Empty_folder_returns_no_multi_actions_and_diagnostic_mentions_choose_folder()
    {
        var root = Path.Combine(Path.GetTempPath(), "cuescript-sd-empty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var result = StreamDeckProfileImporter.ImportFromFolder(root);
            Assert.Empty(result.MultiActions);
            var dump = result.FormatDiagnosticDump();
            Assert.Contains("No multi-actions were found", dump, StringComparison.Ordinal);
            Assert.Contains("Choose folder", dump, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Delay_seconds_unit_is_honored()
    {
        var json = """
            {
              "Actions": {
                "0,0": {
                  "UUID": "com.elgato.streamdeck.multiactions.routine",
                  "Name": "Timed",
                  "Settings": {
                    "Routine": [
                      { "UUID": "com.elgato.streamdeck.multiactions.delay", "Settings": { "delay": 2, "unit": "seconds" } }
                    ]
                  }
                }
              }
            }
            """;
        var result = StreamDeckProfileImporter.ImportManifestJson(json);
        Assert.Equal(2, Assert.Single(result.MultiActions).Steps[0].Step.Seconds);
    }

    [Fact]
    public void Diagnostic_dump_includes_titles_and_raw_settings()
    {
        var result = StreamDeckProfileImporter.ImportManifestJson(V2OpeningManifest, "show/manifest.json");
        result.RootsSearched.Add(@"C:\Users\Operator\AppData\Roaming\Elgato\StreamDeck\ProfilesV2");
        var dump = result.FormatDiagnosticDump();
        Assert.Contains("Opening", dump, StringComparison.Ordinal);
        Assert.Contains("wide-preset.bat", dump, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("com.elgato.streamdeck.system.hotkey", dump, StringComparison.Ordinal);
        Assert.Contains("Settings:", dump, StringComparison.Ordinal);
    }

    [Fact]
    public void Private_profile_folder_imports_routine_multi_actions_when_present()
    {
        // A private profile can live in the gitignored fixtures folder. Skip when it is absent.
        if (PrivateFixtureDirectory() is not string folder)
        {
            return;
        }

        var result = StreamDeckProfileImporter.ImportFromFolder(folder);
        AssertRoutineShape(result);
        Assert.Contains(result.Warnings, warning => warning.Contains("powerpoint", StringComparison.OrdinalIgnoreCase)
                                                  || warning.Contains("page.", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.MultiActions, action => action.Notes.Exists(note =>
            note.Contains("Single key", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Private_profile_zip_imports_when_present()
    {
        if (PrivateFixtureDirectory() is not string folder)
        {
            return;
        }

        var zip = Directory.GetFiles(folder, "*.streamDeckProfile").FirstOrDefault();
        if (zip is null)
        {
            return;
        }

        var result = StreamDeckProfileImporter.ImportFromPath(zip);
        AssertRoutineShape(result);
    }

    private static string? PrivateFixtureDirectory()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "fixtures", "streamdeck-church");
        return Directory.Exists(dir) ? dir : null;
    }

    private static void AssertRoutineShape(StreamDeckImportResult result)
    {
        var routines = result.MultiActions
            .Where(action => action.ActionType.Contains("multiactions.routine", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.True(routines.Count >= 5, "Expected at least five routine multi-actions, found " + routines.Count);
        Assert.Contains(routines, action => action.Steps.Exists(step => step.Step.Type == ActionStepType.Obs));
        Assert.Contains(routines, action => action.Steps.Exists(step => step.Step.Type == ActionStepType.Open));
        Assert.Contains(routines, action => action.Steps.Exists(step => step.Step.Type == ActionStepType.Delay));
    }
}
