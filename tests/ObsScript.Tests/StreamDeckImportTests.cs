namespace ObsScript.Tests;

public class StreamDeckImportTests
{
    // Best-guess V2/V3 page manifest: ActionID is the type, children live in Settings.Routine.
    // Delay is milliseconds. Open uses Settings.path. OBS scene uses Settings.sceneName.
    private const string V2OpeningManifest = """
        {
          "Name": "Balcony",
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
                    "Settings": { "sceneName": "turn to audience cam" }
                  },
                  {
                    "ActionID": "com.elgato.streamdeck.system.open",
                    "Settings": { "path": "c:\\camera\\frontcampos0.bat", "openInBrowser": false }
                  },
                  {
                    "ActionID": "com.elgato.streamdeck.multiactions.delay",
                    "Settings": { "Delay": 3000 }
                  },
                  {
                    "UUID": "com.elgato.obsstudio.scene",
                    "Settings": { "scene": "turn to audience cam" }
                  },
                  {
                    "UUID": "com.elgato.streamdeck.system.open",
                    "Settings": { "path": "c:\\camera\\MainPos6.bat" }
                  },
                  {
                    "UUID": "com.elgato.streamdeck.multiactions.delay",
                    "Settings": { "Delay": 1000 }
                  },
                  {
                    "ActionID": "com.elgato.obsstudio.scene",
                    "Settings": { "sceneName": "Speaker" }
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
                  { "UUID": "com.elgato.obsstudio.scene", "Settings": { "sceneName": "Worship" } }
                ],
                "RoutineAlt": [
                  { "UUID": "com.elgato.streamdeck.system.open", "Settings": { "path": "c:\\camera\\alt.bat" } }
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
                      { "UUID": "com.elgato.obsstudio.scene", "Settings": { "SceneName": "Speaker" } }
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
        var result = StreamDeckProfileImporter.ImportManifestJson(V2OpeningManifest, @"C:\fake\Balcony.sdProfile\manifest.json");
        var opening = Assert.Single(result.MultiActions);
        Assert.Equal("Opening", opening.Title);
        Assert.Equal(8, opening.Steps.Count);

        Assert.Equal(ActionStepType.Obs, opening.Steps[0].Step.Type);
        Assert.Equal("turn to audience cam", opening.Steps[0].Step.ObsScene);
        Assert.Equal(@"c:\camera\frontcampos0.bat", opening.Steps[1].Step.Path);
        Assert.Equal(3, opening.Steps[2].Step.Seconds);
        Assert.Equal("turn to audience cam", opening.Steps[3].Step.ObsScene);
        Assert.Equal(@"c:\camera\MainPos6.bat", opening.Steps[4].Step.Path);
        Assert.Equal(1, opening.Steps[5].Step.Seconds);
        Assert.Equal("Speaker", opening.Steps[6].Step.ObsScene);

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
        Assert.Equal("Worship", action.Steps[0].Step.ObsScene);
        Assert.Equal(@"c:\camera\alt.bat", Assert.Single(action.AltSteps).Step.Path);
    }

    [Fact]
    public void Controllers_page_manifest_is_scanned()
    {
        var result = StreamDeckProfileImporter.ImportManifestJson(ControllersPageManifest, "page/manifest.json");
        var action = Assert.Single(result.MultiActions);
        Assert.Equal("SwitchCam", action.Title);
        Assert.Equal("Speaker", action.Steps[0].Step.ObsScene);
    }

    [Fact]
    public void Nested_profile_folder_manifests_are_found()
    {
        var root = Path.Combine(Path.GetTempPath(), "obsscript-sd-" + Guid.NewGuid().ToString("N"));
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
        var root = Path.Combine(Path.GetTempPath(), "obsscript-sd-empty-" + Guid.NewGuid().ToString("N"));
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
        var result = StreamDeckProfileImporter.ImportManifestJson(V2OpeningManifest, "balcony/manifest.json");
        result.RootsSearched.Add(@"C:\Users\Alan\AppData\Roaming\Elgato\StreamDeck\ProfilesV2");
        var dump = result.FormatDiagnosticDump();
        Assert.Contains("Opening", dump, StringComparison.Ordinal);
        Assert.Contains("frontcampos0.bat", dump, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("com.elgato.streamdeck.system.hotkey", dump, StringComparison.Ordinal);
        Assert.Contains("Settings:", dump, StringComparison.Ordinal);
    }

    [Fact]
    public void Real_church_profile_page2_imports_all_five_multi_actions_from_extracted_manifests()
    {
        // The real church profile is private and kept out of git; skip when it is absent.
        if (ChurchFixtureDirectory() is not string folder)
        {
            return;
        }

        var result = StreamDeckProfileImporter.ImportFromFolder(folder);
        AssertPage2MultiActions(result);
        Assert.Contains(result.Warnings, warning => warning.Contains("powerpoint", StringComparison.OrdinalIgnoreCase)
                                                  || warning.Contains("page.", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.MultiActions, action => action.Notes.Exists(note =>
            note.Contains("Single key", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Real_church_profile_page2_imports_all_five_multi_actions_from_streamDeckProfile_zip()
    {
        if (ChurchFixtureDirectory() is not string folder)
        {
            return;
        }

        var zip = Path.Combine(folder, "Church.streamDeckProfile");
        Assert.True(File.Exists(zip), zip);
        var result = StreamDeckProfileImporter.ImportFromPath(zip);
        AssertPage2MultiActions(result);
    }

    private static string? ChurchFixtureDirectory()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "fixtures", "streamdeck-church");
        return Directory.Exists(dir) ? dir : null;
    }

    private static void AssertPage2MultiActions(StreamDeckImportResult result)
    {
        var opening = RequireAction(result, "Opening");
        Assert.Equal(7, opening.Steps.Count);
        AssertProgram(opening, 0, "Front Camera");
        AssertOpen(opening, 1, @"C:\camera\FrontCamPos0.bat");
        AssertDelay(opening, 2, 3);
        AssertProgram(opening, 3, "Front Camera");
        AssertOpen(opening, 4, @"C:\camera\MainPos6.bat");
        AssertDelay(opening, 5, 1);
        AssertProgram(opening, 6, "Main Camera");

        var music = RequireAction(result, "Music");
        Assert.Equal(7, music.Steps.Count);
        AssertProgram(music, 0, "Main Camera");
        AssertOpen(music, 1, @"C:\camera\FrontCamPos0.bat");
        AssertDelay(music, 2, 3);
        AssertProgram(music, 3, "Front Camera");
        AssertOpen(music, 4, @"C:\camera\MainPos3.bat");
        AssertDelay(music, 5, 2);
        AssertProgram(music, 6, "Main w/ PP");

        var greetings = RequireAction(result, "Greetings");
        Assert.Equal(11, greetings.Steps.Count);
        AssertProgram(greetings, 0, "Main Camera");
        AssertOpen(greetings, 1, @"C:\camera\FrontCamPos0.bat");
        AssertDelay(greetings, 2, 3);
        AssertProgram(greetings, 3, "Front Camera");
        AssertOpen(greetings, 4, @"C:\camera\SideCam10.bat");
        AssertDelay(greetings, 5, 3);
        AssertOpen(greetings, 6, @"C:\camera\MainPos8.bat");
        AssertProgram(greetings, 7, "Side Camera");
        AssertOpen(greetings, 8, @"C:\camera\slowleftpanSide.bat");
        AssertDelay(greetings, 9, 30);
        AssertProgram(greetings, 10, "Main Camera");

        var sermonRight = RequireAction(result, "Sermon Right");
        Assert.Equal(11, sermonRight.Steps.Count);
        AssertProgram(sermonRight, 0, "Main Camera");
        AssertOpen(sermonRight, 1, @"C:\camera\FrontCamPos0.bat");
        AssertDelay(sermonRight, 2, 3);
        AssertProgram(sermonRight, 3, "Front Camera");
        AssertOpen(sermonRight, 4, @"C:\camera\FocusCamSermon.bat");
        AssertDelay(sermonRight, 5, 3);
        AssertProgram(sermonRight, 6, "Main Camera");
        AssertDelay(sermonRight, 7, 1);
        AssertPreview(sermonRight, 8, "Main w/ side screen");
        AssertDelay(sermonRight, 9, 10);
        AssertProgram(sermonRight, 10, "Main w/ side screen");

        var sermonCenter = RequireAction(result, "Sermon Center");
        Assert.Equal(11, sermonCenter.Steps.Count);
        AssertProgram(sermonCenter, 0, "Main Camera");
        AssertOpen(sermonCenter, 1, @"C:\camera\FrontCamPos0.bat");
        AssertDelay(sermonCenter, 2, 3);
        AssertProgram(sermonCenter, 3, "Front Camera");
        AssertOpen(sermonCenter, 4, @"C:\camera\FocusCamCenterSermon.bat");
        AssertDelay(sermonCenter, 5, 1);
        AssertProgram(sermonCenter, 6, "Main Camera");
        AssertDelay(sermonCenter, 7, 1);
        AssertPreview(sermonCenter, 8, "Main w/ center screen");
        AssertDelay(sermonCenter, 9, 10);
        AssertProgram(sermonCenter, 10, "Main w/ center screen");
    }

    private static StreamDeckMultiAction RequireAction(StreamDeckImportResult result, string title)
    {
        var matches = result.MultiActions
            .Where(action => string.Equals(action.Title, title, StringComparison.Ordinal)
                             && action.ActionType.Contains("multiactions.routine", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.True(matches.Count == 1, "Expected one “" + title + "” multi-action, found " + matches.Count +
                    ". All titles: " + string.Join(", ", result.MultiActions.Select(action => action.Title + " [" + action.ActionType + "/" + action.Steps.Count + "]")));
        return matches[0];
    }

    private static void AssertProgram(StreamDeckMultiAction action, int index, string scene)
    {
        var step = action.Steps[index].Step;
        Assert.Equal(ActionStepType.Obs, step.Type);
        Assert.Equal(ObsActionType.SetCurrentProgramScene, step.ObsAction);
        Assert.Equal(scene, step.ObsScene);
    }

    private static void AssertPreview(StreamDeckMultiAction action, int index, string scene)
    {
        var step = action.Steps[index].Step;
        Assert.Equal(ActionStepType.Obs, step.Type);
        Assert.Equal(ObsActionType.SetCurrentPreviewScene, step.ObsAction);
        Assert.Equal(scene, step.ObsScene);
    }

    private static void AssertOpen(StreamDeckMultiAction action, int index, string path)
    {
        var step = action.Steps[index].Step;
        Assert.Equal(ActionStepType.Open, step.Type);
        Assert.Equal(path, step.Path);
        Assert.False(step.Path!.StartsWith('"'), step.Path);
    }

    private static void AssertDelay(StreamDeckMultiAction action, int index, double seconds)
    {
        var step = action.Steps[index].Step;
        Assert.Equal(ActionStepType.Delay, step.Type);
        Assert.Equal(seconds, step.Seconds);
    }
}
