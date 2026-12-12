namespace CueScript;

/// <summary>Built-in profiles plus any user profiles loaded from a camera-types folder.</summary>
public sealed class CameraProfileCatalog
{
    public const string FolderName = "camera-types";

    private readonly List<CameraProfile> _profiles;

    private static readonly CameraProfileCatalog BuiltInCatalog = new(BuiltInCameraProfiles.Load());

    public static CameraProfileCatalog BuiltIn => BuiltInCatalog;

    /// <summary>The catalog the app uses. Tests pass a catalog explicitly and leave this on the built-ins.</summary>
    public static CameraProfileCatalog Active { get; set; } = BuiltInCatalog;

    public CameraProfileCatalog(IEnumerable<CameraProfile> profiles, IReadOnlyList<string>? loadErrors = null)
    {
        _profiles = profiles.ToList();
        LoadErrors = loadErrors ?? Array.Empty<string>();
    }

    /// <summary>The camera-types directory next to the config file that is loaded, or next to where it will be saved.</summary>
    public static string FolderFor(string? configPath, string? applicationDirectory)
    {
        var configFile = !string.IsNullOrWhiteSpace(configPath)
            ? configPath
            : AppConfig.PreferredSavePath(applicationDirectory ?? string.Empty);
        var directory = Path.GetDirectoryName(Path.GetFullPath(configFile));
        if (string.IsNullOrEmpty(directory))
        {
            directory = ".";
        }

        return Path.Combine(directory, FolderName);
    }

    /// <summary>
    /// Reads *.json from the folder. A file whose profile name matches a built-in replaces that profile.
    /// Later file names win when two files use the same profile name. Invalid files are listed and skipped.
    /// </summary>
    public static CameraProfileCatalog Load(string? folder)
    {
        var profiles = BuiltIn.Profiles.ToList();
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return new CameraProfileCatalog(profiles, errors);
        }

        foreach (var file in Directory.GetFiles(folder, "*.json").OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var profile = CameraProfile.Parse(File.ReadAllText(file));
                profile.SourcePath = file;
                profile.BuiltIn = false;
                var index = profiles.FindIndex(existing =>
                    string.Equals(CameraType.Canonical(existing.Name), profile.Name, StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                {
                    profile.OverridesBuiltIn = profiles[index].BuiltIn || profiles[index].OverridesBuiltIn;
                    profiles[index] = profile;
                }
                else
                {
                    profiles.Add(profile);
                }
            }
            catch (Exception ex) when (ex is CameraProfileException or IOException or UnauthorizedAccessException)
            {
                errors.Add(Path.GetFileName(file) + ": " + ex.Message);
            }
        }

        return new CameraProfileCatalog(profiles, errors);
    }

    public static string Save(string folder, CameraProfile profile)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new InvalidOperationException("Choose a camera-types folder before saving a profile.");
        }

        profile.Normalize();
        var errors = CameraProfileValidator.Validate(profile);
        if (errors.Count > 0)
        {
            throw new CameraProfileException(string.Join("\n", errors));
        }

        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileNameFor(profile.Name));
        File.WriteAllText(path, profile.ToJson());
        profile.BuiltIn = false;
        profile.SourcePath = path;
        return path;
    }

    public static void Delete(CameraProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.SourcePath))
        {
            throw new InvalidOperationException("Built-in profiles stay in the app. Duplicate one to make a copy you can delete.");
        }

        if (File.Exists(profile.SourcePath))
        {
            File.Delete(profile.SourcePath);
        }
    }

    public static string FileNameFor(string name)
    {
        var safe = CameraType.Canonical(name);
        foreach (var ch in Path.GetInvalidFileNameChars())
        {
            safe = safe.Replace(ch, '-');
        }

        return safe + ".json";
    }

    public IReadOnlyList<CameraProfile> Profiles => _profiles;

    public IReadOnlyList<string> LoadErrors { get; }

    public CameraProfile? Find(string? typeName)
    {
        var key = CameraType.Canonical(typeName);
        if (key.Length == 0)
        {
            return null;
        }

        for (var i = 0; i < _profiles.Count; i++)
        {
            if (string.Equals(CameraType.Canonical(_profiles[i].Name), key, StringComparison.OrdinalIgnoreCase))
            {
                return _profiles[i];
            }
        }

        return null;
    }

    public CameraProfile Require(string? typeName)
    {
        var profile = Find(typeName);
        if (profile is not null)
        {
            return profile;
        }

        var shown = string.IsNullOrWhiteSpace(typeName) ? "(blank)" : typeName.Trim();
        throw new InvalidOperationException("Camera type \"" + shown + "\" is not a known camera profile.");
    }
}
