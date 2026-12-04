using System.Text.Json;
using System.Text.Json.Serialization;

namespace ObsScript;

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

    [JsonIgnore]
    public bool HasScript =>
        !string.IsNullOrWhiteSpace(ScriptPath) || !string.IsNullOrWhiteSpace(Command);
}

public sealed class AppConfig
{
    public const string FileName = "config.json";
    public const string AppFolderName = "obsscript";
    public const string DefaultBulletinUrl = "https://bulletin.lpcc.us";
    public const int DefaultDelaySeconds = 3;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    [JsonPropertyName("bulletinUrl")]
    public string BulletinUrl { get; set; } = DefaultBulletinUrl;

    [JsonPropertyName("delaySeconds")]
    public int DelaySeconds { get; set; } = DefaultDelaySeconds;

    [JsonPropertyName("triggers")]
    public List<TriggerMapping> Triggers { get; set; } = new();

    [JsonIgnore]
    public string? LoadedFromPath { get; set; }

    public TimeSpan Delay => TimeSpan.FromSeconds(Math.Max(0, DelaySeconds));

    public static AppConfig CreateDefault()
    {
        return new AppConfig
        {
            BulletinUrl = DefaultBulletinUrl,
            DelaySeconds = DefaultDelaySeconds,
            Triggers =
            [
                new TriggerMapping
                {
                    Word = "Song",
                    ScriptPath = "scripts/example-song.ps1"
                },
                new TriggerMapping
                {
                    Word = "Message",
                    ScriptPath = "scripts/example-sermon.ps1"
                },
                new TriggerMapping
                {
                    Word = "Sermon",
                    ScriptPath = "scripts/example-sermon.ps1"
                },
                new TriggerMapping
                {
                    Word = "Scripture",
                    ScriptPath = "scripts/example-scripture.ps1"
                },
                new TriggerMapping
                {
                    Word = "Announcements",
                    Command = "Write-Output 'Announcements (placeholder — point this at an OBS scene script if you want)'"
                }
            ]
        };
    }

    public static AppConfig LoadFromJson(string json, string? loadedFromPath = null)
    {
        var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
        config.LoadedFromPath = loadedFromPath;
        if (string.IsNullOrWhiteSpace(config.BulletinUrl))
        {
            config.BulletinUrl = DefaultBulletinUrl;
        }

        if (config.DelaySeconds < 0)
        {
            config.DelaySeconds = 0;
        }

        config.Triggers ??= new List<TriggerMapping>();
        return config;
    }

    public static AppConfig LoadFile(string path)
    {
        var json = File.ReadAllText(path);
        return LoadFromJson(json, path);
    }

    /// <summary>
    /// Loads config.json next to the exe if it exists, otherwise %AppData%\obsscript\config.json.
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

    private static bool IsDirectoryWritable(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, $".obsscript-write-{Guid.NewGuid():N}");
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
