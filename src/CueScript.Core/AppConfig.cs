using System.Text.Json;
using System.Text.Json.Serialization;

namespace CueScript;

public sealed class TriggerMapping
{
    /// <summary>Word or phrase to look for in a service line.</summary>
    [JsonPropertyName("word")]
    public string Word { get; set; } = string.Empty;

    /// <summary>Path to a .ps1 file. Relative paths are resolved against the config folder, then the app folder.</summary>
    [JsonPropertyName("scriptPath")]
    public string? ScriptPath { get; set; }

    /// <summary>Inline PowerShell, used when <see cref="ScriptPath"/> is empty.</summary>
    [JsonPropertyName("command")]
    public string? Command { get; set; }

    /// <summary>
    /// When true, the script runs only on the first of a consecutive run of lines
    /// that match this trigger. Later lines in the group have no script.
    /// Defaults to false, including when older config files omit the field.
    /// </summary>
    [JsonPropertyName("firstOfSeries")]
    public bool FirstOfSeries { get; set; }

    /// <summary>Built-in OBS action to run for this trigger. <see cref="ObsActionType.None"/> means no OBS action.</summary>
    [JsonPropertyName("obsAction")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ObsActionType ObsAction { get; set; } = ObsActionType.None;

    [JsonPropertyName("obsScene")]
    public string? ObsScene { get; set; }

    [JsonPropertyName("obsSource")]
    public string? ObsSource { get; set; }

    /// <summary>Optional secondary PowerShell script, run when the operator selects Alt.</summary>
    [JsonPropertyName("altScriptPath")]
    public string? AltScriptPath { get; set; }

    /// <summary>Optional secondary inline PowerShell, used when <see cref="AltScriptPath"/> is empty.</summary>
    [JsonPropertyName("altCommand")]
    public string? AltCommand { get; set; }

    /// <summary>Ordered Main steps (OBS, Open, Delay, PowerShell). Preferred over the legacy single-action fields.</summary>
    [JsonPropertyName("steps")]
    public List<ActionStep> Steps { get; set; } = new();

    /// <summary>Ordered Alt steps. Preferred over the legacy Alt script fields.</summary>
    [JsonPropertyName("altSteps")]
    public List<ActionStep> AltSteps { get; set; } = new();

    [JsonIgnore]
    public bool HasScript =>
        !string.IsNullOrWhiteSpace(ScriptPath) || !string.IsNullOrWhiteSpace(Command)
        || GetEffectiveSteps().Any(step => step.Type == ActionStepType.PowerShell && step.IsRunnable);

    [JsonIgnore]
    public bool HasObsAction =>
        ObsAction != ObsActionType.None
        || GetEffectiveSteps().Any(step => step.Type == ActionStepType.Obs && step.IsRunnable);

    [JsonIgnore]
    public bool HasAction => GetEffectiveSteps().Any(step => step.IsRunnable);

    [JsonIgnore]
    public bool HasAltScript => GetEffectiveAltSteps().Any(step => step.IsRunnable);

    public IReadOnlyList<ActionStep> GetEffectiveSteps()
    {
        if (Steps is { Count: > 0 })
        {
            return Steps;
        }

        return BuildLegacyMainSteps();
    }

    public IReadOnlyList<ActionStep> GetEffectiveAltSteps()
    {
        if (AltSteps is { Count: > 0 })
        {
            return AltSteps;
        }

        return BuildLegacyAltSteps();
    }

    /// <summary>
    /// Turns leftover 1.x single script/OBS fields into step lists when
    /// <see cref="Steps"/> or <see cref="AltSteps"/> are empty. Safe to call more than once.
    /// </summary>
    public void MigrateLegacyActions()
    {
        Steps ??= new List<ActionStep>();
        AltSteps ??= new List<ActionStep>();
        if (Steps.Count == 0)
        {
            Steps.AddRange(BuildLegacyMainSteps());
        }

        if (AltSteps.Count == 0)
        {
            AltSteps.AddRange(BuildLegacyAltSteps());
        }
    }

    /// <summary>Clears the old single-action fields so a saved config uses only step lists.</summary>
    public void ClearLegacyActionFields()
    {
        ScriptPath = null;
        Command = null;
        ObsAction = ObsActionType.None;
        ObsScene = null;
        ObsSource = null;
        AltScriptPath = null;
        AltCommand = null;
    }

    private List<ActionStep> BuildLegacyMainSteps()
    {
        var steps = new List<ActionStep>();
        if (ObsAction != ObsActionType.None)
        {
            steps.Add(new ActionStep
            {
                Type = ActionStepType.Obs,
                ObsAction = ObsAction,
                ObsScene = ObsScene,
                ObsSource = ObsSource
            });
        }

        if (!string.IsNullOrWhiteSpace(ScriptPath) || !string.IsNullOrWhiteSpace(Command))
        {
            steps.Add(new ActionStep
            {
                Type = ActionStepType.PowerShell,
                ScriptPath = ScriptPath,
                Command = Command
            });
        }

        return steps;
    }

    private List<ActionStep> BuildLegacyAltSteps()
    {
        var steps = new List<ActionStep>();
        if (!string.IsNullOrWhiteSpace(AltScriptPath) || !string.IsNullOrWhiteSpace(AltCommand))
        {
            steps.Add(new ActionStep
            {
                Type = ActionStepType.PowerShell,
                ScriptPath = AltScriptPath,
                Command = AltCommand
            });
        }

        return steps;
    }
}

public sealed class AppConfig
{
    public const string FileName = "config.json";
    public const string AppFolderName = "cuescript";
    public const int DefaultDelaySeconds = 3;
    public const int DefaultRecordingStopWarningSeconds = RecordingLeaveWatch.DefaultWarningSeconds;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>Optional page shown on the Web page tab and used by Import page.</summary>
    [JsonPropertyName("webPageUrl")]
    public string? WebPageUrl { get; set; }

