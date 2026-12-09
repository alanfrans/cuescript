namespace CueScript.Tests;

public class TriggerMatcherTests
{
    private static List<TriggerMapping> Triggers(params string[] words) =>
        words.Select(word => new TriggerMapping { Word = word, Command = "Write-Output test" }).ToList();

    [Fact]
    public void Matches_case_insensitively()
    {
        var match = TriggerMatcher.Match("SONG #1 Opening Song", Triggers("Song"));
        Assert.NotNull(match);
        Assert.Equal("Song", match!.Word);
    }

    [Fact]
    public void Matches_whole_word_only()
    {
        Assert.Null(TriggerMatcher.Match("Songs of praise", Triggers("Song")));
        Assert.NotNull(TriggerMatcher.Match("Song of praise", Triggers("Song")));
    }

    [Fact]
    public void Matches_a_phrase_as_a_whole()
    {
        var triggers = Triggers("Team Leads", "Team");
        var match = TriggerMatcher.Match("Team Leads Greet One Another", triggers);
        Assert.NotNull(match);
        Assert.Equal("Team Leads", match!.Word);
    }

    [Fact]
    public void Normalizes_typographic_apostrophes()
    {
        var line = "Team\u2019s Notes";
        var match = TriggerMatcher.Match(line, Triggers("Team's Notes"));
        Assert.NotNull(match);
        Assert.Equal("Team's Notes", match!.Word);
    }

    [Fact]
    public void First_trigger_in_config_order_wins()
    {
        var triggers = Triggers("Song", "Opening");
        var match = TriggerMatcher.Match("Song #1 Opening Song", triggers);
        Assert.NotNull(match);
        Assert.Equal("Song", match!.Word);
        Assert.Equal(0, match.TriggerIndex);
    }

    [Fact]
    public void Later_trigger_is_used_when_the_first_does_not_match()
    {
        var triggers = Triggers("Scripture", "Message", "Sermon");
        var match = TriggerMatcher.Match(
            "Message: Sample Topic (part 1)",
            triggers);
        Assert.NotNull(match);
        Assert.Equal("Message", match!.Word);
        Assert.Equal(1, match.TriggerIndex);
    }

    [Fact]
    public void Returns_null_when_nothing_matches()
    {
        Assert.Null(TriggerMatcher.Match("Reading", Triggers("Song", "Message")));
    }

    [Fact]
    public void Ignores_empty_trigger_words()
    {
        var triggers = new List<TriggerMapping>
        {
            new() { Word = "  ", Command = "Write-Output skip" },
            new() { Word = "Prayer", Command = "Write-Output prayer" }
        };
        var match = TriggerMatcher.Match("Prayer", triggers);
        Assert.NotNull(match);
        Assert.Equal("Prayer", match!.Word);
    }

    [Fact]
    public void Matches_word_before_punctuation()
    {
        Assert.NotNull(TriggerMatcher.Match("Message: Sample Topic", Triggers("Message")));
        Assert.NotNull(TriggerMatcher.Match("Time for Offerings:", Triggers("Offerings")));
    }
}
