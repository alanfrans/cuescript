namespace ObsScript.Tests;

public class BeginEndTests
{
    private static readonly DateTime T0 = new(2026, 12, 5, 16, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void LoadLines_with_bookends_puts_Begin_first_and_End_last_without_duplicating()
    {
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(3) };
        session.LoadLines(
            ["Welcome", "Song #142", "Begin", "End"],
            triggers: null,
            includeBookends: true);

        Assert.Equal(6, session.Lines.Count);
        Assert.Equal("Begin", session.Lines[0].Text);
        Assert.Equal(ServiceLineKind.Begin, session.Lines[0].Kind);
        Assert.True(session.Lines[0].IsBookend);
        Assert.Equal("Welcome", session.Lines[1].Text);
        Assert.Equal(ServiceLineKind.Item, session.Lines[1].Kind);
        Assert.Equal("Song #142", session.Lines[2].Text);
        Assert.Equal("Begin", session.Lines[3].Text);
        Assert.Equal(ServiceLineKind.Item, session.Lines[3].Kind);
        Assert.Equal("End", session.Lines[4].Text);
        Assert.Equal(ServiceLineKind.Item, session.Lines[4].Kind);
        Assert.Equal("End", session.Lines[5].Text);
        Assert.Equal(ServiceLineKind.End, session.Lines[5].Kind);
        Assert.True(session.Lines[5].IsBookend);
        Assert.Equal(1, session.Lines.Count(line => line.Kind == ServiceLineKind.Begin));
        Assert.Equal(1, session.Lines.Count(line => line.Kind == ServiceLineKind.End));
        Assert.Null(session.CurrentIndex);
    }

    [Fact]
    public void Bulletin_parser_does_not_inject_Begin_or_End()
    {
        var document = BulletinParser.Parse("""
            TITLE: Test
            Welcome
            Song #142
            """, "memory");
        Assert.DoesNotContain(document.Lines, line => line.Equals("Begin", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(document.Lines, line => line.Equals("End", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Welcome", document.Lines[0]);
    }

    [Fact]
    public void Navigation_reaches_Begin_before_the_first_item_and_End_after_the_last()
    {
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(3) };
        session.LoadLines(["Welcome", "Message"], includeBookends: true);

        Assert.True(session.MoveBy(1, T0));
        Assert.Equal(0, session.CurrentIndex);
        Assert.Equal(ServiceLineKind.Begin, session.CurrentLine!.Kind);

        session.MoveBy(1, T0 + TimeSpan.FromSeconds(1));
        Assert.Equal("Welcome", session.CurrentLine!.Text);
        session.MoveBy(1, T0 + TimeSpan.FromSeconds(2));
        Assert.Equal("Message", session.CurrentLine!.Text);
        session.MoveBy(1, T0 + TimeSpan.FromSeconds(3));
        Assert.Equal(ServiceLineKind.End, session.CurrentLine!.Kind);
        Assert.Equal(session.Lines.Count - 1, session.CurrentIndex);

        session.MoveBy(1, T0 + TimeSpan.FromSeconds(4));
        Assert.Equal(ServiceLineKind.End, session.CurrentLine!.Kind);

        session.MoveBy(-1, T0 + TimeSpan.FromSeconds(5));
        Assert.Equal("Message", session.CurrentLine!.Text);
        session.MoveBy(-3, T0 + TimeSpan.FromSeconds(6));
        Assert.Equal(ServiceLineKind.Begin, session.CurrentLine!.Kind);
    }

    [Fact]
    public void Bookends_use_configured_steps_and_the_same_dwell_delay()
    {
        var begin = new TriggerMapping
        {
            Word = "Begin",
            Steps = [AppConfig.SceneStep("Front Camera")]
        };
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(3) };
        session.LoadLines(["Welcome"], new List<TriggerMapping>(), includeBookends: true, begin, end: null);

        Assert.True(session.Lines[0].HasAction);
        Assert.False(session.Lines[1].HasAction);
        Assert.False(session.Lines[2].HasAction);

        session.Select(0, T0);
        Assert.False(session.Tick(T0 + TimeSpan.FromSeconds(2.9)));
        Assert.Equal(0, session.Lines[0].RunCount);
        Assert.True(session.Tick(T0 + TimeSpan.FromSeconds(3)));
        Assert.Equal(1, session.Lines[0].RunCount);
    }

    [Fact]
    public void Reload_keeps_a_single_Begin_and_End_around_the_new_items()
    {
        var session = new ServiceSession();
        session.LoadLines(["A"], includeBookends: true);
        session.LoadLines(["B", "C"], includeBookends: true);
        Assert.Equal(new[] { "Begin", "B", "C", "End" }, session.Lines.Select(line => line.Text).ToArray());
        Assert.Equal(ServiceLineKind.Begin, session.Lines[0].Kind);
        Assert.Equal(ServiceLineKind.End, session.Lines[3].Kind);
    }

    [Fact]
    public void Old_config_without_begin_or_end_fields_migrates_to_empty_bookends()
    {
        var config = AppConfig.LoadFromJson("""
            {
              "triggers": [
                { "word": "Song", "scriptPath": "scripts/example-song.ps1" }
              ]
            }
            """);
        Assert.Equal("Begin", config.Begin.Word);
        Assert.Equal("End", config.End.Word);
        Assert.False(config.Begin.HasAction);
        Assert.False(config.End.HasAction);
        Assert.Empty(config.Begin.Steps);
        Assert.Empty(config.End.Steps);
    }

    [Fact]
    public void Begin_and_End_steps_round_trip_in_json()
    {
        var config = AppConfig.LoadFromJson("""
            {
              "begin": {
                "steps": [
                  { "type": "Obs", "obsAction": "SetCurrentProgramScene", "obsScene": "Front Camera" }
                ]
              },
              "end": {
                "steps": [
                  { "type": "Open", "path": "C:\\camera\\MainPos6.bat" }
                ],
                "altSteps": [
                  { "type": "Delay", "seconds": 1 }
                ]
              },
              "triggers": []
            }
            """);
        Assert.Equal("Front Camera", Assert.Single(config.Begin.Steps).ObsScene);
        Assert.Equal(@"C:\camera\MainPos6.bat", Assert.Single(config.End.Steps).Path);
        Assert.True(config.End.HasAltScript);
        Assert.Equal(1, config.End.AltSteps[0].Seconds);

        var reloaded = AppConfig.LoadFromJson(config.ToJson());
        Assert.Equal("Begin", reloaded.Begin.Word);
        Assert.Equal("End", reloaded.End.Word);
        Assert.Equal("Front Camera", reloaded.Begin.Steps[0].ObsScene);
        Assert.Equal(@"C:\camera\MainPos6.bat", reloaded.End.Steps[0].Path);
        Assert.Equal(1, reloaded.End.AltSteps[0].Seconds);
    }

    [Fact]
    public void Empty_bookends_have_no_action_until_configured()
    {
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(1) };
        session.LoadLines(["Welcome"], includeBookends: true);
        Assert.False(session.Lines[0].HasAction);
        Assert.False(session.Lines[0].HasAlt);
        Assert.False(session.Lines[2].HasAction);
        session.Select(0, T0);
        Assert.True(session.Tick(T0 + TimeSpan.FromSeconds(1)));
        Assert.Equal(0, session.Lines[0].RunCount);
        Assert.True(session.Lines[0].IsVisited);
    }
}
