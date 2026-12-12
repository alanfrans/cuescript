using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CueScript;

public sealed class CameraProfileException : InvalidOperationException
{
    public CameraProfileException(string message)
        : base(message)
    {
    }
}

/// <summary>Speed and preset limits applied when a profile template is filled in.</summary>
public sealed class CameraRanges
{
    [JsonPropertyName("presetMin")]
    public int PresetMin { get; set; }

    [JsonPropertyName("presetMax")]
    public int PresetMax { get; set; } = 254;

    [JsonPropertyName("panSpeedMin")]
    public int PanSpeedMin { get; set; }

    [JsonPropertyName("panSpeedMax")]
    public int PanSpeedMax { get; set; } = 100;

    [JsonPropertyName("tiltSpeedMin")]
    public int TiltSpeedMin { get; set; }

    [JsonPropertyName("tiltSpeedMax")]
    public int TiltSpeedMax { get; set; } = 100;

    [JsonPropertyName("zoomSpeedMin")]
    public int ZoomSpeedMin { get; set; }

    [JsonPropertyName("zoomSpeedMax")]
    public int ZoomSpeedMax { get; set; } = 254;
}

/// <summary>One command inside an action. HTTP uses a URL template. VISCA uses a hex-byte template.</summary>
public sealed class CameraCommandTemplate
{
    [JsonPropertyName("method")]
    public string Method { get; set; } = "GET";

    [JsonPropertyName("template")]
    public string Template { get; set; } = string.Empty;
}

/// <summary>An action key such as presetRecall or panLeft, and the optional key to run when the move has a duration.</summary>
public sealed class CameraActionDefinition
{
    [JsonPropertyName("commands")]
    public List<CameraCommandTemplate> Commands { get; set; } = new();

    [JsonPropertyName("stop")]
    public string? Stop { get; set; }
}

/// <summary>
/// A data-driven camera type. Built-in profiles and files in the camera-types folder use the same JSON shape.
/// </summary>
public sealed class CameraProfile
{
    public const int NameMaxLength = 40;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>http or visca.</summary>
    [JsonPropertyName("protocol")]
    public string Protocol { get; set; } = "http";

    /// <summary>For VISCA: udp-sony or tcp-raw. Omitted for HTTP.</summary>
    [JsonPropertyName("transport")]
    public string? Transport { get; set; }

    [JsonPropertyName("defaultPort")]
    public int DefaultPort { get; set; } = CameraDevice.DefaultHttpPort;

    /// <summary>none or digest. Digest is HTTP only.</summary>
    [JsonPropertyName("auth")]
    public string Auth { get; set; } = "none";

    /// <summary>Default VISCA address, 1-7. A camera can override it with "address".</summary>
    [JsonPropertyName("cameraAddress")]
    public int CameraAddress { get; set; } = 1;

    [JsonPropertyName("notes")]
    public string? Notes { get; set; }

    [JsonPropertyName("ranges")]
    public CameraRanges Ranges { get; set; } = new();

    [JsonPropertyName("actions")]
    public Dictionary<string, CameraActionDefinition> Actions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool BuiltIn { get; set; }

    [JsonIgnore]
    public string? SourcePath { get; set; }

    [JsonIgnore]
    public bool OverridesBuiltIn { get; set; }

    [JsonIgnore]
    public bool IsVisca => string.Equals(Protocol, "visca", StringComparison.Ordinal);

    [JsonIgnore]
    public bool UseDigest => string.Equals(Auth, "digest", StringComparison.Ordinal);

