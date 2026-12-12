using CueScript;

namespace CueScript.Tests;

public class ViscaScriptTests
{
    [Fact]
    public void Visca_exports_as_powershell_sockets_and_batch_refuses()
    {
        var udp = Camera(CameraType.ViscaOverIp, 52381);
        var home = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = "Wide",
            CameraAction = CameraAction.Home
        };

        var batch = Assert.Throws<InvalidOperationException>(() =>
            ScriptExporter.BuildBatch([home], [udp], includeLogin: false));
        Assert.Equal(
            "VISCA camera commands export as PowerShell only. Switch Script Maker to .ps1.",
            batch.Message);

        var script = ScriptExporter.BuildPowerShell([home], [udp], mixer: null, includeLogin: false);
        Assert.Contains("[System.Net.Sockets.UdpClient]", script, StringComparison.Ordinal);
        Assert.Contains("192.0.2.10", script, StringComparison.Ordinal);
        Assert.Contains("52381", script, StringComparison.Ordinal);
        Assert.Contains(
            "0x01, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00, 0x01, 0x81, 0x01, 0x06, 0x04, 0xFF",
            script,
            StringComparison.Ordinal);
        Assert.DoesNotContain("camuser", script, StringComparison.Ordinal);

        var tcp = Camera(CameraType.ViscaTcp, 5678);
        var tcpScript = ScriptExporter.BuildPowerShell([home], [tcp], mixer: null, includeLogin: true);
        Assert.Contains("[System.Net.Sockets.TcpClient]", tcpScript, StringComparison.Ordinal);
        Assert.Contains("5678", tcpScript, StringComparison.Ordinal);
        Assert.Contains("0x81, 0x01, 0x06, 0x04, 0xFF", tcpScript, StringComparison.Ordinal);
        Assert.DoesNotContain("0x01, 0x00, 0x00, 0x05", tcpScript, StringComparison.Ordinal);
        Assert.DoesNotContain("UdpClient", tcpScript, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", tcpScript, StringComparison.Ordinal);

        var move = new ActionStep
        {
            Type = ActionStepType.Camera,
            CameraName = "Wide",
            CameraAction = CameraAction.PanTilt,
            Direction = PanTiltDirection.Left,
            PanSpeed = 8,
            TiltSpeed = 4,
            Seconds = 1.5
        };
        var moved = ScriptExporter.BuildPowerShell([move], [udp], mixer: null, includeLogin: false);
        Assert.Contains("0x00, 0x00, 0x00, 0x01", moved, StringComparison.Ordinal);
        Assert.Contains("0x00, 0x00, 0x00, 0x02", moved, StringComparison.Ordinal);
        Assert.Contains("Start-Sleep -Seconds 1.5", moved, StringComparison.Ordinal);
        Assert.Contains("0x03, 0x03", moved, StringComparison.Ordinal);

        var http = new CameraDevice
        {
            Name = "Wide",
            Type = CameraType.PTZOptics,
            Ip = "192.0.2.10",
            Port = 80
        };
        var httpScript = ScriptExporter.BuildPowerShell([home], [http], mixer: null, includeLogin: false);
        Assert.Contains("HttpClient", httpScript, StringComparison.Ordinal);
        Assert.DoesNotContain("UdpClient", httpScript, StringComparison.Ordinal);
        Assert.Contains("curl", ScriptExporter.BuildBatch([home], [http], includeLogin: false), StringComparison.Ordinal);
    }

    private static CameraDevice Camera(string type, int port) => new()
    {
        Name = "Wide",
        Type = type,
        Ip = "192.0.2.10",
        Port = port,
        User = "camuser",
        Password = "secret"
    };
}
