using System.Globalization;
using System.Text.Json.Nodes;

namespace CueScript;

public sealed class CueEditResult
{
    public bool Ok { get; init; }

    public string Message { get; init; } = "";

    public CueList List { get; init; } = new("Cue list", "new script", Array.Empty<CueItem>());

    public int? CueIndex { get; init; }

    public int? StepIndex { get; init; }

    public static CueEditResult Success(string message, CueList list, int? cueIndex = null, int? stepIndex = null) =>
        new() { Ok = true, Message = message, List = list, CueIndex = cueIndex, StepIndex = stepIndex };

    public static CueEditResult Fail(string message) => new() { Ok = false, Message = message };
}

public sealed class CueScriptSnapshot
{
    public string Title { get; init; } = "Cue list";

    public string Source { get; init; } = "";

    public string? Path { get; init; }

    public bool Dirty { get; init; }

    public IReadOnlyList<CueItem> Items { get; init; } = Array.Empty<CueItem>();

    public string Json { get; init; } = "{}";
}

/// <summary>
/// Builds and edits a cue list in memory. Used by MCP tools and the New / Add cue / Save buttons.
/// Validation returns messages; it does not throw JSON exceptions.
/// </summary>
public static class CueListEditing
{
    public static CueList Empty(string? title) =>
        new(
            string.IsNullOrWhiteSpace(title) ? "Cue list" : title.Trim(),
            "new script",
            Array.Empty<CueItem>());

    public static CueList WithTitle(CueList current, string? title)
    {
        ArgumentNullException.ThrowIfNull(current);
        var name = string.IsNullOrWhiteSpace(title) ? "Cue list" : title.Trim();
        return new CueList(name, current.Source, Copy(current));
    }

    public static CueEditResult AddCue(
        CueList current,
        string? text,
        int? at,
        string? time,
        string? duration,
        DateTimeOffset? clock = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (string.IsNullOrWhiteSpace(text))
        {
            return CueEditResult.Fail("Pass text, the cue wording.");
        }

        if (!TryBuildItem(text.Trim(), 0, time, duration, null, null, clock, out var item, out var error))
        {
            return CueEditResult.Fail(error);
        }

        var items = Copy(current);
        var index = at ?? items.Count;
        if (index < 0 || index > items.Count)
        {
            return CueEditResult.Fail(
                "at must be from 0 to " + items.Count + " (the insert position in the cue list, not including Begin or End).");
        }

        items.Insert(index, item);
        Resequence(items);
        var list = new CueList(current.Title, "edited", items);
        return CueEditResult.Success("Added “" + item.Text + "” at index " + index + ".", list, index);
    }

    public static CueEditResult UpdateCue(
        CueList current,
        int? index,
        double? order,
        string? text,
        bool hasTime,
        string? time,
        bool hasDuration,
        string? duration,
        DateTimeOffset? clock = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (!TryFind(current, index, order, out var found, out var findError))
        {
            return CueEditResult.Fail(findError);
        }

        if (text is null && !hasTime && !hasDuration)
        {
            return CueEditResult.Fail("Pass text, time, and/or duration to change.");
        }

        var items = Copy(current);
        var previous = items[found];
        var nextText = text is null ? previous.Text : text.Trim();
        if (string.IsNullOrWhiteSpace(nextText))
        {
            return CueEditResult.Fail("text cannot be blank.");
        }

        var nextTime = hasTime ? NullIfEmpty(time) : previous.Time;
        var nextDuration = hasDuration ? NullIfEmpty(duration) : previous.Duration;
        if (!TryBuildItem(
                nextText,
                previous.Order,
                nextTime,
                nextDuration,
                previous.Steps,
                previous.AltSteps,
                clock,
                out var item,
                out var error))
        {
            return CueEditResult.Fail(error);
        }

        items[found] = item;
        var list = new CueList(current.Title, "edited", items);
        return CueEditResult.Success("Updated “" + item.Text + "” (index " + found + ").", list, found);
    }

    public static CueEditResult MoveCue(CueList current, int? from, int? to)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (from is null || to is null)
        {
            return CueEditResult.Fail("Pass from and to, 0-based indexes in the cue list (not including Begin or End).");
        }

