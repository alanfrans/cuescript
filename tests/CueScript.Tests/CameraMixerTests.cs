using CueScript;

namespace CueScript.Tests;

public class CameraMixerTests
{
    private static List<CameraDevice> Cameras() =>
    [
        new CameraDevice { Name = "Front", Type = CameraType.Fomaku, Ip = "10.0.0.110" },
        new CameraDevice { Name = "Main", Type = CameraType.PTZOptics, Ip = "10.0.0.56" },
        new CameraDevice { Name = "Side", Type = CameraType.PTZOptics, Ip = "10.0.0.111" }
    ];

    [Fact]
    public void Fomaku_preset_url_matches_the_front_camera_batch_file()
    {
        var url = CameraProtocol.FomakuUrl("10.0.0.110", "preset_call", 0);
        Assert.Equal(
            "http://10.0.0.110/ajaxcom?szCmd=%7B%22SysCtrl%22:%7B%22PtzCtrl%22:%7B%22nChanel%22:0,%22szPtzCmd%22:%22preset_call%22,%22byValue%22:0%7D%7D%7D",
            url);
    }

    [Fact]
    public void Batch_script_doubles_percent_signs_and_matches_curl_style()
    {
        var step = new ActionStep { Type = ActionStepType.Camera, CameraName = "Front", CameraAction = CameraAction.PresetCall, Preset = 0 };
        var bat = ScriptExporter.BuildBatch([step], Cameras(), includeLogin: false);
        Assert.Contains(
            "curl -X POST \"http://10.0.0.110/ajaxcom?szCmd=%%7B%%22SysCtrl%%22:%%7B%%22PtzCtrl%%22:%%7B%%22nChanel%%22:0,%%22szPtzCmd%%22:%%22preset_call%%22,%%22byValue%%22:0%%7D%%7D%%7D\" -H \"Content-Length: 0\" --insecure",
            bat);
    }

    [Fact]
    public void PtzOptics_preset_pan_stop_and_absolute_strings()
    {
        var cameras = Cameras();
        var preset = new ActionStep { Type = ActionStepType.Camera, CameraName = "Side", CameraAction = CameraAction.PresetCall, Preset = 3 };
        Assert.Equal("http://10.0.0.111/cgi-bin/ptzctrl.cgi?ptzcmd&poscall&3", CameraProtocol.BuildRequests(preset, cameras)[0].Url);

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
        Assert.Equal("http://10.0.0.111/cgi-bin/ptzctrl.cgi?ptzcmd&left&2&2", requests[0].Url);
        Assert.Equal(35, requests[0].WaitAfterSeconds);
        Assert.Equal("http://10.0.0.111/cgi-bin/ptzctrl.cgi?ptzcmd&ptzstop", requests[1].Url);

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
        Assert.Equal("http://10.0.0.56/cgi-bin/ptzctrl.cgi?ptzcmd&abs&4&3&012A&FF00", CameraProtocol.BuildRequests(abs, cameras)[0].Url);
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
        Assert.Equal("ws://10.0.0.20", MixerProtocol.WebSocketUrl("10.0.0.20"));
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
        config.Mixer.Ip = "10.0.0.20";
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
        Assert.Equal("10.0.0.110", loaded.Cameras[0].Ip);
        Assert.Equal("camuser", loaded.Cameras[1].User);
        Assert.Equal("stored", loaded.Cameras[1].Password);
        Assert.Equal("10.0.0.20", loaded.Mixer.Ip);
        var cameraStep = loaded.Triggers[0].Steps.Last();
        Assert.Equal(ActionStepType.Camera, cameraStep.Type);
        Assert.Equal(5, cameraStep.Preset);

        var old = AppConfig.LoadFromJson("""{ "webPageUrl": "https://example.invalid", "triggers": [] }""");
        Assert.Empty(old.Cameras);
        Assert.Equal("", old.Mixer.Ip);
        Assert.Equal("https://example.invalid", old.EffectiveWebPageUrl);
    }

}
