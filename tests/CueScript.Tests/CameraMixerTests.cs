using CueScript;

namespace CueScript.Tests;

public class CameraMixerTests
{
    private static List<CameraDevice> Cameras() =>
    [
        new CameraDevice { Name = "Front", Type = CameraType.Fomaku, Ip = "192.168.1.100" },
        new CameraDevice { Name = "Main", Type = CameraType.PTZOptics, Ip = "192.168.1.101" },
        new CameraDevice { Name = "Side", Type = CameraType.PTZOptics, Ip = "192.168.1.102" }
    ];

    [Fact]
    public void Fomaku_preset_url_matches_the_front_camera_batch_file()
    {
        var url = CameraProtocol.FomakuUrl("192.168.1.100", "preset_call", 0);
        Assert.Equal(
            "http://192.168.1.100/ajaxcom?szCmd=%7B%22SysCtrl%22:%7B%22PtzCtrl%22:%7B%22nChanel%22:0,%22szPtzCmd%22:%22preset_call%22,%22byValue%22:0%7D%7D%7D",
            url);
    }

    [Fact]
    public void Batch_script_doubles_percent_signs_and_matches_curl_style()
    {
        var step = new ActionStep { Type = ActionStepType.Camera, CameraName = "Front", CameraAction = CameraAction.PresetCall, Preset = 0 };
        var bat = ScriptExporter.BuildBatch([step], Cameras(), includeLogin: false);
        Assert.Contains(
            "curl -X POST \"http://192.168.1.100/ajaxcom?szCmd=%%7B%%22SysCtrl%%22:%%7B%%22PtzCtrl%%22:%%7B%%22nChanel%%22:0,%%22szPtzCmd%%22:%%22preset_call%%22,%%22byValue%%22:0%%7D%%7D%%7D\" -H \"Content-Length: 0\" --insecure",
            bat);
    }

    [Fact]
    public void PtzOptics_preset_pan_stop_and_absolute_strings()
    {
        var cameras = Cameras();
        var preset = new ActionStep { Type = ActionStepType.Camera, CameraName = "Side", CameraAction = CameraAction.PresetCall, Preset = 3 };
        Assert.Equal("http://192.168.1.102/cgi-bin/ptzctrl.cgi?ptzcmd&poscall&3", CameraProtocol.BuildRequests(preset, cameras)[0].Url);

        var pan = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = "Side",
            CameraAction = CameraAction.PanTilt,
            Direction = PanTiltDirection.Left,
            PanSpeed = 2,
            TiltSpeed = 2,
            Seconds = 35
        };
        var requests = CameraProtocol.BuildRequests(pan, cameras);
        Assert.Equal("http://192.168.1.102/cgi-bin/ptzctrl.cgi?ptzcmd&left&2&2", requests[0].Url);
        Assert.Equal(35, requests[0].WaitAfterSeconds);
        Assert.Equal("http://192.168.1.102/cgi-bin/ptzctrl.cgi?ptzcmd&ptzstop", requests[1].Url);