    /// <summary>Legacy key. Used as the web page when <see cref="WebPageUrl"/> and <see cref="BulletinPageUrl"/> are empty.</summary>
    [JsonPropertyName("bulletinUrl")]
    public string? BulletinUrl { get; set; }

    [JsonPropertyName("delaySeconds")]
    public int DelaySeconds { get; set; } = DefaultDelaySeconds;

    /// <summary>When true, a cue with a clock time is highlighted once that time is reached. Off by default.</summary>
    [JsonPropertyName("autoAdvanceByTime")]
    public bool AutoAdvanceByTime { get; set; }

    public const int DefaultMcpPort = 8765;

    /// <summary>When true, the app accepts MCP clients on 127.0.0.1. Off by default.</summary>
    [JsonPropertyName("mcpEnabled")]
    public bool McpEnabled { get; set; }

    /// <summary>Loopback port for the MCP HTTP endpoint. Default 8765.</summary>
    [JsonPropertyName("mcpPort")]
    public int McpPort { get; set; } = DefaultMcpPort;

    /// <summary>
    /// Optional bearer token for the MCP endpoint. Null or empty means no auth.
    /// Never write this value to the log.
    /// </summary>
    [JsonPropertyName("mcpToken")]
    public string? McpToken { get; set; }

    /// <summary>Last cue-list file the operator loaded. Reload and the next launch open it when the file still exists.</summary>
    [JsonPropertyName("cueListPath")]
    public string? CueListPath { get; set; }

    /// <summary>Image board JSON the Board screen opens at startup. Set when a board is opened or created.</summary>
    [JsonPropertyName("imageBoardPath")]
    public string? ImageBoardPath { get; set; }

    [JsonPropertyName("obs")]
    public ObsConnectionOptions Obs { get; set; } = new();

    [JsonPropertyName("triggers")]
    public List<TriggerMapping> Triggers { get; set; } = new();

    /// <summary>Steps for the synthetic Begin line at the top of the order list. Empty by default.</summary>
    [JsonPropertyName("begin")]
    public TriggerMapping Begin { get; set; } = BookendMapping("Begin");

    /// <summary>Steps for the synthetic End line at the bottom of the order list. Empty by default.</summary>
    [JsonPropertyName("end")]
    public TriggerMapping End { get; set; } = BookendMapping("End");

    [JsonPropertyName("cameras")]
    public List<CameraDevice> Cameras { get; set; } = new();

    [JsonPropertyName("mixer")]
    public MixerSettings Mixer { get; set; } = new();

    /// <summary>Timeouts and retry intervals. Omitted keys keep the built-in defaults.</summary>
    [JsonPropertyName("timeouts")]
    public TimeoutSettings Timeouts { get; set; } = new();

    /// <summary>Image board tunables. Omitted keys keep the built-in defaults.</summary>
    [JsonPropertyName("board")]
    public BoardSettings Board { get; set; } = new();

    /// <summary>"dark" (default) or "light".</summary>
    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "dark";

    /// <summary>Legacy web-page key. Prefer <see cref="WebPageUrl"/>.</summary>
    [JsonPropertyName("bulletinPageUrl")]
    public string? BulletinPageUrl { get; set; }

    [JsonPropertyName("window")]
    public WindowPlacement? Window { get; set; }

    /// <summary>Rename OBS recordings after the service item that was selected when recording started.</summary>
    [JsonPropertyName("nameRecordings")]
    public bool NameRecordings { get; set; } = true;

