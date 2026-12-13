namespace CueScript.Tests;

public class CueListTests
{
    private static readonly DateTimeOffset Clock = new(2026, 12, 8, 8, 0, 0, TimeSpan.FromHours(-6));

    [Fact]
    public void Object_form_sorts_by_order_and_keeps_ties_in_file_order()
    {
        var list = CueListParser.Parse("""
            {
              "title": "Sample show",
              "items": [
                { "order": 2, "text": "Second A" },
                { "order": 2, "text": "Second B" },
                { "order": 1, "text": "First" },
                { "text": "Unnumbered" }
              ]
            }
            """, "memory", Clock);

        Assert.Equal("Sample show", list.Title);
        Assert.Equal(new[] { "First", "Second A", "Second B", "Unnumbered" }, list.Items.Select(item => item.Text));
    }

    [Fact]
    public void Bare_array_is_valid_and_plain_lines_are_numbered_in_order()
    {
        var list = CueListParser.Parse("""
            [
              { "order": 2, "text": "Later" },
              { "order": 1, "text": "Sooner" }
            ]
            """, "memory", Clock);
        Assert.Equal("Cue list", list.Title);
        Assert.Equal(new[] { "Sooner", "Later" }, list.Items.Select(item => item.Text));

        var plain = CueListParser.Parse("""
            TITLE: Rehearsal
            # note

            Pre-show
            Welcome
            """, "pasted text", Clock);
        Assert.Equal("Rehearsal", plain.Title);
        Assert.Equal(new[] { "Pre-show", "Welcome" }, plain.Items.Select(item => item.Text));
        Assert.Equal(new[] { 1d, 2d }, plain.Items.Select(item => item.Order));
    }

