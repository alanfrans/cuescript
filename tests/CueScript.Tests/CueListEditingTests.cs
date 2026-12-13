namespace CueScript.Tests;

public class CueListEditingTests
{
    private static readonly DateTimeOffset Clock = new(2026, 12, 13, 8, 0, 0, TimeSpan.FromHours(-6));

    [Fact]
    public void Empty_list_round_trips_through_json()
    {
        var list = CueListEditing.Empty("Blank");
        Assert.Empty(list.Items);
        Assert.Equal("Blank", list.Title);
        var json = CueListEditing.WriteFileJson(list);
        var loaded = CueListParser.Parse(json, "disk", Clock);
        Assert.Equal("Blank", loaded.Title);
        Assert.Empty(loaded.Items);
    }

    [Fact]
    public void Add_inserts_updates_moves_and_resequences_orders()
    {
        var list = CueListEditing.Empty("Show");
        var first = CueListEditing.AddCue(list, "Opening", at: null, "19:00", "90", Clock);
        Assert.True(first.Ok);
        var inserted = CueListEditing.AddCue(first.List, "Welcome", at: 0, null, null, Clock);
        Assert.Equal(new[] { "Welcome", "Opening" }, inserted.List.Items.Select(item => item.Text));
        Assert.Equal(new[] { 1d, 2d }, inserted.List.Items.Select(item => item.Order));
        Assert.Equal("19:00", inserted.List.Items[1].Time);
        Assert.Equal("1:30", inserted.List.Items[1].Duration);

        var updated = CueListEditing.UpdateCue(
            inserted.List,
            index: 1,
            order: null,
            text: "Opening remarks",
            hasTime: false,
            time: null,
            hasDuration: true,
            duration: null,
            Clock);
        Assert.True(updated.Ok);
        Assert.Equal("Opening remarks", updated.List.Items[1].Text);
        Assert.Null(updated.List.Items[1].Duration);
        Assert.Equal("19:00", updated.List.Items[1].Time);

        var moved = CueListEditing.MoveCue(updated.List, from: 1, to: 0);
        Assert.Equal(new[] { "Opening remarks", "Welcome" }, moved.List.Items.Select(item => item.Text));
        Assert.Equal(new[] { 1d, 2d }, moved.List.Items.Select(item => item.Order));
    }

    [Fact]
    public void Remove_requires_confirm_and_add_step_keeps_command_text()
    {
        var list = CueListEditing.AddCue(CueListEditing.Empty("Show"), "Welcome", null, null, null, Clock).List;
        var blocked = CueListEditing.RemoveCue(list, 0, null, confirm: false);
        Assert.False(blocked.Ok);
        Assert.Contains("confirm", blocked.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Single(list.Items);

        var withStep = CueListEditing.AddStep(
            list,
            0,
            null,
            alt: false,
            new ActionStep { Type = ActionStepType.PowerShell, Command = "Write-Host secret-inline" });
        Assert.True(withStep.Ok);
        Assert.Equal("Write-Host secret-inline", withStep.List.Items[0].Steps![0].Command);

        var json = CueListEditing.WriteFileJson(withStep.List);
        Assert.Contains("secret-inline", json, StringComparison.Ordinal);
        var loaded = CueListParser.Parse(json, "disk", Clock);
        Assert.Equal("Write-Host secret-inline", loaded.Items[0].Steps![0].Command);

        var removed = CueListEditing.RemoveCue(withStep.List, 0, null, confirm: true);
        Assert.True(removed.Ok);
        Assert.Empty(removed.List.Items);
    }

    [Fact]
    public void Bad_time_and_out_of_range_indexes_are_messages_not_exceptions()
    {
        var list = CueListEditing.Empty("Show");
        var badTime = CueListEditing.AddCue(list, "Hi", null, "tomorrow", null, Clock);
        Assert.False(badTime.Ok);
        Assert.Contains("HH:mm", badTime.Message, StringComparison.Ordinal);

        var added = CueListEditing.AddCue(list, "Hi", null, null, null, Clock).List;
        var at = CueListEditing.AddCue(added, "Later", at: 4, null, null, Clock);
        Assert.False(at.Ok);
        Assert.Contains("at must be from 0 to 1", at.Message, StringComparison.Ordinal);

        var missing = CueListEditing.UpdateCue(added, 3, null, "Nope", false, null, false, null, Clock);
        Assert.False(missing.Ok);
        Assert.Contains("index must be from 0 to 0", missing.Message, StringComparison.Ordinal);
    }
}
