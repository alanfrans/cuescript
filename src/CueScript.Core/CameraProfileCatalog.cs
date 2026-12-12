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
