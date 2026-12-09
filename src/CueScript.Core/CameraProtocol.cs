using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace CueScript;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CameraAction
{
    PresetCall,
    PresetSet,
    PanTilt,
    ZoomIn,
    ZoomOut,
    Absolute,
    Home,
    Stop
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PanTiltDirection
{
    Left,
    Right,
    Up,
    Down,
    UpLeft,
    UpRight,
    DownLeft,
    DownRight
}

public enum ScriptFormat
{
    Batch,
    PowerShell
}

/// <summary>One HTTP request to a camera, plus an optional wait before the next request.</summary>
public sealed class CameraHttpRequest
{
    public string Method { get; init; } = "GET";

    public string Url { get; init; } = string.Empty;

    public bool UseDigest { get; init; }

    public string? User { get; init; }

    public string? Password { get; init; }

    /// <summary>Seconds to wait after this request (timed pan/zoom, before the stop).</summary>
    public double WaitAfterSeconds { get; init; }

    public string CameraName { get; init; } = string.Empty;
}

/// <summary>
/// Builds Fomaku (ajaxcom) and PTZOptics (HTTP-CGI) requests.
/// Preset recall on the Fomaku matches the sample ajaxcom preset request.
/// Other Fomaku szPtzCmd values come from the same ajaxcom API used by similar
/// cameras (Avonic / CV612 command lists) and are untested on this Fomaku.
/// </summary>
public static class CameraProtocol
{
    public const string FomakuUntestedNote =
        "Untested on this Fomaku. Command name is from the same ajaxcom API used by similar cameras (Avonic / CV612).";

    public static string FomakuPayload(string szPtzCmd, int? byValue)
    {
        var value = byValue is int number
            ? ",\"byValue\":" + number.ToString(CultureInfo.InvariantCulture)
            : string.Empty;
        return "{\"SysCtrl\":{\"PtzCtrl\":{\"nChanel\":0,\"szPtzCmd\":\"" + szPtzCmd + "\"" + value + "}}}";
    }

    public const int PresetMinimum = 0;
    public const int PresetMaximum = 254;
    public const int FomakuSpeedMinimum = 0;
    public const int FomakuPanSpeedMaximum = 100;
    public const int FomakuZoomSpeedMaximum = 254;
    public const int PtzPanSpeedMinimum = 1;
    public const int PtzPanSpeedMaximum = 24;
    public const int PtzTiltSpeedMinimum = 1;
    public const int PtzTiltSpeedMaximum = 20;
    public const int PtzZoomSpeedMinimum = 0;
    public const int PtzZoomSpeedMaximum = 7;

    /// <summary>Port 80 is omitted so existing camera URLs stay <c>http://ip/...</c>.</summary>
    public static string HttpAuthority(string ip, int port)
    {
        var host = ip.Trim();
        if (port is > 0 and <= 65535 && port != CameraDevice.DefaultHttpPort)
        {
            return host + ":" + port.ToString(CultureInfo.InvariantCulture);
        }

        return host;
    }

    public static string FomakuUrl(string ip, string szPtzCmd, int? byValue, int port = CameraDevice.DefaultHttpPort)
    {
        var payload = FomakuPayload(szPtzCmd, byValue);
        return "http://" + HttpAuthority(ip, port) + "/ajaxcom?szCmd=" + EncodePayload(payload);
    }

    public static string PtzUrl(string ip, string query, int port = CameraDevice.DefaultHttpPort) =>
        "http://" + HttpAuthority(ip, port) + "/cgi-bin/ptzctrl.cgi?" + query;

    public static IReadOnlyList<CameraHttpRequest> BuildRequests(ActionStep step, IReadOnlyList<CameraDevice> cameras)
    {
        var requests = new List<CameraHttpRequest>();
        foreach (var camera in ResolveCameras(step, cameras))
        {
            requests.AddRange(BuildForCamera(step, camera));
        }

        return requests;
    }

    public static IReadOnlyList<CameraDevice> ResolveCameras(ActionStep step, IReadOnlyList<CameraDevice> cameras)
    {
        var names = new List<string>();
        if (step.CameraNames is { Count: > 0 })
        {
            names.AddRange(step.CameraNames.Where(name => !string.IsNullOrWhiteSpace(name)));
        }
        else if (!string.IsNullOrWhiteSpace(step.CameraName))
        {
            names.Add(step.CameraName);
        }

        var resolved = new List<CameraDevice>();
        foreach (var name in names)
        {
            var camera = cameras.FirstOrDefault(item =>
                string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (camera is null)
            {
                throw new InvalidOperationException("Camera “" + name + "” is not in Settings.");
            }

            if (string.IsNullOrWhiteSpace(camera.Ip))
            {
                throw new InvalidOperationException("Camera “" + camera.Name + "” has no IP address.");
            }

            resolved.Add(camera);
        }

        if (resolved.Count == 0)
        {
            throw new InvalidOperationException("This camera step has no camera selected.");
        }

        return resolved;
    }

    private static IEnumerable<CameraHttpRequest> BuildForCamera(ActionStep step, CameraDevice camera)
    {
        if (camera.Type == CameraType.Fomaku)
        {
            return BuildFomaku(step, camera);
        }

        return BuildPtzOptics(step, camera);
    }

    private static List<CameraHttpRequest> BuildFomaku(ActionStep step, CameraDevice camera)
    {
        var list = new List<CameraHttpRequest>();
        switch (step.CameraAction)
        {
            case CameraAction.PresetCall:
                list.Add(Fomaku(camera, "preset_call", step.Preset));
                break;
            case CameraAction.PresetSet:
                list.Add(Fomaku(camera, "preset_set", step.Preset));
                break;
            case CameraAction.PanTilt:
                var start = FomakuDirectionStart(step.Direction);
                var stop = FomakuDirectionStop(step.Direction);
                list.Add(Fomaku(camera, start, Clamp(step.PanSpeed, FomakuSpeedMinimum, FomakuPanSpeedMaximum), step.Seconds));
                if (step.Seconds > 0)
                {
                    list.Add(Fomaku(camera, stop, null));
                }

                break;
            case CameraAction.ZoomIn:
                list.Add(Fomaku(camera, "zoomadd_start", Clamp(step.ZoomSpeed, FomakuSpeedMinimum, FomakuZoomSpeedMaximum), step.Seconds));
                if (step.Seconds > 0)
                {
                    list.Add(Fomaku(camera, "zoomadd_stop", 0));
                }

                break;
            case CameraAction.ZoomOut:
                list.Add(Fomaku(camera, "zoomdec_start", Clamp(step.ZoomSpeed, FomakuSpeedMinimum, FomakuZoomSpeedMaximum), step.Seconds));
                if (step.Seconds > 0)
                {
                    list.Add(Fomaku(camera, "zoomdec_stop", 0));
                }

                break;
            case CameraAction.Home:
                list.Add(Fomaku(camera, "go_home", null));
                break;
            case CameraAction.Stop:
                list.Add(Fomaku(camera, "left_stop", null));
                list.Add(Fomaku(camera, "right_stop", null));
                list.Add(Fomaku(camera, "up_stop", null));
                list.Add(Fomaku(camera, "down_stop", null));
                list.Add(Fomaku(camera, "zoomadd_stop", 0));
                list.Add(Fomaku(camera, "zoomdec_stop", 0));
                break;
            case CameraAction.Absolute:
                throw new InvalidOperationException("Absolute position is PTZOptics only.");
        }

        return list;
    }

    private static List<CameraHttpRequest> BuildPtzOptics(ActionStep step, CameraDevice camera)
    {
        var list = new List<CameraHttpRequest>();
        var pan = Clamp(step.PanSpeed, PtzPanSpeedMinimum, PtzPanSpeedMaximum);
        var tilt = Clamp(step.TiltSpeed, PtzTiltSpeedMinimum, PtzTiltSpeedMaximum);
        var zoom = Clamp(step.ZoomSpeed, PtzZoomSpeedMinimum, PtzZoomSpeedMaximum);
        switch (step.CameraAction)
        {
            case CameraAction.PresetCall:
                list.Add(Ptz(camera, "ptzcmd&poscall&" + step.Preset));
                break;
            case CameraAction.PresetSet:
                list.Add(Ptz(camera, "ptzcmd&posset&" + step.Preset));
                break;
            case CameraAction.PanTilt:
                list.Add(Ptz(camera, "ptzcmd&" + PtzDirection(step.Direction) + "&" + pan + "&" + tilt, step.Seconds));
                if (step.Seconds > 0)
                {
                    list.Add(Ptz(camera, "ptzcmd&ptzstop"));
                }

                break;
            case CameraAction.ZoomIn:
                list.Add(Ptz(camera, "ptzcmd&zoomin&" + zoom, step.Seconds));
                if (step.Seconds > 0)
                {
                    list.Add(Ptz(camera, "ptzcmd&zoomstop"));
                }

                break;
            case CameraAction.ZoomOut:
                list.Add(Ptz(camera, "ptzcmd&zoomout&" + zoom, step.Seconds));
                if (step.Seconds > 0)
                {
                    list.Add(Ptz(camera, "ptzcmd&zoomstop"));
                }

                break;
            case CameraAction.Absolute:
                list.Add(Ptz(camera,
                    "ptzcmd&abs&" + pan + "&" + tilt + "&" + NormalizeHex(step.PanPositionHex) + "&" + NormalizeHex(step.TiltPositionHex)));
                break;
            case CameraAction.Home:
                list.Add(Ptz(camera, "ptzcmd&home"));
                break;
            case CameraAction.Stop:
                list.Add(Ptz(camera, "ptzcmd&ptzstop"));
                list.Add(Ptz(camera, "ptzcmd&zoomstop"));
                break;
        }

        return list;
    }

    private static CameraHttpRequest Fomaku(CameraDevice camera, string cmd, int? byValue, double wait = 0) => new()
    {
        Method = "POST",
        Url = FomakuUrl(camera.Ip, cmd, byValue, camera.Port),
        UseDigest = false,
        CameraName = camera.Name,
        WaitAfterSeconds = wait
    };

    private static CameraHttpRequest Ptz(CameraDevice camera, string query, double wait = 0) => new()
    {
        Method = "GET",
        Url = PtzUrl(camera.Ip, query, camera.Port),
        UseDigest = true,
        User = camera.User,
        Password = camera.Password,
        CameraName = camera.Name,
        WaitAfterSeconds = wait
    };

    public static string FomakuDirectionStart(PanTiltDirection direction) => direction switch
    {
        PanTiltDirection.Left => "left_start",
        PanTiltDirection.Right => "right_start",
        PanTiltDirection.Up => "up_start",
        PanTiltDirection.Down => "down_start",
        PanTiltDirection.UpLeft => "leftup_start",
        PanTiltDirection.UpRight => "rightup_start",
        PanTiltDirection.DownLeft => "leftdown_start",
        PanTiltDirection.DownRight => "rightdown_start",
        _ => "left_start"
    };

    public static string FomakuDirectionStop(PanTiltDirection direction) =>
        FomakuDirectionStart(direction).Replace("_start", "_stop", StringComparison.Ordinal);

    public static string PtzDirection(PanTiltDirection direction) => direction switch
    {
        PanTiltDirection.Left => "left",
        PanTiltDirection.Right => "right",
        PanTiltDirection.Up => "up",
        PanTiltDirection.Down => "down",
        PanTiltDirection.UpLeft => "leftup",
        PanTiltDirection.UpRight => "rightup",
        PanTiltDirection.DownLeft => "leftdown",
        PanTiltDirection.DownRight => "rightdown",
        _ => "left"
    };

    public static string NormalizeHex(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        if (text.Length == 0)
        {
            return "0000";
        }

        if (!text.All(Uri.IsHexDigit))
        {
            throw new InvalidOperationException("Absolute position must be 4 hex digits, for example 0000.");
        }

        return text.PadLeft(4, '0').ToUpperInvariant();
    }

    public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max);

    /// <summary>
    /// Percent-encodes the Fomaku JSON the way the sample preset requests do:
    /// braces, quotes, spaces and a few symbols become %XX, while ':' and ',' stay as they are.
    /// </summary>
    public static string EncodePayload(string payload)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var ch in payload)
        {
            if (ch is '{' or '}' or '"' or ' ' or '#' or '%' or '&' or '+' or '?' or '=')
            {
                sb.Append('%').Append(((int)ch).ToString("X2", CultureInfo.InvariantCulture));
            }
            else
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    /// <summary>In a .bat file every % must be doubled.</summary>
    public static string EscapeForBatch(string text) => text.Replace("%", "%%", StringComparison.Ordinal);

    public static string Describe(ActionStep step)
    {
        var cameras = step.CameraNames is { Count: > 0 }
            ? string.Join(", ", step.CameraNames)
            : step.CameraName ?? "camera";
        var action = step.CameraAction switch
        {
            CameraAction.PresetCall => "go to preset " + step.Preset,
            CameraAction.PresetSet => "save preset " + step.Preset,
            CameraAction.PanTilt => "pan/tilt " + DirectionLabel(step.Direction) + " for " + FormatSeconds(step.Seconds) + "s",
            CameraAction.ZoomIn => "zoom in for " + FormatSeconds(step.Seconds) + "s",
            CameraAction.ZoomOut => "zoom out for " + FormatSeconds(step.Seconds) + "s",
            CameraAction.Absolute => "absolute " + NormalizeHexSafe(step.PanPositionHex) + "/" + NormalizeHexSafe(step.TiltPositionHex),
            CameraAction.Home => "home",
            CameraAction.Stop => "stop",
            _ => step.CameraAction.ToString()
        };
        return "Camera " + cameras + ": " + action;
    }

    public static string DirectionLabel(PanTiltDirection direction) => direction switch
    {
        PanTiltDirection.Left => "left",
        PanTiltDirection.Right => "right",
        PanTiltDirection.Up => "up",
        PanTiltDirection.Down => "down",
        PanTiltDirection.UpLeft => "up-left",
        PanTiltDirection.UpRight => "up-right",
        PanTiltDirection.DownLeft => "down-left",
        PanTiltDirection.DownRight => "down-right",
        _ => direction.ToString()
    };

    private static string NormalizeHexSafe(string? value)
    {
        try
        {
            return NormalizeHex(value);
        }
        catch
        {
            return value ?? "";
        }
    }

    private static string FormatSeconds(double seconds)
    {
        if (Math.Abs(seconds - Math.Round(seconds)) < 0.0005)
        {
            return ((int)Math.Round(seconds)).ToString(CultureInfo.InvariantCulture);
        }

        return seconds.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
