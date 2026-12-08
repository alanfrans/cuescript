namespace ObsScript.Tests;

public class FirstOfSeriesTests
{
    private static readonly DateTime T0 = new(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);

    private static List<TriggerMapping> SampleTriggers() =>
    [
        new TriggerMapping { Word = "Song", Command = "Write-Output song", FirstOfSeries = true },
        new TriggerMapping { Word = "Message", Command = "Write-Output message" },
        new TriggerMapping { Word = "Announcements", Command = "Write-Output announcements" }
    ];

    private static readonly string[] November29Lines =
    [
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
        "NKJ Numbers 6:24 \"The LORD bless you and keep you.\""
    ];

    [Fact]
    public void Only_the_first_song_in_each_consecutive_group_has_a_script()
    {
        var session = new ServiceSession();
        session.LoadLines(November29Lines, SampleTriggers());

        Assert.Equal(13, session.Lines.Count);
        Assert.False(session.Lines[0].HasScript);

        Assert.True(session.Lines[1].HasScript);
        Assert.False(session.Lines[1].ScriptSuppressed);
        Assert.Equal("Song", session.Lines[1].Trigger!.Word);

        Assert.False(session.Lines[2].HasScript);
        Assert.True(session.Lines[2].ScriptSuppressed);
        Assert.Equal("Song", session.Lines[2].Trigger!.Word);

        Assert.False(session.Lines[3].HasScript);
        Assert.True(session.Lines[3].ScriptSuppressed);
        Assert.Equal("Song", session.Lines[3].Trigger!.Word);

        Assert.True(session.Lines[7].HasScript);
        Assert.False(session.Lines[7].ScriptSuppressed);
        Assert.Equal("Message", session.Lines[7].Trigger!.Word);

        Assert.True(session.Lines[10].HasScript);
        Assert.Equal("Announcements", session.Lines[10].Trigger!.Word);

        Assert.True(session.Lines[11].HasScript);
        Assert.False(session.Lines[11].ScriptSuppressed);
        Assert.Equal("Song #503 Now I Belong to Jesus", session.Lines[11].Text);
    }

    [Fact]
    public void When_FirstOfSeries_is_off_every_matching_line_keeps_its_script()
    {
        var triggers = new List<TriggerMapping>
        {
            new() { Word = "Song", Command = "Write-Output song", FirstOfSeries = false }
        };
        var session = new ServiceSession();
        session.LoadLines(["Song A", "Song B", "Prayer", "Song C"], triggers);

        Assert.True(session.Lines[0].HasScript);
        Assert.True(session.Lines[1].HasScript);
        Assert.False(session.Lines[1].ScriptSuppressed);
        Assert.False(session.Lines[2].HasScript);
        Assert.True(session.Lines[3].HasScript);
    }

    [Fact]
    public void First_song_in_a_group_still_runs_and_counts()
    {
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(1) };
        session.LoadLines(["Song A", "Song B"], SampleTriggers());
        var commits = 0;
        session.Committed += (_, e) =>
        {
            commits++;
            Assert.True(e.HasScript);
        };

        session.Select(0, T0);
        session.Tick(T0 + TimeSpan.FromSeconds(1));

        Assert.Equal(1, commits);
        Assert.Equal(1, session.Lines[0].RunCount);
        Assert.True(session.Lines[0].ShowCount);
        Assert.Equal(0, session.Lines[1].RunCount);
    }

    [Fact]
    public void Later_song_in_a_group_turns_grey_without_running_or_counting()
    {
        var session = new ServiceSession { Delay = TimeSpan.FromSeconds(1) };
        session.LoadLines(["Song A", "Song B"], SampleTriggers());
        var commits = 0;
        var hadScript = true;
        session.Committed += (_, e) =>
        {
            commits++;
            hadScript = e.HasScript;
        };

        session.Select(1, T0);
        session.Tick(T0 + TimeSpan.FromSeconds(1));

        Assert.Equal(1, commits);
        Assert.False(hadScript);
        Assert.True(session.Lines[1].IsVisited);
        Assert.True(session.Lines[1].ScriptSuppressed);
        Assert.Equal(0, session.Lines[1].RunCount);
        Assert.False(session.Lines[1].ShowCount);
    }

    [Fact]
    public void ApplyTriggers_recomputes_suppression_when_the_flag_changes()
    {
        var session = new ServiceSession();
        session.LoadLines(
            ["Song A", "Song B"],
            [new TriggerMapping { Word = "Song", Command = "Write-Output song", FirstOfSeries = false }]);
        Assert.True(session.Lines[1].HasScript);
        Assert.False(session.Lines[1].ScriptSuppressed);

        session.ApplyTriggers(
            [new TriggerMapping { Word = "Song", Command = "Write-Output song", FirstOfSeries = true }]);

        Assert.True(session.Lines[0].HasScript);
        Assert.True(session.Lines[1].ScriptSuppressed);
        Assert.False(session.Lines[1].HasScript);
    }

    [Fact]
    public void FirstOfSeries_uses_the_previous_line_text_not_only_its_winning_trigger()
    {
        var triggers = new List<TriggerMapping>
        {
            new() { Word = "Worthy", Command = "Write-Output worthy" },
            new() { Word = "Song", Command = "Write-Output song", FirstOfSeries = true }
        };
        var session = new ServiceSession();
        session.LoadLines(
            [
                "Song #142 Worthy, You Are Worthy",
                "Song #175 O Come, O Come Emmanuel"
            ],
            triggers);

        Assert.Equal("Worthy", session.Lines[0].Trigger!.Word);
        Assert.True(session.Lines[0].HasScript);
        Assert.Equal("Song", session.Lines[1].Trigger!.Word);
        Assert.True(session.Lines[1].ScriptSuppressed);
        Assert.False(session.Lines[1].HasScript);
    }
}
