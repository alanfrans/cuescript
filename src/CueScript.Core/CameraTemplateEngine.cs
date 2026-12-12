using System.Globalization;
using System.Text;

namespace CueScript;

/// <summary>Fills profile templates from a camera step. HTTP stays a URL. VISCA becomes payload bytes.</summary>
public static class CameraTemplateEngine
{
    public static readonly HashSet<string> HttpPlaceholders = new(StringComparer.Ordinal)
    {
        "ip", "port", "host", "preset", "panSpeed", "tiltSpeed", "zoomSpeed",
        "user", "password", "panPosition", "tiltPosition", "address"
    };

    public static readonly HashSet<string> ViscaPlaceholders = new(StringComparer.Ordinal)
    {
        "address", "preset", "panSpeed", "tiltSpeed", "zoomSpeed", "zoomTele", "zoomWide"
    };

    public static string ActionKey(ActionStep step) => step.CameraAction switch
    {
        CameraAction.PresetCall => "presetRecall",
        CameraAction.PresetSet => "presetSet",
        CameraAction.PanTilt => "pan" + DirectionKey(step.Direction),
        CameraAction.ZoomIn => "zoomIn",
        CameraAction.ZoomOut => "zoomOut",
        CameraAction.Absolute => "absolute",
        CameraAction.Home => "home",
        CameraAction.Stop => "stop",
        _ => step.CameraAction.ToString()
    };

    public static string DirectionKey(PanTiltDirection direction) => direction switch
    {
        PanTiltDirection.Left => "Left",
        PanTiltDirection.Right => "Right",
        PanTiltDirection.Up => "Up",
        PanTiltDirection.Down => "Down",
        PanTiltDirection.UpLeft => "UpLeft",
        PanTiltDirection.UpRight => "UpRight",
        PanTiltDirection.DownLeft => "DownLeft",
        PanTiltDirection.DownRight => "DownRight",
        _ => "Left"
    };

    public static List<CameraHttpRequest> Build(ActionStep step, CameraDevice camera, CameraProfile profile) =>
        BuildNamed(ActionKey(step), step, camera, profile);