        var abs = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = "Main",
            CameraAction = CameraAction.Absolute,
            PanSpeed = 4,
            TiltSpeed = 3,
            PanPositionHex = "0x12a",
            TiltPositionHex = "ff00"
        };
        Assert.Equal("http://192.168.1.101/cgi-bin/ptzctrl.cgi?ptzcmd&abs&4&3&012A&FF00", CameraProtocol.BuildRequests(abs, cameras)[0].Url);
    }

    [Fact]
    public void Multiple_cameras_in_one_step_build_one_request_each()
    {
        var step = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraNames = ["Main", "Side", "Front"],
            CameraAction = CameraAction.PresetCall,
            Preset = 1
        };
        var requests = CameraProtocol.BuildRequests(step, Cameras());
        Assert.Equal(3, requests.Count);
        Assert.Contains("poscall&1", requests[0].Url);
        Assert.Contains("ajaxcom", requests[2].Url);
    }

    [Fact]
    public void Login_is_left_out_of_scripts_unless_requested()
    {
        var cameras = Cameras();
        cameras[1].User = "camuser";
        cameras[1].Password = "secret-value";
        var step = new ActionStep { Type = ActionStepType.Camera, CameraName = "Main", CameraAction = CameraAction.PresetCall, Preset = 2 };

        var without = ScriptExporter.BuildBatch([step], cameras, includeLogin: false);
        Assert.DoesNotContain("secret-value", without);
        Assert.DoesNotContain("--digest", without);

        var with = ScriptExporter.BuildBatch([step], cameras, includeLogin: true);
        Assert.Contains("--digest -u \"camuser:secret-value\"", with);
    }

    [Fact]
    public void Mixer_message_strings_use_zero_based_channels_and_the_socket_io_prefix()
    {
        Assert.Equal("SETD^i.0.mute^1", MixerProtocol.Mute(1, true));
        Assert.Equal("SETD^i.2.mute^0", MixerProtocol.Mute(3, false));
        Assert.Equal("SETD^i.0.mix^0.5", MixerProtocol.ChannelLevel(1, 0.5));
        Assert.Equal("SETD^m.mix^0.4", MixerProtocol.MasterLevel(0.4));
        Assert.Equal("3:::SETD^i.0.mute^1", MixerProtocol.Frame(MixerProtocol.Mute(1, true)));
        Assert.Equal("3:::ALIVE", MixerProtocol.KeepAlive);
        Assert.Equal("ws://192.168.1.50", MixerProtocol.WebSocketUrl("192.168.1.50"));
        Assert.Equal("ws://192.168.1.50", MixerProtocol.WebSocketUrl("192.168.1.50", MixerSettings.DefaultPort));
        Assert.Equal("ws://192.168.1.50:81", MixerProtocol.WebSocketUrl("192.168.1.50", 81));
        Assert.Equal("LOADSNAPSHOT^Sunday^Opening", MixerProtocol.LoadSnapshot("Sunday", "Opening"));
        Assert.Equal(1, MixerProtocol.MuteGroupBit(1));
        Assert.Equal(32, MixerProtocol.MuteGroupBit(6));
        Assert.Equal(0b101, MixerProtocol.ApplyMuteGroup(0b100, 1, true));
    }

    [Fact]
    public void Camera_and_mixer_settings_round_trip_and_old_config_starts_with_no_cameras()
    {
        var config = AppConfig.CreateDefault();
        config.EnsureDevices();
        config.Cameras = Cameras();
        config.Cameras[1].User = "camuser";
        config.Cameras[1].Password = "stored";
        config.Mixer.Ip = "192.168.1.50";
        config.Triggers[0].Steps.Add(new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = "Front",
            CameraAction = CameraAction.PresetCall,
            Preset = 5
        });

        var loaded = AppConfig.LoadFromJson(config.ToJson());
        Assert.Equal(3, loaded.Cameras.Count);
        Assert.Equal("Front", loaded.Cameras[0].Name);
        Assert.Equal(CameraType.Fomaku, loaded.Cameras[0].Type);
        Assert.Equal("192.168.1.100", loaded.Cameras[0].Ip);
        Assert.Equal("camuser", loaded.Cameras[1].User);
        Assert.Equal("stored", loaded.Cameras[1].Password);
        Assert.Equal("192.168.1.50", loaded.Mixer.Ip);
        var cameraStep = loaded.Triggers[0].Steps.Last();
        Assert.Equal(ActionStepType.Camera, cameraStep.Type);
        Assert.Equal(5, cameraStep.Preset);

        var old = AppConfig.LoadFromJson("""{ "webPageUrl": "https://example.invalid", "triggers": [] }""");
        Assert.Empty(old.Cameras);
        Assert.Equal("", old.Mixer.Ip);
        Assert.Equal(MixerSettings.DefaultPort, old.Mixer.Port);
        Assert.Equal("https://example.invalid", old.EffectiveWebPageUrl);
    }

    [Fact]
    public void Default_port_80_is_left_off_camera_and_mixer_urls()
    {
        var onDefault = Cameras();
        var step = new ActionStep { Type = ActionStepType.Camera, CameraName = "Main", CameraAction = CameraAction.PresetCall, Preset = 2 };
        Assert.Equal("http://192.168.1.101/cgi-bin/ptzctrl.cgi?ptzcmd&poscall&2", CameraProtocol.BuildRequests(step, onDefault)[0].Url);
        Assert.DoesNotContain(":80", CameraProtocol.BuildRequests(step, onDefault)[0].Url);

        var custom = Cameras();
        custom[1].Port = 8080;
        Assert.StartsWith("http://192.168.1.101:8080/", CameraProtocol.BuildRequests(step, custom)[0].Url);

        var fomaku = new ActionStep { Type = ActionStepType.Camera, CameraName = "Front", CameraAction = CameraAction.PresetCall, Preset = 0 };
        var wide = Cameras();
        wide[0].Port = 8080;
        Assert.StartsWith("http://192.168.1.100:8080/ajaxcom", CameraProtocol.BuildRequests(fomaku, wide)[0].Url);

        var mixerStep = new ActionStep { Type = ActionStepType.Mixer, MixerAction = MixerAction.MuteChannel, MixerChannel = 1 };
        var script = ScriptExporter.BuildPowerShell(
            [step, mixerStep],
            custom,
            new MixerSettings { Ip = "192.168.1.50", Port = 81 },
            includeLogin: false,
            cameraHttpSeconds: 9);
        Assert.Contains("http://192.168.1.101:8080/", script, StringComparison.Ordinal);
        Assert.Contains("$script:MixerIp = '192.168.1.50:81'", script, StringComparison.Ordinal);
        Assert.Contains("FromSeconds(9)", script, StringComparison.Ordinal);

        var plain = ScriptExporter.BuildPowerShell([step, mixerStep], onDefault, new MixerSettings { Ip = "192.168.1.50" }, includeLogin: false);
        Assert.Contains("$script:MixerIp = '192.168.1.50'", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("192.168.1.50:80", plain, StringComparison.Ordinal);
        Assert.Contains("FromSeconds(5)", plain, StringComparison.Ordinal);
    }

}
