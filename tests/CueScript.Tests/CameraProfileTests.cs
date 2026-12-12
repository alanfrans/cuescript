using System.Text.Json;
using System.Text.Json.Serialization;
using CueScript;

namespace CueScript.Tests;

public class CameraProfileTests
{
    [Fact]
    public void Built_in_profiles_parse_and_keep_the_legacy_names()
    {
        var catalog = CameraProfileCatalog.BuiltIn;
        Assert.Equal(4, catalog.Profiles.Count);
        Assert.All(catalog.Profiles, profile => Assert.True(profile.BuiltIn));

        var fomaku = catalog.Find("Fomako");
        Assert.NotNull(fomaku);
        Assert.Equal(CameraType.Fomaku, fomaku.Name);
        Assert.Equal("http", fomaku.Protocol);
        Assert.Equal("none", fomaku.Auth);

        var ptz = catalog.Find("ptzoptics");
        Assert.NotNull(ptz);
        Assert.Equal(CameraType.PTZOptics, ptz.Name);
        Assert.Equal("digest", ptz.Auth);

        var udp = catalog.Find(CameraType.ViscaOverIp);
        Assert.NotNull(udp);
        Assert.Equal("visca", udp.Protocol);
        Assert.Equal("udp-sony", udp.Transport);
        Assert.Equal(52381, udp.DefaultPort);

        var tcp = catalog.Find(CameraType.ViscaTcp);
        Assert.NotNull(tcp);
        Assert.Equal("tcp-raw", tcp.Transport);
        Assert.Equal(5678, tcp.DefaultPort);
        Assert.Contains("1259", tcp.Notes, StringComparison.Ordinal);

        var json = fomaku.ToJson();
        Assert.Contains("\"protocol\": \"http\"", json, StringComparison.Ordinal);
        Assert.Contains("preset_call", json, StringComparison.Ordinal);
        Assert.Contains("{preset}", json, StringComparison.Ordinal);
        Assert.Contains("{panSpeed}", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Fomako_alias_loads_as_Fomaku_and_matches_the_preset_url()
    {
        var config = AppConfig.LoadFromJson("""
            { "cameras": [ { "name": "Wide", "type": "Fomako", "ip": "192.168.1.100" } ] }
            """);
        Assert.Equal(CameraType.Fomaku, config.Cameras[0].Type);
        var step = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = "Wide",
            CameraAction = CameraAction.PresetCall,
            Preset = 0
        };
        var url = CameraProtocol.BuildRequests(step, config.Cameras)[0].Url;
        Assert.Equal(CameraProtocol.FomakuUrl("192.168.1.100", "preset_call", 0), url);

        var ptz = AppConfig.LoadFromJson("""
            { "cameras": [ { "name": "Main", "type": "ptzoptics", "ip": "192.168.1.101" } ] }
            """);
        Assert.Equal(CameraType.PTZOptics, ptz.Cameras[0].Type);
    }

    [Fact]
    public void Validator_reports_name_length_port_protocol_and_auth()
    {
        var profile = new CameraProfile
        {
            Name = new string('A', 41),
            Protocol = "smtp",
            DefaultPort = 0,
            Auth = "basic"
        };
        var errors = CameraProfileValidator.Validate(profile);
        var text = string.Join("\n", errors);
        Assert.Contains("must be 1-40 characters", text, StringComparison.Ordinal);
        Assert.Contains("Default port must be from 1 to 65535.", text, StringComparison.Ordinal);
        Assert.Contains("Protocol must be \"http\" or \"visca\".", text, StringComparison.Ordinal);
        Assert.Contains("Auth must be \"none\" or \"digest\".", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Validator_reports_visca_speed_ranges_and_placeholder_misuse()
    {
        var profile = new CameraProfile
        {
            Name = "Bad VISCA",
            Protocol = "visca",
            Transport = "udp-sony",
            DefaultPort = 52381,
            Auth = "digest",
            CameraAddress = 9,
            Ranges = new CameraRanges
            {
                PresetMin = 0,
                PresetMax = 254,
                PanSpeedMin = 0,
                PanSpeedMax = 100,
                TiltSpeedMin = 1,
                TiltSpeedMax = 20,
                ZoomSpeedMin = 0,
                ZoomSpeedMax = 7
            },
            Actions = new Dictionary<string, CameraActionDefinition>(StringComparer.OrdinalIgnoreCase)
            {
                ["panLeft"] = new()
                {
                    Commands = [new CameraCommandTemplate { Template = "{ip} {panSpeed}" }]
                }
            }
        };

        var text = string.Join("\n", CameraProfileValidator.Validate(profile));
        Assert.Contains("VISCA pan speed must be from 1 to 24 (0x01-0x18). This profile declares 0-100.", text, StringComparison.Ordinal);
        Assert.Contains("uses {ip}, which is not a VISCA byte.", text, StringComparison.Ordinal);
        Assert.Contains("Digest auth is only for HTTP profiles.", text, StringComparison.Ordinal);
        Assert.Contains("VISCA camera address must be from 1 to 7.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Validator_reports_an_unclosed_placeholder_and_a_bad_stop()
    {
        var profile = new CameraProfile
        {
            Name = "Half",
            Protocol = "http",
            DefaultPort = 80,
            Auth = "none",
            Actions = new Dictionary<string, CameraActionDefinition>(StringComparer.OrdinalIgnoreCase)
            {
                ["presetRecall"] = new()
                {
                    Commands = [new CameraCommandTemplate { Method = "POST", Template = "http://{host/preset" }],
                    Stop = "missing"
                }
            }
        };

        var text = string.Join("\n", CameraProfileValidator.Validate(profile));
        Assert.Contains("has an unclosed '{'.", text, StringComparison.Ordinal);
        Assert.Contains("stops with \"missing\", which is not an action on this profile.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_rejects_invalid_json_with_a_clear_message()
    {
        var error = Assert.Throws<CameraProfileException>(() => CameraProfile.Parse("{"));
        Assert.Contains("Camera profile JSON is not valid:", error.Message, StringComparison.Ordinal);
    }
}

public class CameraGoldenTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    [Fact]
    public void Built_in_profiles_match_the_golden_fixture_byte_for_byte()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "camera-golden.jsonl");
        var lines = File.ReadAllLines(path);
        Assert.True(lines.Count(line => !string.IsNullOrWhiteSpace(line)) > 100, "Golden fixture is missing.");
        for (var i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }

            GoldenLine golden;
            try
            {
                golden = JsonSerializer.Deserialize<GoldenLine>(lines[i], JsonOptions)
                    ?? throw new InvalidOperationException("empty line");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Golden fixture line " + (i + 1) + " did not parse: " + ex.Message, ex);
            }

            try
            {
                Check(golden);
            }
            catch (Exception ex) when (ex is not InvalidOperationException || !ex.Message.StartsWith("Golden fixture line ", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Golden fixture line " + (i + 1) + " (" + golden.Kind + " " + golden.Type + " " + golden.Step.Action + "): " + ex.Message, ex);
            }
        }
    }

    private static void Check(GoldenLine golden)
    {
        var step = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = golden.Step.Camera,
            CameraNames = golden.Step.Cameras,
            CameraAction = Enum.Parse<CameraAction>(golden.Step.Action),
            Direction = Enum.Parse<PanTiltDirection>(golden.Step.Direction),
            Preset = golden.Step.Preset,
            PanSpeed = golden.Step.PanSpeed,
            TiltSpeed = golden.Step.TiltSpeed,
            ZoomSpeed = golden.Step.ZoomSpeed,
            Seconds = golden.Step.Seconds,
            PanPositionHex = golden.Step.PanPos,
            TiltPositionHex = golden.Step.TiltPos
        };
        var cameras = CamerasFor(golden);
        if (golden.Kind == "request")
        {
            CheckRequest(golden, step, cameras);
            return;
        }

        if (golden.Kind == "script")
        {
            CheckScript(golden, step, cameras);
            return;
        }

        throw new InvalidOperationException("Unknown golden kind " + golden.Kind);
    }

    private static void CheckRequest(GoldenLine golden, ActionStep step, List<CameraDevice> cameras)
    {
        try
        {
            var requests = CameraProtocol.BuildRequests(step, cameras);
            if (golden.Result?.Error is not null)
            {
                throw new InvalidOperationException("Expected error \"" + golden.Result.Error + "\" but built " + requests.Count + " requests.");
            }

            var expected = golden.Result?.Requests ?? throw new InvalidOperationException("Golden request has no result.");
            Assert.Equal(expected.Count, requests.Count);
            for (var i = 0; i < expected.Count; i++)
            {
                Assert.Equal(expected[i].M, requests[i].Method);
                Assert.Equal(expected[i].U, requests[i].Url);
                Assert.Equal(expected[i].Digest, requests[i].UseDigest);
                Assert.Equal(expected[i].User, requests[i].User);
                Assert.Equal(expected[i].Password, requests[i].Password);
                Assert.Equal(expected[i].Wait, requests[i].WaitAfterSeconds);
                Assert.Equal(expected[i].Camera, requests[i].CameraName);
            }
        }
        catch (Exception ex) when (golden.Result?.Error is not null && ex is not Xunit.Sdk.XunitException)
        {
            Assert.Equal(golden.Result.Error, ex.Message);
        }
    }

    private static void CheckScript(GoldenLine golden, ActionStep step, List<CameraDevice> cameras)
    {
        var format = string.Equals(golden.Format, "PowerShell", StringComparison.OrdinalIgnoreCase)
            ? ScriptFormat.PowerShell
            : ScriptFormat.Batch;
        try
        {
            var text = ScriptExporter.Build(new[] { step }, cameras, mixer: null, format, golden.Login);
            var expected = golden.Text ?? string.Empty;
            if (expected.StartsWith("ERROR:", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Expected " + expected + " but the script was built.");
            }

            Assert.Equal(expected.Replace("\r\n", "\n", StringComparison.Ordinal), text.Replace("\r\n", "\n", StringComparison.Ordinal));
        }
        catch (Exception ex) when (golden.Text is not null && golden.Text.StartsWith("ERROR:", StringComparison.Ordinal) && ex is not Xunit.Sdk.XunitException)
        {
            Assert.Equal(golden.Text, "ERROR: " + ex.Message);
        }
    }

    private static List<CameraDevice> CamerasFor(GoldenLine golden)
    {
        var type = CameraType.Canonical(golden.Type);
        var port = golden.Port is >= 1 and <= 65535 ? golden.Port : CameraDevice.DefaultHttpPort;
        var ptz = string.Equals(type, CameraType.PTZOptics, StringComparison.Ordinal);
        return
        [
            new CameraDevice
            {
                Name = "Cam",
                Type = type,
                Ip = "192.168.1.100",
                Port = port,
                User = ptz ? "camuser" : "should-not-appear",
                Password = ptz ? "p@ss word" : "nope"
            },
            new CameraDevice
            {
                Name = "Other",
                Type = CameraType.PTZOptics,
                Ip = "192.168.1.101",
                Port = CameraDevice.DefaultHttpPort,
                User = "other",
                Password = "x"
            }
        ];
    }

    private sealed class GoldenLine
    {
        public string Kind { get; set; } = string.Empty;

        public string Type { get; set; } = string.Empty;

        public int Port { get; set; }

        public string? Format { get; set; }

        public bool Login { get; set; }

        public GoldenStep Step { get; set; } = new();

        public GoldenResult? Result { get; set; }

        public string? Text { get; set; }
    }

    private sealed class GoldenStep
    {
        public string? Camera { get; set; }

        public List<string>? Cameras { get; set; }

        public string Action { get; set; } = string.Empty;

        public string Direction { get; set; } = "Left";

        public int Preset { get; set; }

        public int PanSpeed { get; set; }

        public int TiltSpeed { get; set; }

        public int ZoomSpeed { get; set; }

        public double Seconds { get; set; }

        public string? PanPos { get; set; }

        public string? TiltPos { get; set; }
    }

    private sealed class GoldenResult
    {
        public string? Error { get; set; }

        public List<GoldenRequest>? Requests { get; set; }
    }

    private sealed class GoldenRequest
    {
        [JsonPropertyName("m")]
        public string M { get; set; } = string.Empty;

        [JsonPropertyName("u")]
        public string U { get; set; } = string.Empty;

        public bool Digest { get; set; }

        public string? User { get; set; }

        public string? Password { get; set; }

        public double Wait { get; set; }

        public string Camera { get; set; } = string.Empty;
    }
}
