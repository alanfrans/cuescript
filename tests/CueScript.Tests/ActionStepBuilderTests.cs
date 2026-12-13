using System.Text.Json;

namespace CueScript.Tests;

public class ActionStepBuilderTests
{
    [Fact]
    public void Delay_camera_and_open_build_from_plain_arguments()
    {
        Assert.True(ActionStepBuilder.TryBuild(Args("""{"type":"Delay","seconds":2.5,"endEarlyOnLeave":true}"""), out var delay, out _));
        Assert.Equal(ActionStepType.Delay, delay.Type);
        Assert.Equal(2.5, delay.Seconds);
        Assert.True(delay.EndEarlyOnLeave);

        Assert.True(ActionStepBuilder.TryBuild(Args("""{"type":"Camera","camera":"Wide","preset":3}"""), out var camera, out _));
        Assert.Equal(ActionStepType.Camera, camera.Type);
        Assert.Equal(CameraAction.PresetCall, camera.CameraAction);
        Assert.Equal("Wide", camera.CameraName);
        Assert.Equal(3, camera.Preset);

        Assert.True(ActionStepBuilder.TryBuild(
            Args("""{"type":"Open","path":"C:/show/a.bat","arguments":"password=hunter2"}"""),
            out var open,
            out _));
        Assert.Equal("C:/show/a.bat", open.Path);
        Assert.Equal("password=hunter2", open.Arguments);
    }

    [Fact]
    public void Missing_type_specific_fields_return_plain_errors()
    {
        Assert.False(ActionStepBuilder.TryBuild(Args("""{"type":"nope"}"""), out _, out var typeError));
        Assert.Contains("Camera, Delay, Mixer, Obs, Open, or PowerShell", typeError, StringComparison.Ordinal);

        Assert.False(ActionStepBuilder.TryBuild(Args("""{"type":"Camera","preset":1}"""), out _, out var cameraError));
        Assert.Contains("camera", cameraError, StringComparison.OrdinalIgnoreCase);

        Assert.False(ActionStepBuilder.TryBuild(Args("""{"type":"Camera","camera":"Wide"}"""), out _, out var presetError));
        Assert.Contains("preset", presetError, StringComparison.OrdinalIgnoreCase);

        Assert.False(ActionStepBuilder.TryBuild(
            Args("""{"type":"Obs","obsAction":"SetCurrentProgramScene"}"""),
            out _,
            out var sceneError));
        Assert.Contains("obsScene", sceneError, StringComparison.Ordinal);

        Assert.False(ActionStepBuilder.TryBuild(Args("""{"type":"PowerShell"}"""), out _, out var psError));
        Assert.Contains("scriptPath", psError, StringComparison.Ordinal);
    }

    [Fact]
    public void Mixer_snapshot_needs_show_and_snapshot_names()
    {
        Assert.False(ActionStepBuilder.TryBuild(
            Args("""{"type":"Mixer","mixerAction":"LoadSnapshot","mixerShow":"Sunday"}"""),
            out _,
            out var error));
        Assert.Contains("mixerSnapshot", error, StringComparison.Ordinal);

        Assert.True(ActionStepBuilder.TryBuild(
            Args("""{"type":"Mixer","mixerAction":"LoadSnapshot","mixerShow":"Sunday","mixerSnapshot":"Open"}"""),
            out var step,
            out _));
        Assert.Equal(MixerAction.LoadSnapshot, step.MixerAction);
        Assert.Equal("Sunday", step.MixerShow);
        Assert.Equal("Open", step.MixerSnapshot);
    }

    private static JsonElement Args(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
