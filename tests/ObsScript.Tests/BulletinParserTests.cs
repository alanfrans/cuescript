namespace ObsScript.Tests;

public class BulletinParserTests
{
    private static string FixturePath()
    {
        var fromOutput = Path.Combine(AppContext.BaseDirectory, "fixtures", "bulletin-2026-11-29.html");
        if (File.Exists(fromOutput))
        {
            return fromOutput;
        }

        return Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "fixtures", "bulletin-2026-11-29.html");
    }

    [Fact]
    public void ParseHtml_reads_the_november_29_order_of_worship()
    {
        var html = File.ReadAllText(FixturePath());
        var bulletin = BulletinParser.ParseHtml(html, "https://bulletin.lpcc.us");

        Assert.Equal("Church Bulletin - November 29, 2026", bulletin.Title);
        Assert.Equal("Bulletin · November 29, 2026", bulletin.DateLabel);
        Assert.Equal("https://bulletin.lpcc.us", bulletin.Source);

        Assert.Equal(
            new[]
            {
                "Welcome, We Draw Near to God in Prayer as His People",
                "Song #142 Worthy, You Are Worthy",
                "Song #175 O Come, O Come Emmanuel",
                "Song #176 Come Thou Long Expected Jesus",
                "God’s People Greet One Another",
                "Our God Draws Near to Us",
                "Prayer",
                "Message: A Great Light Dawned: The Hope of the Child-King (Isaiah 9:1-7)",
                "God’s People Respond in Love and Faithfulness to Our God",
                "Worship Through Offerings:",
                "Announcements",
                "Song #503 Now I Belong to Jesus",
                "NKJ Numbers 6:24 \"The LORD bless you and keep you; 25 The LORD make His face shine upon you, And be gracious to you; 26 The LORD lift up His countenance upon you, And give you peace.\""
            },
            bulletin.Lines);
    }

    [Fact]
    public void ParseHtml_strips_the_live_stream_link_and_icons()
    {
        var html = File.ReadAllText(FixturePath());
        var bulletin = BulletinParser.ParseHtml(html, "fixture");
        Assert.DoesNotContain(bulletin.Lines, line => line.Contains("Live Stream", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(bulletin.Lines, line => line.Contains("youtube", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(bulletin.Lines, line => line.StartsWith("🤝") || line.Contains("fa-solid"));
    }

    [Fact]
    public void ParsePlainText_skips_comments_and_blank_lines()
    {
        var text = """
            TITLE: Test Service
            # a comment

            Opening Song
            Prayer
            """;
        var bulletin = BulletinParser.ParsePlainText(text, "pasted text");
        Assert.Equal("Test Service", bulletin.Title);
        Assert.Equal(new[] { "Opening Song", "Prayer" }, bulletin.Lines);
        Assert.Equal("pasted text", bulletin.Source);
    }

    [Fact]
    public void Parse_chooses_html_when_the_text_looks_like_a_bulletin_page()
    {
        var html = File.ReadAllText(FixturePath());
        var bulletin = BulletinParser.Parse(html, "auto");
        Assert.Contains(bulletin.Lines, line => line.StartsWith("Song #142", StringComparison.Ordinal));
    }

    [Fact]
    public void ParseHtml_throws_when_there_is_no_order_of_service()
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