    [Fact]
    public void Time_accepts_clock_and_iso_and_duration_is_optional()
    {
        var list = CueListParser.Parse("""
            {
              "items": [
                { "order": 1, "text": "Opening", "time": "10:00" },
                { "order": 2, "text": "Song", "time": "10:05:30", "duration": 90 },
                { "order": 3, "text": "Segment", "time": "2026-12-08T16:00:00Z", "duration": "15:00" },
                { "order": 4, "text": "Break", "duration": "5:00" }
              ]
            }
            """, "memory", Clock);

        Assert.Equal("10:00", list.Items[0].TimeLabel);
        Assert.Equal("10:00", list.Items[0].Time);
        Assert.Null(list.Items[0].Duration);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(-6)), list.Items[0].Scheduled);

        Assert.Equal("10:05:30 · 1:30", list.Items[1].TimeLabel);
        Assert.Equal("10:05:30", list.Items[1].Time);
        Assert.Equal("1:30", list.Items[1].Duration);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 10, 5, 30, TimeSpan.FromHours(-6)), list.Items[1].Scheduled);

        Assert.Equal("16:00 · 15:00", list.Items[2].TimeLabel);
        Assert.Equal("16:00", list.Items[2].Time);
        Assert.Equal("15:00", list.Items[2].Duration);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 16, 0, 0, TimeSpan.Zero), list.Items[2].Scheduled);

        Assert.Equal("5:00", list.Items[3].TimeLabel);
        Assert.Null(list.Items[3].Time);
        Assert.Equal("5:00", list.Items[3].Duration);
        Assert.Null(list.Items[3].Scheduled);
    }

    [Fact]
    public void Inline_steps_override_triggers_and_survive_reapply()
    {
        var list = CueListParser.Parse("""
            {
              "items": [
                {
                  "order": 1,
                  "text": "Welcome",
                  "steps": [ { "type": "Obs", "obsAction": "SetCurrentProgramScene", "obsScene": "Host" } ],
                  "altSteps": [ { "type": "Delay", "seconds": 1.5 } ]
                },
                { "order": 2, "text": "Welcome reprise" }
              ]
            }
            """, "memory", Clock);

        var triggers = new List<TriggerMapping>
        {
            new()
            {
                Word = "Welcome",
                Steps = [AppConfig.SceneStep("Slides")]
            }
        };
        var session = new ServiceSession();
        session.LoadCues(list.Items, triggers, includeBookends: false);
        Assert.Equal("Host", session.Lines[0].Trigger!.Mapping.GetEffectiveSteps()[0].ObsScene);
        Assert.True(session.Lines[0].HasAlt);
        Assert.Equal("Slides", session.Lines[1].Trigger!.Mapping.GetEffectiveSteps()[0].ObsScene);

        session.ApplyTriggers(
        [
            new TriggerMapping
            {
                Word = "Welcome",
                Steps = [AppConfig.SceneStep("Wide")]
            }
        ]);
        Assert.Equal("Host", session.Lines[0].Trigger!.Mapping.GetEffectiveSteps()[0].ObsScene);
        Assert.Equal("Wide", session.Lines[1].Trigger!.Mapping.GetEffectiveSteps()[0].ObsScene);
    }

    [Fact]
    public void Inline_delay_can_end_early_on_leave()
    {
        var list = CueListParser.Parse("""
            {
              "items": [
                {
                  "text": "Choir",
                  "steps": [ { "type": "Delay", "seconds": 300, "endEarlyOnLeave": true } ],
                  "altSteps": [ { "type": "Delay", "seconds": 2, "endEarlyOnLeave": true } ]
                },
                {
                  "text": "Prayer",
                  "steps": [ { "type": "Delay", "seconds": 4, "endEarlyOnLeave": false } ]
                }
              ]
            }
            """, "memory", Clock);

        var choirSteps = list.Items[0].Steps;
        var choirAlt = list.Items[0].AltSteps;
        var prayerSteps = list.Items[1].Steps;
        Assert.NotNull(choirSteps);
        Assert.NotNull(choirAlt);
        Assert.NotNull(prayerSteps);
        Assert.True(choirSteps[0].EndEarlyOnLeave);
        Assert.Equal(300, choirSteps[0].Seconds);
        Assert.Equal("Delay 300 seconds (ends early if you move on)", choirSteps[0].Describe());
        Assert.True(choirAlt[0].EndEarlyOnLeave);
        Assert.False(prayerSteps[0].EndEarlyOnLeave);

        var session = new ServiceSession();
        session.LoadCues(list.Items, triggers: null, includeBookends: false);
        var choirTrigger = session.Lines[0].Trigger;
        Assert.NotNull(choirTrigger);
        var main = choirTrigger.Mapping.GetEffectiveSteps()[0];
        var alt = choirTrigger.Mapping.GetEffectiveAltSteps()[0];
        Assert.True(main.EndEarlyOnLeave);
        Assert.True(alt.EndEarlyOnLeave);
        Assert.False(session.Lines[1].Trigger!.Mapping.GetEffectiveSteps()[0].EndEarlyOnLeave);

        var json = CueListResourceWriter.Write(list);
        Assert.Equal(2, CountOf(json, "endEarlyOnLeave"));
        Assert.Contains("\"endEarlyOnLeave\":true", json, StringComparison.Ordinal);
    }

    private static int CountOf(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    [Fact]
    public void Auto_advance_highlights_the_latest_due_cue_and_keeps_ties()
    {
        var noon = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var session = new ServiceSession();
        session.LoadCues(
        [
            new CueItem { Text = "Early", Order = 1, Scheduled = noon, TimeLabel = "12:00" },
            new CueItem { Text = "Also early", Order = 2, Scheduled = noon, TimeLabel = "12:00" },
            new CueItem { Text = "Later", Order = 3, Scheduled = noon.AddMinutes(10), TimeLabel = "12:10" },
            new CueItem { Text = "No time", Order = 4 }
        ], triggers: null, includeBookends: true);

        Assert.Null(CueAutoAdvance.IndexAt(session.Lines, noon.AddMinutes(-1)));
        Assert.Equal(1, CueAutoAdvance.IndexAt(session.Lines, noon));
        Assert.Equal(1, CueAutoAdvance.IndexAt(session.Lines, noon.AddMinutes(5)));
        Assert.Equal(3, CueAutoAdvance.IndexAt(session.Lines, noon.AddMinutes(10)));
        Assert.Equal("Begin", session.Lines[0].Text);
        Assert.Equal("End", session.Lines[^1].Text);
    }

    [Fact]
    public void Empty_items_array_is_a_blank_list()
    {
        var list = CueListParser.Parse("""{"title":"Blank","items":[]}""", "memory", Clock);
        Assert.Equal("Blank", list.Title);
        Assert.Empty(list.Items);
    }

    [Fact]
    public void Missing_text_and_bad_time_are_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => CueListParser.Parse("""{"items":[{"order":1}]}""", "x", Clock));
        Assert.Throws<InvalidOperationException>(() =>
            CueListParser.Parse("""{"items":[{"text":"Hi","time":"tomorrow"}]}""", "x", Clock));
        Assert.Throws<InvalidOperationException>(() =>
            CueListParser.Parse("""{"items":[{"text":"Hi","duration":"nope"}]}""", "x", Clock));
    }

    [Fact]
    public void Defaults_have_no_web_page_and_no_cameras()
    {
        var config = AppConfig.CreateDefault();
        Assert.Equal(string.Empty, config.EffectiveWebPageUrl);
        Assert.Empty(config.Cameras);
        Assert.False(config.AutoAdvanceByTime);
        var json = config.ToJson();
        Assert.DoesNotContain("lpcc", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("192.168", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Pre-show", json, StringComparison.Ordinal);
    }
}
