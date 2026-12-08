namespace CueScript.Tests;

public class AltOptionTests
{
    private static readonly DateTime T0 = new(2026, 12, 5, 14, 0, 0, DateTimeKind.Utc);

    private static List<TriggerMapping> TriggersWithAlt() =>
    [
        new TriggerMapping
        {
            Word = "Song",
            Command = "Write-Output main",
            AltCommand = "Write-Output alt",
            FirstOfSeries = true
        },
        new TriggerMapping
        {
            Word = "Prayer",
            Command = "Write-Output prayer"
        }
    ];

    private static ServiceSession Session()
    {
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(3) };
        session.LoadLines(
            [
                "Song #142 Worthy, You Are Worthy",
                "Song #175 O Come, O Come Emmanuel",
                "Prayer"
            ],
            TriggersWithAlt());
        return session;
    }

    [Fact]
    public void First_song_has_Alt_and_later_songs_in_the_series_do_not()
    {
        var session = Session();
        Assert.True(session.Lines[0].HasAlt);
        Assert.True(session.Lines[0].HasAction);
        Assert.False(session.Lines[1].HasAlt);
        Assert.False(session.Lines[1].HasAction);
        Assert.True(session.Lines[1].ScriptSuppressed);
        Assert.False(session.Lines[2].HasAlt);
        Assert.True(session.Lines[2].HasAction);
    }

    [Fact]
    public void Right_selects_Alt_and_Left_returns_to_Main_without_running_if_the_delay_has_not_elapsed()
    {
        var session = Session();
        var commits = 0;
        session.Committed += (_, _) => commits++;

        session.Select(0, T0);
        Assert.Equal(LineOption.Main, session.Lines[0].SelectedOption);
        Assert.True(session.MoveOption(1, T0 + TimeSpan.FromSeconds(1)));
        Assert.Equal(LineOption.Alt, session.Lines[0].SelectedOption);
        session.Tick(T0 + TimeSpan.FromSeconds(3.9));
        Assert.Equal(0, commits);
        Assert.True(session.MoveOption(-1, T0 + TimeSpan.FromSeconds(4)));
        Assert.Equal(LineOption.Main, session.Lines[0].SelectedOption);
        session.Tick(T0 + TimeSpan.FromSeconds(6.9));
        Assert.Equal(0, commits);
        Assert.Equal(0, session.Lines[0].RunCount);
        Assert.Equal(0, session.Lines[0].AltRunCount);
        Assert.False(session.Lines[0].IsVisited);
    }

    [Fact]
    public void Sitting_on_Alt_for_the_delay_runs_only_the_Alt_script()
    {
        var session = Session();
        LineOption? option = null;
        session.Committed += (_, e) => option = e.Option;

        session.Select(0, T0);
        session.MoveOption(1, T0 + TimeSpan.FromSeconds(1));
        Assert.True(session.Tick(T0 + TimeSpan.FromSeconds(4)));

        Assert.Equal(LineOption.Alt, option);
        Assert.Equal(0, session.Lines[0].RunCount);
        Assert.Equal(1, session.Lines[0].AltRunCount);
        Assert.True(session.Lines[0].ShowAltCount);
        Assert.False(session.Lines[0].ShowCount);
        Assert.True(session.Lines[0].AltVisited);
        Assert.True(session.Lines[0].IsVisited);
        Assert.False(session.Lines[0].MainVisited);
    }

    [Fact]
    public void Returning_to_Main_and_waiting_runs_the_main_action_again_even_if_it_already_ran()
    {
        var session = Session();
        var options = new List<LineOption>();
        session.Committed += (_, e) => options.Add(e.Option);

        session.Select(0, T0);
        session.Tick(T0 + TimeSpan.FromSeconds(3));
        Assert.Equal(1, session.Lines[0].RunCount);

        session.MoveOption(1, T0 + TimeSpan.FromSeconds(4));
        session.Tick(T0 + TimeSpan.FromSeconds(7));
        Assert.Equal(1, session.Lines[0].AltRunCount);

        session.MoveOption(-1, T0 + TimeSpan.FromSeconds(8));
        session.Tick(T0 + TimeSpan.FromSeconds(11));

        Assert.Equal(new[] { LineOption.Main, LineOption.Alt, LineOption.Main }, options);
        Assert.Equal(2, session.Lines[0].RunCount);
        Assert.Equal(1, session.Lines[0].AltRunCount);
        Assert.True(session.Lines[0].MainVisited);
        Assert.True(session.Lines[0].AltVisited);
    }

    [Fact]
    public void Right_on_a_line_without_Alt_does_nothing_and_does_not_restart_the_delay()
    {
        var session = Session();
        session.Select(2, T0);
        Assert.False(session.Lines[2].HasAlt);
        Assert.False(session.MoveOption(1, T0 + TimeSpan.FromSeconds(1)));
        Assert.Equal(LineOption.Main, session.Lines[2].SelectedOption);
        Assert.True(session.Tick(T0 + TimeSpan.FromSeconds(3)));
        Assert.Equal(1, session.Lines[2].RunCount);
    }

    [Fact]
    public void Selecting_Alt_on_a_line_that_has_none_stays_on_Main()
    {
        var session = Session();
        session.Select(2, LineOption.Alt, T0);
        Assert.Equal(LineOption.Main, session.Lines[2].SelectedOption);
        Assert.True(session.IsPendingCommit);
    }

    [Fact]
    public void Up_and_Down_land_on_Main_and_cancel_a_pending_Alt()
    {
        var session = Session();
        var commits = 0;
        session.Committed += (_, _) => commits++;

        session.Select(0, T0);
        session.MoveOption(1, T0 + TimeSpan.FromSeconds(1));
        Assert.Equal(LineOption.Alt, session.Lines[0].SelectedOption);
        session.MoveBy(1, T0 + TimeSpan.FromSeconds(2));

        Assert.Equal(1, session.CurrentIndex);
        Assert.Equal(LineOption.Main, session.Lines[1].SelectedOption);
        Assert.Equal(LineOption.Main, session.Lines[0].SelectedOption);
        Assert.False(session.Lines[0].IsCurrent);
        Assert.False(session.Lines[0].IsVisited);
        session.Tick(T0 + TimeSpan.FromSeconds(5));
        // Line 1 is first-of-series suppressed, so the delay marks it visited with no count.
        Assert.Equal(1, commits);
        Assert.Equal(0, session.Lines[0].AltRunCount);
        Assert.Equal(0, session.Lines[1].RunCount);
        Assert.True(session.Lines[1].IsVisited);
    }

    [Fact]
    public void Down_at_the_last_line_does_not_restart_the_delay()
    {
        var session = Session();
        session.Select(2, T0);
        Assert.True(session.MoveBy(1, T0 + TimeSpan.FromSeconds(2)));
        Assert.Equal(2, session.CurrentIndex);
        Assert.Equal(LineOption.Main, session.Lines[2].SelectedOption);
        Assert.True(session.Tick(T0 + TimeSpan.FromSeconds(3)));
        Assert.Equal(1, session.Lines[2].RunCount);
    }

    [Fact]
    public void Old_config_without_alt_fields_has_no_Alt()
    {
        var config = AppConfig.LoadFromJson("""
            {
              "triggers": [
                { "word": "Song", "scriptPath": "scripts/example-song.ps1" }
              ]
            }
            """);
        Assert.False(config.Triggers[0].HasAltScript);
        Assert.Null(config.Triggers[0].AltScriptPath);
        Assert.Null(config.Triggers[0].AltCommand);

        var withAlt = AppConfig.LoadFromJson("""
            {
              "triggers": [
                { "word": "Song", "altScriptPath": "scripts/example-alt.ps1", "altCommand": "Write-Output alt" }
              ]
            }
            """);
        Assert.True(withAlt.Triggers[0].HasAltScript);
        var json = withAlt.ToJson();
        Assert.Contains("\"altScriptPath\": \"scripts/example-alt.ps1\"", json, StringComparison.Ordinal);
        var reloaded = AppConfig.LoadFromJson(json);
        Assert.Equal("scripts/example-alt.ps1", reloaded.Triggers[0].AltScriptPath);
    }
}