    public bool UsesPlaceholder(string name)
    {
        var token = "{" + name + "}";
        foreach (var action in Actions.Values)
        {
            foreach (var command in action.Commands)
            {
                if (command.Template.Contains(token, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public bool TryGetAction(string key, out CameraActionDefinition action)
    {
        if (Actions.TryGetValue(key, out var found) && found is not null)
        {
            action = found;
            return true;
        }

        action = null!;
        return false;
    }

    public void Normalize()
    {
        Name = CameraType.Canonical(Name);
        Protocol = (Protocol ?? string.Empty).Trim().ToLowerInvariant();
        Auth = string.IsNullOrWhiteSpace(Auth) ? "none" : Auth.Trim().ToLowerInvariant();
        Transport = string.IsNullOrWhiteSpace(Transport) ? null : Transport.Trim().ToLowerInvariant();
        if (CameraAddress == 0)
        {
            CameraAddress = 1;
        }

        Ranges ??= new CameraRanges();
        var actions = new Dictionary<string, CameraActionDefinition>(StringComparer.OrdinalIgnoreCase);
        if (Actions is not null)
        {
            foreach (var pair in Actions)
            {
                var action = pair.Value ?? new CameraActionDefinition();
                var commands = new List<CameraCommandTemplate>();
                if (action.Commands is not null)
                {
                    foreach (var command in action.Commands)
                    {
                        if (command is null)
                        {
                            continue;
                        }

                        command.Method = string.IsNullOrWhiteSpace(command.Method)
                            ? "GET"
                            : command.Method.Trim().ToUpperInvariant();
                        command.Template ??= string.Empty;
                        commands.Add(command);
                    }
                }

                action.Commands = commands;
                action.Stop = string.IsNullOrWhiteSpace(action.Stop) ? null : action.Stop.Trim();
                actions[pair.Key.Trim()] = action;
            }
        }

        Actions = actions;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static CameraProfile Parse(string json)
    {
        CameraProfile profile;
        try
        {
            profile = JsonSerializer.Deserialize<CameraProfile>(json, JsonOptions)
                ?? throw new CameraProfileException("Camera profile JSON is empty.");
        }
        catch (CameraProfileException)
        {
            throw;
        }
        catch (JsonException ex)
        {
            throw new CameraProfileException("Camera profile JSON is not valid: " + ex.Message);
        }

        profile.Normalize();
        var errors = CameraProfileValidator.Validate(profile);
        if (errors.Count > 0)
        {
            throw new CameraProfileException(string.Join("\n", errors));
        }

        return profile;
    }

    public CameraProfile Clone()
    {
        var copy = Parse(ToJson());
        copy.BuiltIn = false;
        copy.SourcePath = null;
        copy.OverridesBuiltIn = false;
        return copy;
    }
}

public static class CameraProfileValidator
{
    public static IReadOnlyList<string> Validate(CameraProfile profile)
    {
        profile.Normalize();
        var errors = new List<string>();
        var name = string.IsNullOrWhiteSpace(profile.Name) ? "(unnamed)" : profile.Name;
        string Say(string message) => "Profile \"" + name + "\": " + message;

        if (profile.Name.Length is < 1 or > CameraProfile.NameMaxLength || profile.Name.Any(IsForbiddenNameChar))
        {
            errors.Add(Say("Camera profile name must be 1-" + CameraProfile.NameMaxLength
                + " characters and cannot include \\ / : * ? \" < > |."));
        }

        if (profile.Protocol is not ("http" or "visca"))
        {
            errors.Add(Say("Protocol must be \"http\" or \"visca\"."));
        }

        if (profile.DefaultPort is < 1 or > 65535)
        {
            errors.Add(Say("Default port must be from 1 to 65535."));
        }

        if (profile.Auth is not ("none" or "digest"))
        {
            errors.Add(Say("Auth must be \"none\" or \"digest\"."));
        }

        if (profile.IsVisca)
        {
            if (profile.Transport is not ("udp-sony" or "tcp-raw"))
            {
                errors.Add(Say("VISCA transport must be \"udp-sony\" or \"tcp-raw\"."));
            }

            if (profile.UseDigest)
            {
                errors.Add(Say("Digest auth is only for HTTP profiles."));
            }

            if (profile.CameraAddress is < 1 or > 7)
            {
                errors.Add(Say("VISCA camera address must be from 1 to 7."));
            }

            CheckViscaRange(errors, Say, "pan speed", profile.Ranges.PanSpeedMin, profile.Ranges.PanSpeedMax, 1, 24, "0x01-0x18");
            CheckViscaRange(errors, Say, "tilt speed", profile.Ranges.TiltSpeedMin, profile.Ranges.TiltSpeedMax, 1, 20, "0x01-0x14");
            CheckViscaRange(errors, Say, "zoom speed", profile.Ranges.ZoomSpeedMin, profile.Ranges.ZoomSpeedMax, 0, 7, "0x00-0x07");
            if (profile.Ranges.PresetMin < 0 || profile.Ranges.PresetMax > 255 || profile.Ranges.PresetMin > profile.Ranges.PresetMax)
            {
                errors.Add(Say("VISCA preset must fit in one byte (0-255), and the minimum cannot be greater than the maximum. This profile declares "
                    + profile.Ranges.PresetMin.ToString(CultureInfo.InvariantCulture) + "-"
                    + profile.Ranges.PresetMax.ToString(CultureInfo.InvariantCulture) + "."));
            }
        }
        else
        {
            if (profile.Transport is not null)
            {
                errors.Add(Say("Transport is only for VISCA profiles. Remove it, or set protocol to \"visca\"."));
            }

            CheckHttpRange(errors, Say, "Preset", profile.Ranges.PresetMin, profile.Ranges.PresetMax);
            CheckHttpRange(errors, Say, "Pan speed", profile.Ranges.PanSpeedMin, profile.Ranges.PanSpeedMax);
            CheckHttpRange(errors, Say, "Tilt speed", profile.Ranges.TiltSpeedMin, profile.Ranges.TiltSpeedMax);
            CheckHttpRange(errors, Say, "Zoom speed", profile.Ranges.ZoomSpeedMin, profile.Ranges.ZoomSpeedMax);
        }

        if (profile.Actions.Count == 0)
        {
            errors.Add(Say("A camera profile needs at least one action."));
        }

        foreach (var pair in profile.Actions)
        {
            if (!IsActionKey(pair.Key))
            {
                errors.Add(Say("Action key \"" + pair.Key + "\" must be 1-40 letters or digits."));
            }

            var action = pair.Value;
            if (action.Commands.Count == 0)
            {
                errors.Add(Say("Action \"" + pair.Key + "\" has no command template."));
            }

            if (!string.IsNullOrEmpty(action.Stop))
            {
                if (string.Equals(action.Stop, pair.Key, StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add(Say("Action \"" + pair.Key + "\" cannot stop itself."));
                }
                else if (!profile.Actions.ContainsKey(action.Stop))
                {
                    errors.Add(Say("Action \"" + pair.Key + "\" stops with \"" + action.Stop + "\", which is not an action on this profile."));
                }
            }

            for (var i = 0; i < action.Commands.Count; i++)
            {
                var command = action.Commands[i];
                var label = "Action \"" + pair.Key + "\" command " + (i + 1).ToString(CultureInfo.InvariantCulture);
                if (!profile.IsVisca && command.Method is not ("GET" or "POST"))
                {
                    errors.Add(Say(label + " method must be GET or POST."));
                }

                if (string.IsNullOrWhiteSpace(command.Template))
                {
                    errors.Add(Say(label + " has an empty template."));
                    continue;
                }

                var placeholders = CameraTemplateEngine.ScanPlaceholders(command.Template, out var scanError);
                if (scanError is not null)
                {
                    errors.Add(Say(label + " " + scanError));
                    continue;
                }

                foreach (var placeholder in placeholders)
                {
                    if (profile.IsVisca)
                    {
                        if (!CameraTemplateEngine.ViscaPlaceholders.Contains(placeholder))
                        {
                            errors.Add(Say(label + " uses {" + placeholder
                                + "}, which is not a VISCA byte. VISCA commands accept {address}, {preset}, {panSpeed}, {tiltSpeed}, {zoomSpeed}, {zoomTele}, and {zoomWide}."));
                        }
                    }
                    else if (!CameraTemplateEngine.HttpPlaceholders.Contains(placeholder))
                    {
                        errors.Add(Say(label + " uses unknown placeholder {" + placeholder
                            + "}. Allowed placeholders are {ip}, {port}, {host}, {preset}, {panSpeed}, {tiltSpeed}, {zoomSpeed}, {user}, {password}, {panPosition}, {tiltPosition}, and {address}."));
                    }
                }

                if (profile.IsVisca && scanError is null && placeholders.All(CameraTemplateEngine.ViscaPlaceholders.Contains))
                {
                    var byteError = CameraTemplateEngine.CheckViscaBytes(command.Template, profile);
                    if (byteError is not null)
                    {
                        errors.Add(Say(label + " " + byteError));
                    }
                }
            }
        }

        return errors;
    }

    private static void CheckViscaRange(
        List<string> errors,
        Func<string, string> say,
        string label,
        int min,
        int max,
        int allowedMin,
        int allowedMax,
        string hex)
    {
        if (min < allowedMin || max > allowedMax || min > max)
        {
            errors.Add(say("VISCA " + label + " must be from " + allowedMin.ToString(CultureInfo.InvariantCulture)
                + " to " + allowedMax.ToString(CultureInfo.InvariantCulture) + " (" + hex
                + "). This profile declares " + min.ToString(CultureInfo.InvariantCulture)
                + "-" + max.ToString(CultureInfo.InvariantCulture) + "."));
        }
    }

    private static void CheckHttpRange(List<string> errors, Func<string, string> say, string label, int min, int max)
    {
        if (min < 0 || max < 0)
        {
            errors.Add(say(label + " minimum cannot be negative."));
        }
        else if (min > max)
        {
            errors.Add(say(label + " minimum cannot be greater than the maximum."));
        }
    }

    private static bool IsActionKey(string key)
    {
        if (key.Length is < 1 or > 40)
        {
            return false;
        }

        foreach (var ch in key)
        {
            var ok = ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9');
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsForbiddenNameChar(char ch) =>
        char.IsControl(ch) || ch is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|';
}