        var items = Copy(current);
        if (items.Count == 0)
        {
            return CueEditResult.Fail("The cue list is empty.");
        }

        if (from < 0 || from >= items.Count)
        {
            return CueEditResult.Fail("from must be from 0 to " + (items.Count - 1) + ".");
        }

        if (to < 0 || to >= items.Count)
        {
            return CueEditResult.Fail("to must be from 0 to " + (items.Count - 1) + ".");
        }

        if (from == to)
        {
            return CueEditResult.Success("“" + items[from.Value].Text + "” is already at index " + from + ".", current, from);
        }

        var item = items[from.Value];
        items.RemoveAt(from.Value);
        items.Insert(to.Value, item);
        Resequence(items);
        var list = new CueList(current.Title, "edited", items);
        return CueEditResult.Success("Moved “" + item.Text + "” to index " + to + ".", list, to);
    }

    public static CueEditResult RemoveCue(CueList current, int? index, double? order, bool confirm)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (!confirm)
        {
            return CueEditResult.Fail("Removing a cue cannot be undone. Pass confirm true to continue.");
        }

        if (!TryFind(current, index, order, out var found, out var findError))
        {
            return CueEditResult.Fail(findError);
        }

        var items = Copy(current);
        var removed = items[found];
        items.RemoveAt(found);
        Resequence(items);
        var list = new CueList(current.Title, "edited", items);
        return CueEditResult.Success("Removed “" + removed.Text + "”.", list, found);
    }

    public static CueEditResult AddStep(
        CueList current,
        int? index,
        double? order,
        bool alt,
        ActionStep step)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(step);
        if (!TryFind(current, index, order, out var found, out var findError))
        {
            return CueEditResult.Fail(findError);
        }

        var items = Copy(current);
        var previous = items[found];
        var main = CopySteps(previous.Steps);
        var altSteps = CopySteps(previous.AltSteps);
        var target = alt ? altSteps : main;
        target.Add(step.Clone());
        items[found] = ReplaceSteps(previous, main, altSteps);
        var list = new CueList(current.Title, "edited", items);
        var option = alt ? "Alt" : "Main";
        return CueEditResult.Success(
            "Added " + option + " step " + step.Describe() + " on “" + previous.Text + "”.",
            list,
            found,
            target.Count - 1);
    }

    public static CueEditResult RemoveStep(
        CueList current,
        int? index,
        double? order,
        bool alt,
        int? stepIndex)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (!TryFind(current, index, order, out var found, out var findError))
        {
            return CueEditResult.Fail(findError);
        }

        if (stepIndex is null)
        {
            return CueEditResult.Fail("Pass step, the 0-based index in that cue's Main or Alt list.");
        }

        var items = Copy(current);
        var previous = items[found];
        var main = CopySteps(previous.Steps);
        var altSteps = CopySteps(previous.AltSteps);
        var target = alt ? altSteps : main;
        var option = alt ? "Alt" : "Main";
        if (stepIndex < 0 || stepIndex >= target.Count)
        {
            var last = target.Count == 0 ? "that list is empty" : "0 to " + (target.Count - 1);
            return CueEditResult.Fail("step must be " + last + " for " + option + " on “" + previous.Text + "”.");
        }

        var removed = target[stepIndex.Value];
        target.RemoveAt(stepIndex.Value);
        items[found] = ReplaceSteps(previous, main, altSteps);
        var list = new CueList(current.Title, "edited", items);
        return CueEditResult.Success(
            "Removed " + option + " step " + removed.Describe() + " from “" + previous.Text + "”.",
            list,
            found,
            stepIndex);
    }

    public static bool TryFind(CueList current, int? index, double? order, out int found, out string error)
    {
        found = -1;
        error = string.Empty;
        ArgumentNullException.ThrowIfNull(current);
        if (index is not null && order is not null)
        {
            error = "Pass index or order, not both.";
            return false;
        }

        if (index is null && order is null)
        {
            error = "Pass index (0-based, not including Begin or End) or order (the cue's order number).";
            return false;
        }

        if (current.Items.Count == 0)
        {
            error = "The cue list is empty.";
            return false;
        }

        if (index is int at)
        {
            if (at < 0 || at >= current.Items.Count)
            {
                error = "index must be from 0 to " + (current.Items.Count - 1) + ".";
                return false;
            }

            found = at;
            return true;
        }

        var wanted = order!.Value;
        for (var i = 0; i < current.Items.Count; i++)
        {
            if (current.Items[i].Order.Equals(wanted) || Math.Abs(current.Items[i].Order - wanted) < 0.0000001)
            {
                found = i;
                return true;
            }
        }

        error = "No cue has order " + wanted.ToString(CultureInfo.InvariantCulture) + ".";
        return false;
    }

    public static CueItem BuildItem(
        string text,
        double order,
        string? time,
        string? duration,
        IReadOnlyList<ActionStep>? steps,
        IReadOnlyList<ActionStep>? altSteps,
        DateTimeOffset? clock = null)
    {
        if (!TryBuildItem(text, order, time, duration, steps, altSteps, clock, out var item, out var error))
        {
            throw new InvalidOperationException(error);
        }

        return item;
    }

    public static bool TryBuildItem(
        string text,
        double order,
        string? time,
        string? duration,
        IReadOnlyList<ActionStep>? steps,
        IReadOnlyList<ActionStep>? altSteps,
        DateTimeOffset? clock,
        out CueItem item,
        out string error)
    {
        error = string.Empty;
        item = null!;
        var reference = clock ?? DateTimeOffset.Now;
        string? timeLabel = null;
        DateTimeOffset? scheduled = null;
        if (!string.IsNullOrWhiteSpace(time))
        {
            if (!CueTime.TryParse(time, reference, out var instant, out var display))
            {
                error = "time must be HH:mm, HH:mm:ss, or an ISO 8601 date-time.";
                return false;
            }

            scheduled = instant;
            timeLabel = display;
        }

        string? durationLabel = null;
        if (!string.IsNullOrWhiteSpace(duration))
        {
            if (!CueTime.TryParseDurationText(duration, out _, out var durationDisplay))
            {
                error = "duration must be seconds (90) or mm:ss / h:mm:ss (15:00).";
                return false;
            }

            durationLabel = durationDisplay;
        }

        item = new CueItem
        {
            Text = text.Trim(),
            Order = order,
            Time = timeLabel,
            Duration = durationLabel,
            TimeLabel = CueTime.CombineLabel(timeLabel, durationLabel),
            Scheduled = scheduled,
            Steps = CloneSteps(steps),
            AltSteps = CloneSteps(altSteps)
        };
        return true;
    }

    public static string WriteFileJson(CueList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        var items = new JsonArray();
        foreach (var item in list.Items)
        {
            items.Add(WriteFileItem(item));
        }

        return new JsonObject
        {
            ["title"] = list.Title,
            ["items"] = items
        }.ToJsonString();
    }

    private static JsonObject WriteFileItem(CueItem item)
    {
        var obj = new JsonObject
        {
            ["order"] = item.Order,
            ["text"] = item.Text
        };
        if (!string.IsNullOrWhiteSpace(item.Time))
        {
            obj["time"] = item.Time;
        }

        if (!string.IsNullOrWhiteSpace(item.Duration))
        {
            obj["duration"] = item.Duration;
        }

        if (item.Steps is { Count: > 0 })
        {
            obj["steps"] = WriteFileSteps(item.Steps);
        }

        if (item.AltSteps is { Count: > 0 })
        {
            obj["altSteps"] = WriteFileSteps(item.AltSteps);
        }

        return obj;
    }

    private static JsonArray WriteFileSteps(IReadOnlyList<ActionStep> steps)
    {
        var array = new JsonArray();
        foreach (var step in steps)
        {
            array.Add(WriteFileStep(step));
        }

        return array;
    }

    private static JsonObject WriteFileStep(ActionStep step)
    {
        var obj = new JsonObject { ["type"] = step.Type.ToString() };
        if (step.Type == ActionStepType.Obs && step.ObsAction != ObsActionType.None)
        {
            obj["obsAction"] = step.ObsAction.ToString();
        }

        AddText(obj, "obsScene", step.ObsScene);
        AddText(obj, "obsSource", step.ObsSource);
        AddText(obj, "path", step.Path);
        AddText(obj, "arguments", step.Arguments);
        if (step.Type is ActionStepType.Delay or ActionStepType.Camera ||
            (step.Type == ActionStepType.Mixer && step.MixerAction == MixerAction.FadeChannel))
        {
            if (step.Seconds != 0 || step.Type == ActionStepType.Delay)
            {
                obj["seconds"] = step.Seconds;
            }
        }

        if (step.EndEarlyOnLeave)
        {
            obj["endEarlyOnLeave"] = true;
        }

        AddText(obj, "scriptPath", step.ScriptPath);
        AddText(obj, "command", step.Command);
        AddText(obj, "camera", step.CameraName);
        if (step.CameraNames is { Count: > 0 })
        {
            var names = new JsonArray();
            foreach (var name in step.CameraNames)
            {
                names.Add(name);
            }

            obj["cameras"] = names;
        }

        if (step.Type == ActionStepType.Camera)
        {
            obj["cameraAction"] = step.CameraAction.ToString();
            if (step.CameraAction is CameraAction.PresetCall or CameraAction.PresetSet)
            {
                obj["preset"] = step.Preset;
            }

            if (step.CameraAction == CameraAction.PanTilt)
            {
                obj["direction"] = step.Direction.ToString();
            }

            if (step.PanSpeed != 0)
            {
                obj["panSpeed"] = step.PanSpeed;
            }

            if (step.TiltSpeed != 0)
            {
                obj["tiltSpeed"] = step.TiltSpeed;
            }

            if (step.ZoomSpeed != 0)
            {
                obj["zoomSpeed"] = step.ZoomSpeed;
            }

            AddText(obj, "panPosition", step.PanPositionHex);
            AddText(obj, "tiltPosition", step.TiltPositionHex);
        }

        if (step.Type == ActionStepType.Mixer)
        {
            obj["mixerAction"] = step.MixerAction.ToString();
            obj["mixerChannel"] = step.MixerChannel;
            obj["mixerLevel"] = step.MixerLevel;
            obj["mixerMuteGroup"] = step.MixerMuteGroup;
            AddText(obj, "mixerShow", step.MixerShow);
            AddText(obj, "mixerSnapshot", step.MixerSnapshot);
        }

        AddText(obj, "note", step.Note);
        return obj;
    }

    private static void AddText(JsonObject obj, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            obj[name] = value;
        }
    }

    private static List<CueItem> Copy(CueList list)
    {
        var items = new List<CueItem>(list.Items.Count);
        foreach (var item in list.Items)
        {
            items.Add(CloneItem(item));
        }

        return items;
    }

    private static CueItem CloneItem(CueItem item) => new()
    {
        Text = item.Text,
        Order = item.Order,
        Time = item.Time,
        Duration = item.Duration,
        TimeLabel = item.TimeLabel,
        Scheduled = item.Scheduled,
        Steps = CloneSteps(item.Steps),
        AltSteps = CloneSteps(item.AltSteps)
    };

    private static List<ActionStep>? CloneSteps(IReadOnlyList<ActionStep>? steps) =>
        steps is { Count: > 0 } ? steps.Select(step => step.Clone()).ToList() : null;

    private static List<ActionStep> CopySteps(IReadOnlyList<ActionStep>? steps) =>
        steps is { Count: > 0 } ? steps.Select(step => step.Clone()).ToList() : new List<ActionStep>();

    private static CueItem ReplaceSteps(CueItem previous, List<ActionStep> main, List<ActionStep> alt) => new()
    {
        Text = previous.Text,
        Order = previous.Order,
        Time = previous.Time,
        Duration = previous.Duration,
        TimeLabel = previous.TimeLabel,
        Scheduled = previous.Scheduled,
        Steps = main.Count == 0 ? null : main,
        AltSteps = alt.Count == 0 ? null : alt
    };

    private static void Resequence(List<CueItem> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Order.Equals(i + 1))
            {
                continue;
            }

            items[i] = new CueItem
            {
                Text = item.Text,
                Order = i + 1,
                Time = item.Time,
                Duration = item.Duration,
                TimeLabel = item.TimeLabel,
                Scheduled = item.Scheduled,
                Steps = item.Steps,
                AltSteps = item.AltSteps
            };
        }
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
