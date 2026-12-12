using System.Text.Json.Nodes;

namespace CueScript.Tests;

public class ImageBoardTests
{
    [Fact]
    public void Board_round_trips_through_json_with_the_documented_property_names()
    {
        var board = new ImageBoard
        {
            ImagePath = @"C:\show\cover.png",
            Sketch = new BoardSketchSettings { Darkness = 70, ShowOriginal = true },
            Zones =
            [
                new BoardZone { Name = "Welcome", ScriptWord = "Welcome", Rect = new BoardRect(0.1, 0.2, 0.3, 0.25) },
                new BoardZone { Name = "Silent", ScriptWord = null, Rect = new BoardRect(0.6, 0.6, 0.2, 0.1) }
            ]
        };

        var json = ImageBoardStore.ToJson(board);
        var reread = ImageBoardStore.Parse(json);

        Assert.Equal(ImageBoard.CurrentVersion, reread.Version);
        Assert.Equal(@"C:\show\cover.png", reread.ImagePath);
        Assert.Equal(70, reread.Sketch.Darkness);
        Assert.True(reread.Sketch.ShowOriginal);
        Assert.Equal(2, reread.Zones.Count);
        Assert.Equal("Welcome", reread.Zones[0].Name);
        Assert.Equal("Welcome", reread.Zones[0].ScriptWord);
        Assert.Equal(new BoardRect(0.1, 0.2, 0.3, 0.25), reread.Zones[0].Rect);
        Assert.Null(reread.Zones[1].ScriptWord);
        Assert.Equal(new BoardRect(0.6, 0.6, 0.2, 0.1), reread.Zones[1].Rect);

        var root = JsonNode.Parse(json)!.AsObject();
        Assert.Equal(@"C:\show\cover.png", root["imagePath"]!.GetValue<string>());
        Assert.Equal(70, root["sketch"]!["darkness"]!.GetValue<int>());
        var rect = root["zones"]![0]!["rect"]!;
        Assert.Equal(0.1, rect["x"]!.GetValue<double>(), precision: 9);
        Assert.Equal(0.25, rect["height"]!.GetValue<double>(), precision: 9);
        Assert.Null(root["zones"]![1]!["scriptWord"]);
    }

    [Fact]
    public void Missing_fields_take_defaults_and_bad_zones_are_repaired()
    {
        var board = ImageBoardStore.Parse("""
            {
              "zones": [
                { "name": "  ", "scriptWord": "  Song  ", "rect": { "x": -1, "y": 0.5, "width": 3, "height": 0.001 } },
                { "name": "song", "rect": { "x": 0.2, "y": 0.2, "width": 0.1, "height": 0.1 } },
                { "name": "Song", "scriptWord": "" }
              ]
            }
            """, minZoneSize: 0.05);

        Assert.Null(board.ImagePath);
        Assert.Equal(BoardSketchSettings.FallbackDarkness, board.Sketch.Darkness);
        Assert.False(board.Sketch.ShowOriginal);
        Assert.Equal(3, board.Zones.Count);

        Assert.Equal("Zone 1", board.Zones[0].Name);
        Assert.Equal("Song", board.Zones[0].ScriptWord);
        Assert.Equal(0.0, board.Zones[0].Rect.X, precision: 9);
        Assert.Equal(1.0, board.Zones[0].Rect.Width, precision: 9);
        Assert.Equal(0.05, board.Zones[0].Rect.Height, precision: 9);

        Assert.Equal("song", board.Zones[1].Name);
        Assert.Equal("Song (2)", board.Zones[2].Name);
        Assert.Null(board.Zones[2].ScriptWord);
    }

    [Fact]
    public void Darkness_is_clamped_to_the_slider_range()
    {
        var board = ImageBoardStore.Parse("""{ "sketch": { "darkness": 900 } }""");

        Assert.Equal(BoardSketchSettings.MaxDarkness, board.Sketch.Darkness);
    }

