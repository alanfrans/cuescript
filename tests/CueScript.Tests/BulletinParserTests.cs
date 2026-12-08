namespace CueScript.Tests;

public class BulletinParserTests
{
    private static string FixturePath()
    {
        var fromOutput = Path.Combine(AppContext.BaseDirectory, "fixtures", "sample-page.html");
        if (File.Exists(fromOutput))
        {
            return fromOutput;
        }

        return Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "fixtures", "sample-page.html");
    }

    [Fact]
    public void ParseHtml_reads_a_synthetic_page()
    {
        var html = File.ReadAllText(FixturePath());
        var page = BulletinParser.ParseHtml(html, "https://example.invalid/rundown");

        Assert.Equal("Sample rundown - March 1, 2026", page.Title);
        Assert.Equal("Rundown · March 1, 2026", page.DateLabel);
        Assert.Equal("https://example.invalid/rundown", page.Source);
        Assert.Equal(
            new[]
            {
                "Welcome to the room",
                "Song #1 Opening theme",
                "Greet the room",
                "Segment: Topic one",
                "Thanks for being here."
            },
            page.Lines);
    }

    [Fact]
    public void ParseHtml_strips_the_live_stream_link_and_icons_and_ignores_later_sections()
    {
        var html = File.ReadAllText(FixturePath());
        var page = BulletinParser.ParseHtml(html, "fixture");
        Assert.DoesNotContain(page.Lines, line => line.Contains("Live Stream", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(page.Lines, line => line.Contains("youtube", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(page.Lines, line => line.StartsWith("🤝") || line.Contains("fa-solid"));
        Assert.DoesNotContain(page.Lines, line => line.Contains("Watch on", StringComparison.Ordinal));
    }

    [Fact]
    public void ParsePlainText_skips_comments_and_blank_lines()
    {
        var text = """
            TITLE: Test Show
            # a comment

            Opening theme
            Break
            """;
        var page = BulletinParser.ParsePlainText(text, "pasted text");
        Assert.Equal("Test Show", page.Title);
        Assert.Equal(new[] { "Opening theme", "Break" }, page.Lines);
        Assert.Equal("pasted text", page.Source);
    }

    [Fact]
    public void Parse_chooses_html_when_the_text_looks_like_a_page()
    {
        var html = File.ReadAllText(FixturePath());
        var page = BulletinParser.Parse(html, "auto");
        Assert.Contains(page.Lines, line => line.StartsWith("Song #1", StringComparison.Ordinal));
    }

    [Fact]
    public void ParseHtml_throws_when_there_is_no_cue_list()
    {
        Assert.Throws<InvalidOperationException>(() =>
            BulletinParser.ParseHtml("<html><body><p>Hello</p></body></html>", "x"));
    }

    [Fact]
    public void ParsePlainText_throws_when_empty()
    {
        Assert.Throws<InvalidOperationException>(() => BulletinParser.ParsePlainText("# only a comment\n\n", "x"));
    }
}