    /// <summary>Recording name format. Tokens: {date} {time} {item} {option} {trigger}.</summary>
    [JsonPropertyName("recordingNameFormat")]
    public string RecordingNameFormat { get; set; } = RecordingNaming.DefaultFormat;

    /// <summary>
    /// Seconds to wait after leaving a cue that started an OBS recording before
    /// auto-stopping. Default 10. 0 stops as soon as the highlight leaves.
    /// </summary>
    [JsonPropertyName("recordingStopWarningSeconds")]
    public int RecordingStopWarningSeconds { get; set; } = DefaultRecordingStopWarningSeconds;

    [JsonIgnore]
    public string? LoadedFromPath { get; set; }

    [JsonIgnore]
    public bool IsLightTheme => string.Equals(Theme?.Trim(), "light", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public string EffectiveWebPageUrl
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(WebPageUrl))
            {
                return WebPageUrl.Trim();
            }

            if (!string.IsNullOrWhiteSpace(BulletinPageUrl))
            {
                return BulletinPageUrl.Trim();
            }

            if (!string.IsNullOrWhiteSpace(BulletinUrl))
            {
                return BulletinUrl.Trim();
            }

            return string.Empty;
        }
    }

    public TimeSpan Delay => TimeSpan.FromSeconds(Math.Max(0, DelaySeconds));

    public static AppConfig CreateDefault()
    {
        return new AppConfig
        {
            DelaySeconds = DefaultDelaySeconds,
            Obs = new ObsConnectionOptions(),
            Cameras = new List<CameraDevice>(),
            Triggers =
            [
                new TriggerMapping
                {
                    Word = "Pre-show",
                    Steps = [SceneStep("Wide")]
                },
                new TriggerMapping
                {
                    Word = "Welcome",
                    Steps =
                    [
                        SceneStep("Host"),
                        PowerShellStep("scripts/example-cue.ps1")
                    ]
                },
                new TriggerMapping
                {
                    Word = "Segment",
                    FirstOfSeries = true,
                    Steps = [SceneStep("Program")]
                },
                new TriggerMapping
                {
                    Word = "Break",
                    Steps = [SceneStep("Holding")]
                },
                new TriggerMapping
                {
                    Word = "Closing",
                    Steps = [SceneStep("Wide")]
                }
            ]
        };
    }

    public static AppConfig LoadFromJson(string json, string? loadedFromPath = null)
    {
        var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
        config.LoadedFromPath = loadedFromPath;
        if (config.DelaySeconds < 0)
        {
            config.DelaySeconds = 0;
        }

        config.RecordingStopWarningSeconds = RecordingLeaveWatch.NormalizeSeconds(config.RecordingStopWarningSeconds);

        config.Triggers ??= new List<TriggerMapping>();
        foreach (var trigger in config.Triggers)
        {
            trigger.Steps ??= new List<ActionStep>();
            trigger.AltSteps ??= new List<ActionStep>();
            trigger.MigrateLegacyActions();
        }

        config.Begin = EnsureBookend(config.Begin, "Begin");
        config.End = EnsureBookend(config.End, "End");
        config.EnsureDevices();

        config.Obs ??= new ObsConnectionOptions();
        if (string.IsNullOrWhiteSpace(config.Obs.Host))
        {
            config.Obs.Host = ObsConnectionOptions.DefaultHost;
        }

        if (config.Obs.Port is < 1 or > 65535)
        {
            config.Obs.Port = ObsConnectionOptions.DefaultPort;
        }

        if (config.McpPort is < 1 or > 65535)
        {
            config.McpPort = DefaultMcpPort;
        }

        config.McpToken = string.IsNullOrWhiteSpace(config.McpToken) ? null : config.McpToken.Trim();
        config.Timeouts ??= new TimeoutSettings();
        config.Timeouts.Normalize();
        config.Board ??= new BoardSettings();
        config.Board.Normalize();
        config.ImageBoardPath = string.IsNullOrWhiteSpace(config.ImageBoardPath) ? null : config.ImageBoardPath.Trim();
        NormalizeDevicePorts(config);

        return config;
    }

    public static AppConfig LoadFile(string path)
    {
        var json = File.ReadAllText(path);
        return LoadFromJson(json, path);
    }

    /// <summary>
    /// Loads config.json next to the exe if it exists, otherwise %AppData%\cuescript\config.json.
    /// If neither exists, returns built-in defaults (not yet saved).
    /// </summary>
    public static AppConfig LoadOrDefault(string applicationDirectory)
    {
        foreach (var path in CandidatePaths(applicationDirectory))
        {
            if (File.Exists(path))
            {
                return LoadFile(path);
            }
        }

        var config = CreateDefault();
        config.LoadedFromPath = null;
        return config;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public void Save(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, ToJson());
        LoadedFromPath = path;
    }

    public string SavePreferred(string applicationDirectory)
    {
        var path = !string.IsNullOrWhiteSpace(LoadedFromPath)
            ? LoadedFromPath
            : PreferredSavePath(applicationDirectory);
        Save(path);
        return path;
    }

    public static IEnumerable<string> CandidatePaths(string applicationDirectory)
    {
        if (!string.IsNullOrWhiteSpace(applicationDirectory))
        {
            yield return Path.Combine(applicationDirectory, FileName);
        }

        yield return GetAppDataPath();
    }

    public static string GetAppDataPath()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(root))
        {
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        }

        return Path.Combine(root, AppFolderName, FileName);
    }

    public static string PreferredSavePath(string applicationDirectory)
    {
        if (!string.IsNullOrWhiteSpace(applicationDirectory))
        {
            try
            {
                var nextToExe = Path.Combine(applicationDirectory, FileName);
                var dir = applicationDirectory;
                if (Directory.Exists(dir) && IsDirectoryWritable(dir))
                {
                    return nextToExe;
                }
            }
            catch (Exception)
            {
                // Fall through to AppData.
            }
        }

        return GetAppDataPath();
    }

    public void EnsureDevices()
    {
        Cameras ??= new List<CameraDevice>();
        Mixer ??= new MixerSettings();
        Timeouts ??= new TimeoutSettings();
    }

    private static void NormalizeDevicePorts(AppConfig config)
    {
        foreach (var camera in config.Cameras)
        {
            camera.Type = string.IsNullOrWhiteSpace(camera.Type)
                ? CameraType.PTZOptics
                : CameraType.Canonical(camera.Type);
            if (camera.Port is < 1 or > 65535)
            {
                camera.Port = CameraDevice.DefaultHttpPort;
            }
        }

        if (config.Mixer.Port is < 1 or > 65535)
        {
            config.Mixer.Port = MixerSettings.DefaultPort;
        }
    }

    public static string? ResolveScriptPath(string? scriptPath, string? configDirectory, string? applicationDirectory)
    {
        if (string.IsNullOrWhiteSpace(scriptPath))
        {
            return null;
        }

        if (Path.IsPathRooted(scriptPath))
        {
            return scriptPath;
        }

        foreach (var root in new[] { configDirectory, applicationDirectory })
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                continue;
            }

            var combined = Path.GetFullPath(Path.Combine(root, scriptPath));
            if (File.Exists(combined))
            {
                return combined;
            }
        }

        if (!string.IsNullOrWhiteSpace(configDirectory))
        {
            return Path.GetFullPath(Path.Combine(configDirectory, scriptPath));
        }

        if (!string.IsNullOrWhiteSpace(applicationDirectory))
        {
            return Path.GetFullPath(Path.Combine(applicationDirectory, scriptPath));
        }

        return scriptPath;
    }

    public static TriggerMapping BookendMapping(string word) => new()
    {
        Word = word
    };

    public static TriggerMapping EnsureBookend(TriggerMapping? mapping, string word)
    {
        mapping ??= BookendMapping(word);
        mapping.Word = word;
        mapping.FirstOfSeries = false;
        mapping.Steps ??= new List<ActionStep>();
        mapping.AltSteps ??= new List<ActionStep>();
        mapping.MigrateLegacyActions();
        return mapping;
    }

    public static ActionStep SceneStep(string scene) => new()
    {
        Type = ActionStepType.Obs,
        ObsAction = ObsActionType.SetCurrentProgramScene,
        ObsScene = scene
    };

    public static ActionStep OpenStep(string path, string? arguments = null) => new()
    {
        Type = ActionStepType.Open,
        Path = path,
        Arguments = arguments
    };

    public static ActionStep DelayStep(double seconds) => new()
    {
        Type = ActionStepType.Delay,
        Seconds = seconds
    };

    public static ActionStep PowerShellStep(string scriptPath) => new()
    {
        Type = ActionStepType.PowerShell,
        ScriptPath = scriptPath
    };

    private static bool IsDirectoryWritable(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, $".cuescript-write-{Guid.NewGuid():N}");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>Main window size and position remembered between runs.</summary>
public sealed class WindowPlacement
{
    [System.Text.Json.Serialization.JsonPropertyName("width")]
    public int Width { get; set; }

    [System.Text.Json.Serialization.JsonPropertyName("height")]
    public int Height { get; set; }

    [System.Text.Json.Serialization.JsonPropertyName("left")]
    public int? Left { get; set; }

    [System.Text.Json.Serialization.JsonPropertyName("top")]
    public int? Top { get; set; }

    [System.Text.Json.Serialization.JsonPropertyName("maximized")]
    public bool Maximized { get; set; }
}
