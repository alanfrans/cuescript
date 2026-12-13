using System.Globalization;
using System.Text.Json;

namespace CueScript;

/// <summary>Builds an <see cref="ActionStep"/> from MCP tool arguments with plain-language errors.</summary>
public static class ActionStepBuilder
{
    public static bool TryBuild(JsonElement args, out ActionStep step, out string error)
    {
        step = new ActionStep();
        error = string.Empty;
        if (args.ValueKind != JsonValueKind.Object)
        {
            error = "Step arguments must be an object.";
            return false;
        }

        if (!TryGetString(args, "type", out var typeText) || !TryParseType(typeText, out var type))
        {
            error = "Pass type: Camera, Delay, Mixer, Obs, Open, or PowerShell.";
            return false;
        }

        step.Type = type;
        return type switch
        {
            ActionStepType.Delay => TryDelay(args, step, out error),
            ActionStepType.Open => TryOpen(args, step, out error),
            ActionStepType.PowerShell => TryPowerShell(args, step, out error),
            ActionStepType.Obs => TryObs(args, step, out error),
            ActionStepType.Camera => TryCamera(args, step, out error),
            ActionStepType.Mixer => TryMixer(args, step, out error),
            _ => Fail("Pass type: Camera, Delay, Mixer, Obs, Open, or PowerShell.", out error)
        };
    }

