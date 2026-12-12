using System.Text.Json;

namespace CueScript;

/// <summary>
/// Built-in profiles are JSON documents parsed by <see cref="CameraProfile.Parse"/>.
/// The helpers below only author that JSON. Command building goes through the template engine.
/// </summary>
public static class BuiltInCameraProfiles
{
    public static IReadOnlyList<CameraProfile> Load()
    {
        return
        [
            RoundTrip(Fomaku()),
            RoundTrip(PtzOptics()),
            RoundTrip(ViscaOverIp()),
            RoundTrip(ViscaTcp())
        ];
    }

    public static string FomakuTemplate(string command, string? valuePlaceholder)
    {
        var value = valuePlaceholder is null ? string.Empty : ",%22byValue%22:" + valuePlaceholder;
        return "http://{host}/ajaxcom?szCmd=%7B%22SysCtrl%22:%7B%22PtzCtrl%22:%7B%22nChanel%22:0,%22szPtzCmd%22:%22"
            + command + "%22" + value + "%7D%7D%7D";
    }

    private static CameraProfile RoundTrip(CameraProfile profile)
    {
        var json = JsonSerializer.Serialize(profile, CameraProfile.JsonOptions);
        var parsed = CameraProfile.Parse(json);
        parsed.BuiltIn = true;
        return parsed;
    }

    private static CameraProfile Fomaku()
    {
        var profile = HttpProfile(
            CameraType.Fomaku,
            80,
            "none",
            new CameraRanges
            {
                PresetMin = 0,
                PresetMax = 254,
                PanSpeedMin = 0,
                PanSpeedMax = 100,
                TiltSpeedMin = 0,
                TiltSpeedMax = 100,
                ZoomSpeedMin = 0,
                ZoomSpeedMax = 254
            },
            "Fomaku ajaxcom. Preset recall matches the camera's preset request. Pan, zoom, home, and stop follow the same ajaxcom API and are untested on this Fomaku.");
        Add(profile, "presetRecall", Post(FomakuTemplate("preset_call", "{preset}")));
        Add(profile, "presetSet", Post(FomakuTemplate("preset_set", "{preset}")));
        foreach (var (key, start, stop) in FomakuDirections())
        {
            Add(profile, key, Post(FomakuTemplate(start, "{panSpeed}")), key + "Stop");
            Add(profile, key + "Stop", Post(FomakuTemplate(stop, null)));
        }

        Add(profile, "zoomIn", Post(FomakuTemplate("zoomadd_start", "{zoomSpeed}")), "zoomInStop");
        Add(profile, "zoomOut", Post(FomakuTemplate("zoomdec_start", "{zoomSpeed}")), "zoomOutStop");
        Add(profile, "zoomInStop", Post(FomakuTemplate("zoomadd_stop", "0")));
        Add(profile, "zoomOutStop", Post(FomakuTemplate("zoomdec_stop", "0")));
        Add(profile, "home", Post(FomakuTemplate("go_home", null)));
        Add(profile, "stop", new CameraActionDefinition
        {
            Commands =
            [
                Post(FomakuTemplate("left_stop", null)),
                Post(FomakuTemplate("right_stop", null)),
                Post(FomakuTemplate("up_stop", null)),
                Post(FomakuTemplate("down_stop", null)),
                Post(FomakuTemplate("zoomadd_stop", "0")),
                Post(FomakuTemplate("zoomdec_stop", "0"))
            ]
        });
        return profile;
    }

    private static CameraProfile PtzOptics()
    {
        var profile = HttpProfile(
            CameraType.PTZOptics,
            80,
            "digest",
            new CameraRanges
            {
                PresetMin = 0,
                PresetMax = 254,
                PanSpeedMin = 1,
                PanSpeedMax = 24,
                TiltSpeedMin = 1,
                TiltSpeedMax = 20,
                ZoomSpeedMin = 0,
                ZoomSpeedMax = 7
            },
            "PTZOptics HTTP-CGI. The camera's own user and password are sent as digest auth. No factory login is stored in this profile.");
        Add(profile, "presetRecall", Get(Ptz("ptzcmd&poscall&{preset}")));
        Add(profile, "presetSet", Get(Ptz("ptzcmd&posset&{preset}")));
        foreach (var (key, command) in PtzDirections())
        {
            Add(profile, key, Get(Ptz("ptzcmd&" + command + "&{panSpeed}&{tiltSpeed}")), "panStop");
        }

        Add(profile, "panStop", Get(Ptz("ptzcmd&ptzstop")));
        Add(profile, "zoomIn", Get(Ptz("ptzcmd&zoomin&{zoomSpeed}")), "zoomStop");
        Add(profile, "zoomOut", Get(Ptz("ptzcmd&zoomout&{zoomSpeed}")), "zoomStop");
        Add(profile, "zoomStop", Get(Ptz("ptzcmd&zoomstop")));
        Add(profile, "absolute", Get(Ptz("ptzcmd&abs&{panSpeed}&{tiltSpeed}&{panPosition}&{tiltPosition}")));
        Add(profile, "home", Get(Ptz("ptzcmd&home")));
        Add(profile, "stop", new CameraActionDefinition
        {
            Commands =
            [
                Get(Ptz("ptzcmd&ptzstop")),
                Get(Ptz("ptzcmd&zoomstop"))
            ]
        });
        return profile;
    }

