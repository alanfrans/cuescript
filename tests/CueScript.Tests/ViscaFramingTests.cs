using CueScript;

namespace CueScript.Tests;

public class ViscaFramingTests
{
    [Fact]
    public void Udp_header_is_payload_type_length_and_sequence()
    {
        var payload = new byte[] { 0x81, 0x01, 0x04, 0x3F, 0x02, 0x00, 0xFF };
        var packet = ViscaFraming.FrameUdp(payload, 1);
        Assert.Equal(
            "01 00 00 07 00 00 00 01 81 01 04 3F 02 00 FF",
            Hex(packet));
        Assert.Equal(ViscaFraming.HeaderLength + payload.Length, packet.Length);
        Assert.Equal(0x01, packet[0]);
        Assert.Equal(0x00, packet[1]);
        Assert.Equal(payload.Length, (packet[2] << 8) | packet[3]);
    }

    [Fact]
    public void Sequence_number_is_big_endian_and_does_not_include_the_header_in_the_length()
    {
        var payload = new byte[] { 0x81, 0x01, 0x06, 0x04, 0xFF };
        var packet = ViscaFraming.FrameUdp(payload, 0x01020304);
        Assert.Equal("01 00 00 05 01 02 03 04 81 01 06 04 FF", Hex(packet));
    }

    [Fact]
    public void Tcp_raw_is_the_visca_payload_without_the_sony_header()
    {
        var payload = new byte[] { 0x81, 0x01, 0x06, 0x04, 0xFF };
        var onWire = ViscaFraming.OnWire("tcp-raw", payload, 1);
        Assert.Equal("81 01 06 04 FF", Hex(onWire));
        Assert.NotEqual(0x01, onWire[0]);
    }

    [Fact]
    public void Built_in_udp_profile_frames_preset_pan_zoom_and_increments_the_sequence()
    {
        var camera = new CameraDevice
        {
            Name = "Cam",
            Type = CameraType.ViscaOverIp,
            Ip = "192.0.2.10",
            Port = 52381,
            Address = 1
        };

        var preset = Command(camera, CameraAction.PresetCall, preset: 0);
        Assert.Equal("01 00 00 07 00 00 00 01 81 01 04 3F 02 00 FF", Hex(preset[0].Bytes!));

        var pan = Command(camera, CameraAction.PanTilt, direction: PanTiltDirection.Left, pan: 5, tilt: 3, seconds: 1.5);
        Assert.Equal(2, pan.Count);
        Assert.Equal("01 00 00 09 00 00 00 01 81 01 06 01 05 03 01 03 FF", Hex(pan[0].Bytes!));
        Assert.Equal("01 00 00 09 00 00 00 02 81 01 06 01 05 03 03 03 FF", Hex(pan[1].Bytes!));
        Assert.Equal(1.5, pan[0].WaitAfterSeconds);
        Assert.Equal(0, pan[1].WaitAfterSeconds);
        Assert.Equal("udp-sony", pan[0].Transport);
        Assert.Equal(52381, pan[0].Port);

        var zoom = Command(camera, CameraAction.ZoomIn, zoom: 4);
        Assert.Equal("01 00 00 06 00 00 00 01 81 01 04 07 24 FF", Hex(zoom[0].Bytes!));

        var home = Command(camera, CameraAction.Home);
        Assert.Equal("01 00 00 05 00 00 00 01 81 01 06 04 FF", Hex(home[0].Bytes!));
    }

    [Fact]
    public void Camera_address_is_a_byte_from_1_to_7_and_tcp_has_no_header()
    {
        var camera = new CameraDevice
        {
            Name = "Cam",
            Type = CameraType.ViscaTcp,
            Ip = "192.0.2.10",
            Port = 5678,
            Address = 7
        };
        var preset = Command(camera, CameraAction.PresetCall, preset: 3);
        Assert.Equal("87 01 04 3F 02 03 FF", Hex(preset[0].Bytes!));
        Assert.Equal("tcp-raw", preset[0].Transport);
        Assert.DoesNotContain("01 00", Hex(preset[0].Bytes!), StringComparison.Ordinal);

        camera.Address = 8;
        var error = Assert.Throws<InvalidOperationException>(() => Command(camera, CameraAction.Home));
        Assert.Equal("VISCA camera address must be from 1 to 7.", error.Message);
    }

    [Fact]
    public void Diagonal_and_zoom_out_use_the_visca_direction_bytes()
    {
        var camera = new CameraDevice
        {
            Name = "Cam",
            Type = CameraType.ViscaOverIp,
            Ip = "192.0.2.10",
            Port = 52381
        };
        var diagonal = Command(camera, CameraAction.PanTilt, direction: PanTiltDirection.UpRight, pan: 24, tilt: 20);
        Assert.Equal("01 00 00 09 00 00 00 01 81 01 06 01 18 14 02 01 FF", Hex(diagonal[0].Bytes!));

        var zoomOut = Command(camera, CameraAction.ZoomOut, zoom: 7);
        Assert.Equal("01 00 00 06 00 00 00 01 81 01 04 07 37 FF", Hex(zoomOut[0].Bytes!));

        var stop = Command(camera, CameraAction.Stop, pan: 1, tilt: 1);
        Assert.Equal(2, stop.Count);
        Assert.Equal("01 00 00 09 00 00 00 01 81 01 06 01 01 01 03 03 FF", Hex(stop[0].Bytes!));
        Assert.Equal("01 00 00 06 00 00 00 02 81 01 04 07 00 FF", Hex(stop[1].Bytes!));
    }

    private static IReadOnlyList<CameraHttpRequest> Command(
        CameraDevice camera,
        CameraAction action,
        int preset = 0,
        PanTiltDirection direction = PanTiltDirection.Left,
        int pan = 1,
        int tilt = 1,
        int zoom = 0,
        double seconds = 0) =>
        CameraProtocol.BuildRequests(
            new ActionStep
            {
                Type = ActionStepType.Camera,
                CameraName = camera.Name,
                CameraAction = action,
                Preset = preset,
                Direction = direction,
                PanSpeed = pan,
                TiltSpeed = tilt,
                ZoomSpeed = zoom,
                Seconds = seconds
            },
            [camera]);

    private static string Hex(byte[] bytes) =>
        string.Join(" ", bytes.Select(b => b.ToString("X2")));
}
