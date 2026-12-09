using System.Diagnostics;
using System.Text.Json.Serialization;

namespace CueScript;

public enum ActionStepType
{
    Obs,
    Open,
    Delay,
    PowerShell,
    Skipped,
    Camera,
    Mixer
}

public sealed class ActionStep
{
    [JsonPropertyName("type")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ActionStepType Type { get; set; }

    [JsonPropertyName("obsAction")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ObsActionType ObsAction { get; set; } = ObsActionType.None;

    [JsonPropertyName("obsScene")]
    public string? ObsScene { get; set; }

    [JsonPropertyName("obsSource")]
    public string? ObsSource { get; set; }

    /// <summary>File, program, shortcut, or URL for an Open step.</summary>
    [JsonPropertyName("path")]
    public string? Path { get; set; }

    [JsonPropertyName("arguments")]
    public string? Arguments { get; set; }

    /// <summary>Delay length in seconds. Decimals are allowed.</summary>
    [JsonPropertyName("seconds")]
    public double Seconds { get; set; }

    /// <summary>
    /// When true, a Delay step ends as soon as the highlight moves to a different line,
    /// and the steps after it run immediately. Switching Main and Alt on the same line
    /// does not count. Omitted from JSON when false so older configs stay unchanged.
    /// </summary>
    [JsonPropertyName("endEarlyOnLeave")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool EndEarlyOnLeave { get; set; }

    [JsonPropertyName("scriptPath")]
    public string? ScriptPath { get; set; }

    [JsonPropertyName("command")]
    public string? Command { get; set; }

    /// <summary>Why a Skipped step was not mapped (for Stream Deck import).</summary>
    [JsonPropertyName("note")]
    public string? Note { get; set; }

    /// <summary>Camera name from Settings (Camera steps).</summary>
    [JsonPropertyName("camera")]
    public string? CameraName { get; set; }

    /// <summary>Several cameras for one step, like AllCams. When empty, <see cref="CameraName"/> is used.</summary>
    [JsonPropertyName("cameras")]
    public List<string>? CameraNames { get; set; }

    [JsonPropertyName("cameraAction")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public CameraAction CameraAction { get; set; }

    [JsonPropertyName("preset")]
    public int Preset { get; set; }

    [JsonPropertyName("direction")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public PanTiltDirection Direction { get; set; }

    [JsonPropertyName("panSpeed")]
    public int PanSpeed { get; set; }

    [JsonPropertyName("tiltSpeed")]
    public int TiltSpeed { get; set; }

    [JsonPropertyName("zoomSpeed")]
    public int ZoomSpeed { get; set; }

    /// <summary>PTZOptics absolute pan position, 4 hex digits.</summary>
    [JsonPropertyName("panPosition")]
    public string? PanPositionHex { get; set; }

    [JsonPropertyName("tiltPosition")]
    public string? TiltPositionHex { get; set; }

    [JsonPropertyName("mixerAction")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public MixerAction MixerAction { get; set; }

    /// <summary>Mixer input channel, 1-based (channel 1 is protocol i.0).</summary>
    [JsonPropertyName("mixerChannel")]
    public int MixerChannel { get; set; } = 1;

    /// <summary>Fader level 0 to 1.</summary>
    [JsonPropertyName("mixerLevel")]
    public double MixerLevel { get; set; }

    [JsonPropertyName("mixerMuteGroup")]
    public int MixerMuteGroup { get; set; } = 1;

    [JsonPropertyName("mixerShow")]
    public string? MixerShow { get; set; }

    [JsonPropertyName("mixerSnapshot")]
    public string? MixerSnapshot { get; set; }

    [JsonIgnore]
    public bool IsRunnable => Type switch
    {
        ActionStepType.Obs => ObsAction != ObsActionType.None,
        ActionStepType.Open => !string.IsNullOrWhiteSpace(Path),
        ActionStepType.Delay => Seconds >= 0,
        ActionStepType.PowerShell => !string.IsNullOrWhiteSpace(ScriptPath) || !string.IsNullOrWhiteSpace(Command),
        ActionStepType.Skipped => false,
        ActionStepType.Camera => HasCamera(),
        ActionStepType.Mixer => true,
        _ => false
    };

    public string Describe()
    {
        return Type switch
        {
            ActionStepType.Obs => DescribeObs(),
            ActionStepType.Open => string.IsNullOrWhiteSpace(Arguments)
                ? "Open " + (Path ?? "")
                : "Open " + Path + " " + Arguments,
            ActionStepType.Delay => DescribeDelay(),
            ActionStepType.PowerShell => !string.IsNullOrWhiteSpace(ScriptPath)
                ? "PowerShell: " + ScriptPath
                : "PowerShell: " + (Command ?? ""),
            ActionStepType.Skipped => string.IsNullOrWhiteSpace(Note) ? "Skipped (unknown action)" : "Skipped: " + Note,
            ActionStepType.Camera => CameraProtocol.Describe(this),
            ActionStepType.Mixer => MixerProtocol.Describe(this),
            _ => Type.ToString()
        };
    }

    private string DescribeObs()
    {
        var name = ObsActionNames.DisplayName(ObsAction);
        return ObsAction switch
        {
            ObsActionType.SetCurrentProgramScene => "OBS: switch program scene to “" + (ObsScene ?? "") + "”",
            ObsActionType.SetCurrentPreviewScene => "OBS: switch preview scene to “" + (ObsScene ?? "") + "”",
            ObsActionType.TriggerStudioModeTransition => "OBS: studio mode transition",
            ObsActionType.ShowSource => "OBS: show “" + (ObsSource ?? "") + "” in “" + (ObsScene ?? "") + "”",
            ObsActionType.HideSource => "OBS: hide “" + (ObsSource ?? "") + "” in “" + (ObsScene ?? "") + "”",
            _ => "OBS: " + name
        };
    }

    private string DescribeDelay()
    {
        var text = Seconds == 1 ? "Delay 1 second" : "Delay " + FormatSeconds(Seconds) + " seconds";
        return EndEarlyOnLeave ? text + " (ends early if you move on)" : text;
    }

    private static string FormatSeconds(double seconds)
    {
        if (Math.Abs(seconds - Math.Round(seconds)) < 0.0005)
        {
            return ((int)Math.Round(seconds)).ToString();
        }

        return seconds.ToString("0.###");
    }

    public ActionStep Clone() => new()
    {
        Type = Type,
        ObsAction = ObsAction,
        ObsScene = ObsScene,
        ObsSource = ObsSource,
        Path = Path,
        Arguments = Arguments,
        Seconds = Seconds,
        EndEarlyOnLeave = EndEarlyOnLeave,
        ScriptPath = ScriptPath,
        Command = Command,
        Note = Note,
        CameraName = CameraName,
        CameraNames = CameraNames is null ? null : new List<string>(CameraNames),
        CameraAction = CameraAction,
        Preset = Preset,
        Direction = Direction,
        PanSpeed = PanSpeed,
        TiltSpeed = TiltSpeed,
        ZoomSpeed = ZoomSpeed,
        PanPositionHex = PanPositionHex,
        TiltPositionHex = TiltPositionHex,
        MixerAction = MixerAction,
        MixerChannel = MixerChannel,
        MixerLevel = MixerLevel,
        MixerMuteGroup = MixerMuteGroup,
        MixerShow = MixerShow,
        MixerSnapshot = MixerSnapshot
    };

    private bool HasCamera() =>
        !string.IsNullOrWhiteSpace(CameraName) || (CameraNames is { Count: > 0 });
}

/// <summary>
/// Builds a process start info for Stream Deck-style Open steps.
/// Batch files (.bat / .cmd) are launched with cmd /c, the working directory
/// set to the file's folder, and no console window. Other files, programs,
/// and URLs use ShellExecute (hidden if the host allows it).
/// </summary>
public static class OpenLaunch
{
    public static bool IsBatchFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        return path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)
               || path.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsUrl(string? path)
    {
        return !string.IsNullOrWhiteSpace(path)
               && (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                   || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                   || path.StartsWith("file://", StringComparison.OrdinalIgnoreCase));
    }

    public static ProcessStartInfo CreateStartInfo(string path, string? arguments = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        path = path.Trim();
        arguments = string.IsNullOrWhiteSpace(arguments) ? null : arguments.Trim();

        if (IsBatchFile(path))
        {
            var directory = TryGetDirectory(path);
            var args = arguments is null
                ? "/c \"" + path + "\""
                : "/c \"" + path + "\" " + arguments;
            return new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = args,
                WorkingDirectory = directory ?? Environment.CurrentDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
        }

        var info = new ProcessStartInfo
        {
            FileName = path,
            Arguments = arguments ?? string.Empty,
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            ErrorDialog = false
        };
        if (!IsUrl(path))
        {
            var directory = TryGetDirectory(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                info.WorkingDirectory = directory;
            }
        }

        return info;
    }

    private static string? TryGetDirectory(string path)
    {
        if (IsUrl(path))
        {
            return null;
        }

        // Keep c:\folder\file.bat working even when unit tests run on Linux.
        if (path.Length >= 3
            && char.IsLetter(path[0])
            && path[1] == ':'
            && (path[2] == '\\' || path[2] == '/'))
        {
            var slash = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
            if (slash > 2)
            {
                return path[..slash];
            }
        }

        try
        {
            if (!System.IO.Path.IsPathRooted(path))
            {
                return null;
            }

            var directory = System.IO.Path.GetDirectoryName(path);
            return string.IsNullOrWhiteSpace(directory) ? null : directory;
        }
        catch
        {
            return null;
        }
    }
}