    /// <summary>Builds one profile action by its key. A duration still appends that action's stop command.</summary>
    public static List<CameraHttpRequest> BuildNamed(string key, ActionStep step, CameraDevice camera, CameraProfile profile)
    {
        if (!profile.TryGetAction(key, out var action))
        {
            if (string.Equals(key, "absolute", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Absolute position is PTZOptics only.");
            }

            throw new InvalidOperationException("Camera profile \"" + profile.Name + "\" has no action \"" + key + "\".");
        }

        var list = new List<CameraHttpRequest>();
        var sequence = 1u;
        Append(list, action, step, camera, profile, applyWait: true, ref sequence);
        if (step.Seconds > 0 && !string.IsNullOrEmpty(action.Stop))
        {
            if (!profile.TryGetAction(action.Stop, out var stop))
            {
                throw new InvalidOperationException("Camera profile \"" + profile.Name + "\" action \"" + key
                    + "\" stops with \"" + action.Stop + "\", which is not defined.");
            }

            Append(list, stop, step, camera, profile, applyWait: false, ref sequence);
        }

        return list;
    }

    public static List<string> ScanPlaceholders(string template, out string? error)
    {
        var names = new List<string>();
        for (var i = 0; i < template.Length; i++)
        {
            if (template[i] != '{')
            {
                continue;
            }

            var end = template.IndexOf('}', i + 1);
            if (end < 0)
            {
                error = "has an unclosed '{'.";
                return names;
            }

            var name = template.Substring(i + 1, end - i - 1);
            if (name.Length == 0 || name.Any(ch => !char.IsAsciiLetterOrDigit(ch)))
            {
                error = "has placeholder {" + name + "}. Placeholders are names such as {preset} or {panSpeed}.";
                return names;
            }

            names.Add(name);
            i = end;
        }

        error = null;
        return names;
    }

    public static string? CheckViscaBytes(string template, CameraProfile profile)
    {
        try
        {
            var expanded = Expand(template, SampleViscaValues(profile), profile.IsVisca);
            ParseViscaPayload(expanded);
            return null;
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }
    }

    public static byte[] ParseViscaPayload(string expanded)
    {
        var tokens = expanded.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            throw new InvalidOperationException("is not a list of VISCA bytes. The template expanded to nothing.");
        }

        var bytes = new byte[tokens.Length];
        for (var i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Length != 2 || !byte.TryParse(tokens[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
            {
                throw new InvalidOperationException("is not a list of VISCA bytes. \"" + tokens[i] + "\" must be two hex digits.");
            }
        }

        return bytes;
    }

    private static void Append(
        List<CameraHttpRequest> list,
        CameraActionDefinition action,
        ActionStep step,
        CameraDevice camera,
        CameraProfile profile,
        bool applyWait,
        ref uint sequence)
    {
        var port = camera.Port is >= 1 and <= 65535 ? camera.Port : profile.DefaultPort;
        var values = Values(step, camera, profile, port);
        for (var i = 0; i < action.Commands.Count; i++)
        {
            var command = action.Commands[i];
            var isLast = i == action.Commands.Count - 1;
            var expanded = Expand(command.Template, values, profile.IsVisca);
            if (profile.IsVisca)
            {
                var payload = ParseViscaPayload(expanded);
                var onWire = ViscaFraming.OnWire(profile.Transport, payload, sequence);
                if (string.Equals(profile.Transport, "udp-sony", StringComparison.Ordinal))
                {
                    sequence++;
                }

                list.Add(new CameraHttpRequest
                {
                    IsVisca = true,
                    Transport = profile.Transport,
                    Bytes = onWire,
                    Ip = camera.Ip.Trim(),
                    Port = port,
                    CameraName = camera.Name,
                    WaitAfterSeconds = applyWait && isLast ? step.Seconds : 0
                });
            }
            else
            {
                list.Add(new CameraHttpRequest
                {
                    Method = command.Method,
                    Url = expanded,
                    UseDigest = profile.UseDigest,
                    User = profile.UseDigest ? camera.User : null,
                    Password = profile.UseDigest ? camera.Password : null,
                    CameraName = camera.Name,
                    WaitAfterSeconds = applyWait && isLast ? step.Seconds : 0
                });
            }
        }
    }

    private static Dictionary<string, string> Values(ActionStep step, CameraDevice camera, CameraProfile profile, int port)
    {
        var pan = CameraProtocol.Clamp(step.PanSpeed, profile.Ranges.PanSpeedMin, profile.Ranges.PanSpeedMax);
        var tilt = CameraProtocol.Clamp(step.TiltSpeed, profile.Ranges.TiltSpeedMin, profile.Ranges.TiltSpeedMax);
        var zoom = CameraProtocol.Clamp(step.ZoomSpeed, profile.Ranges.ZoomSpeedMin, profile.Ranges.ZoomSpeedMax);
        var address = ResolveAddress(camera, profile);
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ip"] = camera.Ip.Trim(),
            ["port"] = port.ToString(CultureInfo.InvariantCulture),
            ["host"] = CameraProtocol.HttpAuthority(camera.Ip, port),
            ["preset"] = FormatPreset(step.Preset, profile),
            ["panSpeed"] = FormatNumber(pan, profile),
            ["tiltSpeed"] = FormatNumber(tilt, profile),
            ["zoomSpeed"] = FormatNumber(zoom, profile),
            ["zoomTele"] = FormatZoomNibble(0x20, zoom),
            ["zoomWide"] = FormatZoomNibble(0x30, zoom),
            ["user"] = camera.User ?? string.Empty,
            ["password"] = camera.Password ?? string.Empty,
            ["address"] = profile.IsVisca
                ? (0x80 | address).ToString("X2", CultureInfo.InvariantCulture)
                : address.ToString(CultureInfo.InvariantCulture),
            ["panPosition"] = string.Empty,
            ["tiltPosition"] = string.Empty
        };

        var needsPosition = profile.Actions.Values.Any(action => action.Commands.Any(command =>
            command.Template.Contains("{panPosition}", StringComparison.Ordinal)
            || command.Template.Contains("{tiltPosition}", StringComparison.Ordinal)));
        if (needsPosition && step.CameraAction == CameraAction.Absolute)
        {
            values["panPosition"] = CameraProtocol.NormalizeHex(step.PanPositionHex);
            values["tiltPosition"] = CameraProtocol.NormalizeHex(step.TiltPositionHex);
        }

        return values;
    }

    private static int ResolveAddress(CameraDevice camera, CameraProfile profile)
    {
        var address = camera.Address ?? profile.CameraAddress;
        if (address == 0)
        {
            address = profile.CameraAddress == 0 ? 1 : profile.CameraAddress;
        }

        if (profile.IsVisca && address is < 1 or > 7)
        {
            throw new InvalidOperationException("VISCA camera address must be from 1 to 7.");
        }

        return address;
    }

    private static string FormatPreset(int preset, CameraProfile profile)
    {
        if (!profile.IsVisca)
        {
            return preset.ToString(CultureInfo.InvariantCulture);
        }

        if (preset is < 0 or > 255)
        {
            throw new InvalidOperationException("VISCA preset must be from 0 to 255.");
        }

        return preset.ToString("X2", CultureInfo.InvariantCulture);
    }

    private static string FormatNumber(int value, CameraProfile profile) =>
        profile.IsVisca
            ? value.ToString("X2", CultureInfo.InvariantCulture)
            : value.ToString(CultureInfo.InvariantCulture);

    private static string FormatZoomNibble(int high, int speed) =>
        (high | (speed & 0x0F)).ToString("X2", CultureInfo.InvariantCulture);

    private static Dictionary<string, string> SampleViscaValues(CameraProfile profile)
    {
        var zoom = Math.Clamp(profile.Ranges.ZoomSpeedMax, 0, 15);
        var address = profile.CameraAddress is >= 1 and <= 7 ? profile.CameraAddress : 1;
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["address"] = (0x80 | address).ToString("X2", CultureInfo.InvariantCulture),
            ["preset"] = Math.Clamp(profile.Ranges.PresetMax, 0, 255).ToString("X2", CultureInfo.InvariantCulture),
            ["panSpeed"] = Math.Clamp(profile.Ranges.PanSpeedMax, 0, 255).ToString("X2", CultureInfo.InvariantCulture),
            ["tiltSpeed"] = Math.Clamp(profile.Ranges.TiltSpeedMax, 0, 255).ToString("X2", CultureInfo.InvariantCulture),
            ["zoomSpeed"] = zoom.ToString("X2", CultureInfo.InvariantCulture),
            ["zoomTele"] = FormatZoomNibble(0x20, zoom),
            ["zoomWide"] = FormatZoomNibble(0x30, zoom)
        };
    }

    private static string Expand(string template, IReadOnlyDictionary<string, string> values, bool visca)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < template.Length; i++)
        {
            if (template[i] != '{')
            {
                sb.Append(template[i]);
                continue;
            }

            var end = template.IndexOf('}', i + 1);
            if (end < 0)
            {
                throw new InvalidOperationException("Command template has an unclosed '{'.");
            }

            var name = template.Substring(i + 1, end - i - 1);
            if (!values.TryGetValue(name, out var value))
            {
                throw new InvalidOperationException("Unknown placeholder {" + name + "}.");
            }

            if (name is "panPosition" or "tiltPosition" && value.Length == 0 && !visca)
            {
                value = CameraProtocol.NormalizeHex(null);
            }

            sb.Append(value);
            i = end;
        }

        return sb.ToString();
    }
}
