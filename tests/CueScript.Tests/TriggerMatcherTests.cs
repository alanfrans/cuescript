namespace CueScript.Tests;

public class TriggerMatcherTests
{
    private static List<TriggerMapping> Triggers(params string[] words) =>
        words.Select(word => new TriggerMapping { Word = word, Command = "Write-Output test" }).ToList();

    [Fact]
    public void Matches_case_insensitively()
    {
        var match = TriggerMatcher.Match("SONG #142 Worthy, You Are Worthy", Triggers("Song"));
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
        var triggers = Triggers("God's People", "God");
        var match = TriggerMatcher.Match("God's People Greet One Another", triggers);
        Assert.NotNull(match);
        Assert.Equal("God's People", match!.Word);
    }

    [Fact]
    public void Normalizes_typographic_apostrophes()
    {
        var line = "God\u2019s People Greet One Another";
        var match = TriggerMatcher.Match(line, Triggers("God's People"));
        Assert.NotNull(match);
        Assert.Equal("God's People", match!.Word);
    }

    [Fact]
    public void First_trigger_in_config_order_wins()
    {
        var triggers = Triggers("Song", "Worthy");
        var match = TriggerMatcher.Match("Song #142 Worthy, You Are Worthy", triggers);
        Assert.NotNull(match);
        Assert.Equal("Song", match!.Word);
        Assert.Equal(0, match.TriggerIndex);
    }

    [Fact]
    public void Later_trigger_is_used_when_the_first_does_not_match()
    {
        var triggers = Triggers("Scripture", "Message", "Sermon");
        var match = TriggerMatcher.Match(
            "Message: A Great Light Dawned: The Hope of the Child-King (Isaiah 9:1-7)",
            triggers);
        Assert.NotNull(match);
        Assert.Equal("Message", match!.Word);
        Assert.Equal(1, match.TriggerIndex);
    }

    [Fact]
    public void Returns_null_when_nothing_matches()
    {
        Assert.Null(TriggerMatcher.Match("Our God Draws Near to Us", Triggers("Song", "Message")));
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
        Assert.NotNull(TriggerMatcher.Match("Message: A Great Light Dawned", Triggers("Message")));
        Assert.NotNull(TriggerMatcher.Match("Worship Through Offerings:", Triggers("Offerings")));
    }
}