    [Fact]
    public void Unreadable_board_json_is_reported_as_invalid_data()
    {
        var ex = Assert.Throws<InvalidDataException>(() => ImageBoardStore.Parse("{ not json"));

        Assert.Contains("image board", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Save_then_load_round_trips_on_disk()
    {
        var folder = Path.Combine(Path.GetTempPath(), "cuescript-board-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "nested", ImageBoardStore.DefaultFileName);
        try
        {
            var board = new ImageBoard
            {
                ImagePath = "pic.jpg",
                Zones = [new BoardZone { Name = "A", ScriptWord = "Begin", Rect = new BoardRect(0.1, 0.1, 0.5, 0.5) }]
            };

            ImageBoardStore.Save(path, board);
            var loaded = ImageBoardStore.Load(path);

            Assert.True(File.Exists(path));
            Assert.Equal("pic.jpg", loaded.ImagePath);
            Assert.Equal("Begin", Assert.Single(loaded.Zones).ScriptWord);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void Relative_image_paths_resolve_next_to_the_board_file()
    {
        var board = new ImageBoard { ImagePath = "images/cover.png" };
        var boardPath = Path.Combine(Path.GetTempPath(), "boards", ImageBoardStore.DefaultFileName);

        var resolved = ImageBoardStore.ResolveImagePath(board, boardPath);

        Assert.Equal(Path.GetFullPath(Path.Combine(Path.GetTempPath(), "boards", "images", "cover.png")), resolved);
        Assert.Null(ImageBoardStore.ResolveImagePath(new ImageBoard(), boardPath));
    }

    [Fact]
    public void Zone_names_are_unique_without_regard_to_case()
    {
        var zones = new List<BoardZone>
        {
            new() { Name = "Zone 1" },
            new() { Name = "zone 2" }
        };

        Assert.Equal("Zone 3", BoardZones.NextName(zones));
        Assert.Equal("ZONE 1 (2)", BoardZones.UniqueName(zones, "ZONE 1", exceptIndex: 1));
        Assert.Equal("Zone 1", BoardZones.UniqueName(zones, "Zone 1", exceptIndex: 0));
        Assert.Equal(1, BoardZones.FindByName(zones, "  ZONE 2 "));
        Assert.Null(BoardZones.FindByName(zones, ""));
    }

    [Fact]
    public void Script_names_list_begin_end_then_triggers_and_resolve_case_insensitively()
    {
        var begin = new TriggerMapping { Word = "Begin" };
        var end = new TriggerMapping { Word = "End" };
        var triggers = new List<TriggerMapping>
        {
            new() { Word = "Welcome" },
            new() { Word = "  " },
            new() { Word = "Break" }
        };

        Assert.Equal(new[] { "Begin", "End", "Welcome", "Break" }, BoardScripts.Names(triggers, begin, end));

        var welcome = BoardScripts.Find(triggers, begin, end, " welcome ");
        Assert.NotNull(welcome);
        Assert.Same(triggers[0], welcome!.Mapping);
        Assert.Equal(0, welcome.TriggerIndex);

        var brk = BoardScripts.Find(triggers, begin, end, "BREAK");
        Assert.Equal(2, brk!.TriggerIndex);

        Assert.Same(end, BoardScripts.Find(triggers, begin, end, "end")!.Mapping);
        Assert.Null(BoardScripts.Find(triggers, begin, end, "Missing"));
        Assert.Null(BoardScripts.Find(triggers, begin, end, null));
    }

    [Fact]
    public void Board_settings_in_config_round_trip_and_normalize()
    {
        var config = AppConfig.LoadFromJson("""
            {
              "imageBoardPath": "  C:\\show\\image-board.json  ",
              "board": {
                "sketchMaxDimension": 1200,
                "sketchBlurRadius": 999,
                "defaultDarkness": -5,
                "maxInkGain": 0,
                "minZoneSize": 0.9,
                "handlePixels": 100,
                "placeholderWidth": 0
              }
            }
            """);

        Assert.Equal(@"C:\show\image-board.json", config.ImageBoardPath);
        Assert.Equal(1200, config.Board.SketchMaxDimension);
        Assert.Equal(64, config.Board.SketchBlurRadius);
        Assert.Equal(0, config.Board.DefaultDarkness);
        Assert.Equal(BoardSettings.DefaultMaxInkGain, config.Board.MaxInkGain);
        Assert.Equal(0.5, config.Board.MinZoneSize);
        Assert.Equal(24, config.Board.HandlePixels);
        Assert.Equal(BoardSettings.DefaultPlaceholderWidth, config.Board.PlaceholderWidth);

        var reread = AppConfig.LoadFromJson(config.ToJson());
        Assert.Equal(config.Board.SketchBlurRadius, reread.Board.SketchBlurRadius);
        Assert.Equal(config.ImageBoardPath, reread.ImageBoardPath);
    }

    [Fact]
    public void Board_settings_keep_their_defaults_when_the_section_is_missing()
    {
        var config = AppConfig.LoadFromJson("{}");

        Assert.Null(config.ImageBoardPath);
        Assert.Equal(BoardSettings.DefaultSketchMaxDimension, config.Board.SketchMaxDimension);
        Assert.Equal(BoardSettings.DefaultSketchBlurRadius, config.Board.SketchBlurRadius);
        Assert.Equal(BoardSketchSettings.FallbackDarkness, config.Board.DefaultDarkness);
        Assert.Equal(BoardSettings.DefaultSaveDelayMilliseconds, config.Board.SaveDelayMilliseconds);
    }

    [Fact]
    public void Wireframe_flag_round_trips_in_the_board_file()
    {
        var board = new ImageBoard { Sketch = new BoardSketchSettings { ShowWireframe = true } };

        var json = ImageBoardStore.ToJson(board);
        var reread = ImageBoardStore.Parse(json);

        Assert.True(reread.Sketch.ShowWireframe);
        Assert.True(JsonNode.Parse(json)!["sketch"]!["showWireframe"]!.GetValue<bool>());
        Assert.False(ImageBoardStore.Parse("{}").Sketch.ShowWireframe);
    }

    [Fact]
    public void Wireframe_and_focus_tunables_normalize_to_safe_values()
    {
        var config = AppConfig.LoadFromJson("""
            {
              "board": {
                "wireframeColor": "not-a-color",
                "wireframeAlpha": 999,
                "wireframeThickness": -2,
                "wireframeDashed": true,
                "focusColor": "#f5a623",
                "focusThickness": 100,
                "navigationCrossWeight": -1
              }
            }
            """);

        Assert.Equal(BoardSettings.DefaultWireframeColor, config.Board.WireframeColor);
        Assert.Equal(255, config.Board.WireframeAlpha);
        Assert.Equal(BoardSettings.DefaultWireframeThickness, config.Board.WireframeThickness);
        Assert.True(config.Board.WireframeDashed);
        Assert.Equal("#f5a623", config.Board.FocusColor);
        Assert.Equal(12, config.Board.FocusThickness);
        Assert.Equal(BoardSettings.DefaultNavigationCrossWeight, config.Board.NavigationCrossWeight);
    }

    [Theory]
    [InlineData("#000000", true)]
    [InlineData("#AbCdEf", true)]
    [InlineData("000000", false)]
    [InlineData("#12345", false)]
    [InlineData("#1234567", false)]
    [InlineData("#GGGGGG", false)]
    [InlineData(null, false)]
    public void Hex_colors_are_six_digits_with_a_hash(string? text, bool expected)
    {
        Assert.Equal(expected, BoardSettings.IsHexColor(text));
    }
}