    private static CameraProfile ViscaOverIp()
    {
        var profile = ViscaProfile(
            CameraType.ViscaOverIp,
            "udp-sony",
            52381,
            "Sony VISCA over IP on UDP port 52381. Each command is prefixed with an 8-byte header: payload type 01 00, payload length, and a sequence number.");
        AddViscaActions(profile);
        return profile;
    }

    private static CameraProfile ViscaTcp()
    {
        var profile = ViscaProfile(
            CameraType.ViscaTcp,
            "tcp-raw",
            5678,
            "Raw VISCA over TCP, with no Sony header. PTZOptics cameras often listen on port 5678. Some Avonic cameras use port 1259.");
        AddViscaActions(profile);
        return profile;
    }

    private static void AddViscaActions(CameraProfile profile)
    {
        Add(profile, "presetRecall", Visca("{address} 01 04 3F 02 {preset} FF"));
        Add(profile, "presetSet", Visca("{address} 01 04 3F 01 {preset} FF"));
        foreach (var (key, bytes) in ViscaDirections())
        {
            Add(profile, key, Visca("{address} 01 06 01 {panSpeed} {tiltSpeed} " + bytes + " FF"), "panStop");
        }

        Add(profile, "panStop", Visca("{address} 01 06 01 {panSpeed} {tiltSpeed} 03 03 FF"));
        Add(profile, "zoomIn", Visca("{address} 01 04 07 {zoomTele} FF"), "zoomStop");
        Add(profile, "zoomOut", Visca("{address} 01 04 07 {zoomWide} FF"), "zoomStop");
        Add(profile, "zoomStop", Visca("{address} 01 04 07 00 FF"));
        Add(profile, "home", Visca("{address} 01 06 04 FF"));
        Add(profile, "stop", new CameraActionDefinition
        {
            Commands =
            [
                Visca("{address} 01 06 01 {panSpeed} {tiltSpeed} 03 03 FF"),
                Visca("{address} 01 04 07 00 FF")
            ]
        });
    }

    private static CameraProfile HttpProfile(string name, int port, string auth, CameraRanges ranges, string notes) => new()
    {
        Name = name,
        Protocol = "http",
        DefaultPort = port,
        Auth = auth,
        Ranges = ranges,
        Notes = notes,
        Actions = new Dictionary<string, CameraActionDefinition>(StringComparer.OrdinalIgnoreCase)
    };

    private static CameraProfile ViscaProfile(string name, string transport, int port, string notes) => new()
    {
        Name = name,
        Protocol = "visca",
        Transport = transport,
        DefaultPort = port,
        Auth = "none",
        CameraAddress = 1,
        Ranges = new CameraRanges
        {
            PresetMin = 0,
            PresetMax = 254,
            PanSpeedMin = 1,
            PanSpeedMax = 24,
            TiltSpeedMin = 1,
            TiltSpeedMax = 20,
            ZoomSpeedMin = 0,
            ZoomSpeedMax = 7
        },
        Notes = notes,
        Actions = new Dictionary<string, CameraActionDefinition>(StringComparer.OrdinalIgnoreCase)
    };

    private static void Add(CameraProfile profile, string key, CameraCommandTemplate command, string? stop = null) =>
        Add(profile, key, new CameraActionDefinition
        {
            Commands = [command],
            Stop = stop
        });

    private static void Add(CameraProfile profile, string key, CameraActionDefinition action) =>
        profile.Actions[key] = action;

    private static CameraCommandTemplate Post(string template) => new() { Method = "POST", Template = template };

    private static CameraCommandTemplate Get(string template) => new() { Method = "GET", Template = template };

    private static CameraCommandTemplate Visca(string template) => new() { Template = template };

    private static string Ptz(string query) => "http://{host}/cgi-bin/ptzctrl.cgi?" + query;

    private static (string Key, string Start, string Stop)[] FomakuDirections() =>
    [
        ("panLeft", "left_start", "left_stop"),
        ("panRight", "right_start", "right_stop"),
        ("panUp", "up_start", "up_stop"),
        ("panDown", "down_start", "down_stop"),
        ("panUpLeft", "leftup_start", "leftup_stop"),
        ("panUpRight", "rightup_start", "rightup_stop"),
        ("panDownLeft", "leftdown_start", "leftdown_stop"),
        ("panDownRight", "rightdown_start", "rightdown_stop")
    ];

    private static (string Key, string Command)[] PtzDirections() =>
    [
        ("panLeft", "left"),
        ("panRight", "right"),
        ("panUp", "up"),
        ("panDown", "down"),
        ("panUpLeft", "leftup"),
        ("panUpRight", "rightup"),
        ("panDownLeft", "leftdown"),
        ("panDownRight", "rightdown")
    ];

    private static (string Key, string Bytes)[] ViscaDirections() =>
    [
        ("panLeft", "01 03"),
        ("panRight", "02 03"),
        ("panUp", "03 01"),
        ("panDown", "03 02"),
        ("panUpLeft", "01 01"),
        ("panUpRight", "02 01"),
        ("panDownLeft", "01 02"),
        ("panDownRight", "02 02")
    ];
}