    private static bool TryDelay(JsonElement args, ActionStep step, out string error)
    {
        if (!TryGetNumber(args, "seconds", out var seconds) || seconds < 0 || double.IsNaN(seconds) || double.IsInfinity(seconds))
        {
            error = "Delay needs seconds, 0 or greater.";
            return false;
        }

        step.Seconds = seconds;
        if (TryGetBoolean(args, "endEarlyOnLeave", out var endEarly))
        {
            step.EndEarlyOnLeave = endEarly;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryOpen(JsonElement args, ActionStep step, out string error)
    {
        if (!TryGetString(args, "path", out var path))
        {
            error = "Open needs path, a file, program, shortcut, or URL.";
            return false;
        }

        step.Path = path;
        if (TryGetString(args, "arguments", out var arguments))
        {
            step.Arguments = arguments;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryPowerShell(JsonElement args, ActionStep step, out string error)
    {
        var hasScript = TryGetString(args, "scriptPath", out var scriptPath);
        var hasCommand = TryGetString(args, "command", out var command);
        if (!hasScript && !hasCommand)
        {
            error = "PowerShell needs scriptPath and/or command.";
            return false;
        }

        if (hasScript)
        {
            step.ScriptPath = scriptPath;
        }

        if (hasCommand)
        {
            step.Command = command;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryObs(JsonElement args, ActionStep step, out string error)
    {
        if (!TryGetString(args, "obsAction", out var actionText) ||
            !Enum.TryParse(Compact(actionText), ignoreCase: true, out ObsActionType action) ||
            action == ObsActionType.None)
        {
            error = "Obs needs obsAction, for example SetCurrentProgramScene, StartRecord, or ShowSource.";
            return false;
        }

        step.ObsAction = action;
        TryGetString(args, "obsScene", out var scene);
        TryGetString(args, "obsSource", out var source);
        step.ObsScene = NullIfEmpty(scene);
        step.ObsSource = NullIfEmpty(source);
        if (action is ObsActionType.SetCurrentProgramScene or ObsActionType.SetCurrentPreviewScene &&
            string.IsNullOrWhiteSpace(step.ObsScene))
        {
            error = action + " needs obsScene.";
            return false;
        }

        if (action is ObsActionType.ShowSource or ObsActionType.HideSource)
        {
            if (string.IsNullOrWhiteSpace(step.ObsScene))
            {
                error = action + " needs obsScene.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(step.ObsSource))
            {
                error = action + " needs obsSource.";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    private static bool TryCamera(JsonElement args, ActionStep step, out string error)
    {
        if (!TryGetString(args, "camera", out var camera))
        {
            error = "Camera needs camera, the name from list_cameras.";
            return false;
        }

        step.CameraName = camera;
        if (TryGetString(args, "cameraAction", out var actionText))
        {
            if (!TryParseCameraAction(actionText, out var action))
            {
                error = "cameraAction must be PresetCall, PresetSet, PanTilt, ZoomIn, ZoomOut, Home, Stop, or Absolute.";
                return false;
            }

            step.CameraAction = action;
        }
        else
        {
            step.CameraAction = CameraAction.PresetCall;
        }

        if (TryGetInt(args, "preset", out var preset))
        {
            if (preset is < CameraProtocol.PresetMinimum or > CameraProtocol.PresetMaximum)
            {
                error = "preset must be from 0 to 254.";
                return false;
            }

            step.Preset = preset;
        }
        else if (step.CameraAction is CameraAction.PresetCall or CameraAction.PresetSet)
        {
            error = "PresetCall and PresetSet need preset, an integer from 0 to 254.";
            return false;
        }

        if (step.CameraAction == CameraAction.PanTilt)
        {
            if (!TryGetString(args, "direction", out var directionText) ||
                !TryParseDirection(directionText, out var direction))
            {
                error = "PanTilt needs direction: Left, Right, Up, Down, UpLeft, UpRight, DownLeft, or DownRight.";
                return false;
            }

            step.Direction = direction;
        }

        step.PanSpeed = TryGetInt(args, "panSpeed", out var pan) ? pan : 5;
        step.TiltSpeed = TryGetInt(args, "tiltSpeed", out var tilt) ? tilt : 5;
        step.ZoomSpeed = TryGetInt(args, "zoomSpeed", out var zoom) ? zoom : 0;
        if (step.CameraAction is CameraAction.PanTilt or CameraAction.ZoomIn or CameraAction.ZoomOut)
        {
            if (!TryGetNumber(args, "seconds", out var seconds) || seconds <= 0 || seconds > 600)
            {
                error = "Timed camera moves need seconds greater than 0 and at most 600.";
                return false;
            }

            step.Seconds = seconds;
        }

        if (step.CameraAction == CameraAction.Absolute)
        {
            if (!TryGetString(args, "panPosition", out var panPosition) ||
                !TryGetString(args, "tiltPosition", out var tiltPosition))
            {
                error = "Absolute needs panPosition and tiltPosition as 4 hex digits, for example 0000.";
                return false;
            }

            try
            {
                step.PanPositionHex = CameraProtocol.NormalizeHex(panPosition);
                step.TiltPositionHex = CameraProtocol.NormalizeHex(tiltPosition);
            }
            catch (InvalidOperationException ex)
            {
                error = ex.Message;
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    private static bool TryMixer(JsonElement args, ActionStep step, out string error)
    {
        if (!TryGetString(args, "mixerAction", out var actionText) ||
            !Enum.TryParse(Compact(actionText), ignoreCase: true, out MixerAction action))
        {
            error = "Mixer needs mixerAction, for example MuteChannel, FadeChannel, or LoadSnapshot.";
            return false;
        }

        step.MixerAction = action;
        step.MixerChannel = TryGetInt(args, "mixerChannel", out var channel) ? channel : 1;
        if (step.MixerChannel < 1)
        {
            error = "mixerChannel must be 1 or higher.";
            return false;
        }

        if (TryGetNumber(args, "mixerLevel", out var level))
        {
            if (level is < 0 or > 1)
            {
                error = "mixerLevel must be from 0 to 1.";
                return false;
            }

            step.MixerLevel = level;
        }

        step.MixerMuteGroup = TryGetInt(args, "mixerMuteGroup", out var group) ? group : 1;
        if (step.MixerMuteGroup is < 1 or > 6)
        {
            error = "mixerMuteGroup must be from 1 to 6.";
            return false;
        }

        if (TryGetString(args, "mixerShow", out var show))
        {
            step.MixerShow = show;
        }

        if (TryGetString(args, "mixerSnapshot", out var snapshot))
        {
            step.MixerSnapshot = snapshot;
        }

        if (TryGetNumber(args, "seconds", out var seconds) && seconds >= 0)
        {
            step.Seconds = seconds;
        }

        if (action is MixerAction.LoadShow && string.IsNullOrWhiteSpace(step.MixerShow))
        {
            error = "LoadShow needs mixerShow.";
            return false;
        }

        if (action is MixerAction.LoadSnapshot &&
            (string.IsNullOrWhiteSpace(step.MixerShow) || string.IsNullOrWhiteSpace(step.MixerSnapshot)))
        {
            error = "LoadSnapshot needs mixerShow and mixerSnapshot.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static bool TryParseCameraAction(string text, out CameraAction action)
    {
        var key = Compact(text);
        if (key.Equals("presetcall", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("presetrecall", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("recall", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.PresetCall;
            return true;
        }

        if (key.Equals("presetset", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("savepreset", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.PresetSet;
            return true;
        }

        if (key.Equals("pantilt", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("pan", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("tilt", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.PanTilt;
            return true;
        }

        if (key.Equals("zoomin", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.ZoomIn;
            return true;
        }

        if (key.Equals("zoomout", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.ZoomOut;
            return true;
        }

        if (key.Equals("home", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.Home;
            return true;
        }

        if (key.Equals("stop", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.Stop;
            return true;
        }

        if (key.Equals("absolute", StringComparison.OrdinalIgnoreCase))
        {
            action = CameraAction.Absolute;
            return true;
        }

        action = default;
        return false;
    }

    public static bool TryParseDirection(string text, out PanTiltDirection direction)
    {
        var key = Compact(text);
        return Enum.TryParse(key, ignoreCase: true, out direction);
    }

    private static bool TryParseType(string text, out ActionStepType type)
    {
        var key = Compact(text);
        if (key.Equals("camera", StringComparison.OrdinalIgnoreCase))
        {
            type = ActionStepType.Camera;
            return true;
        }

        if (key.Equals("delay", StringComparison.OrdinalIgnoreCase))
        {
            type = ActionStepType.Delay;
            return true;
        }

        if (key.Equals("mixer", StringComparison.OrdinalIgnoreCase))
        {
            type = ActionStepType.Mixer;
            return true;
        }

        if (key.Equals("obs", StringComparison.OrdinalIgnoreCase))
        {
            type = ActionStepType.Obs;
            return true;
        }

        if (key.Equals("open", StringComparison.OrdinalIgnoreCase))
        {
            type = ActionStepType.Open;
            return true;
        }

        if (key.Equals("powershell", StringComparison.OrdinalIgnoreCase))
        {
            type = ActionStepType.PowerShell;
            return true;
        }

        type = default;
        return false;
    }

    private static bool Fail(string message, out string error)
    {
        error = message;
        return false;
    }

    private static bool TryGetString(JsonElement args, string name, out string value)
    {
        value = string.Empty;
        if (!args.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var text = element.GetString();
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        value = text.Trim();
        return true;
    }

    private static bool TryGetBoolean(JsonElement args, string name, out bool value)
    {
        value = false;
        if (!args.TryGetProperty(name, out var element) ||
            element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = element.GetBoolean();
        return true;
    }

    private static bool TryGetInt(JsonElement args, string name, out int value)
    {
        value = 0;
        if (!args.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        return element.TryGetInt32(out value);
    }

    private static bool TryGetNumber(JsonElement args, string name, out double value)
    {
        value = 0;
        if (!args.TryGetProperty(name, out var element))
        {
            return false;
        }

        if (element.ValueKind == JsonValueKind.Number)
        {
            return element.TryGetDouble(out value);
        }

        if (element.ValueKind == JsonValueKind.String &&
            double.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        return false;
    }

    private static string Compact(string text) =>
        text.Trim().Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("/", string.Empty, StringComparison.Ordinal);

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
