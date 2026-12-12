using System.Net.Sockets;
using CueScript;

namespace CueScript.App;

/// <summary>Sends one VISCA command with System.Net.Sockets. UDP does not wait for a camera reply.</summary>
internal static class ViscaClient
{
    public static async Task SendAsync(CameraHttpRequest request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (request.Bytes is null || request.Bytes.Length == 0)
        {
            throw new InvalidOperationException("Camera " + request.CameraName + " has an empty VISCA command.");
        }

        if (string.IsNullOrWhiteSpace(request.Ip))
        {
            throw new InvalidOperationException("Camera " + request.CameraName + " has no IP address.");
        }

        if (request.Port is < 1 or > 65535)
        {
            throw new InvalidOperationException("Camera " + request.CameraName + " has no VISCA port.");
        }

        if (string.Equals(request.Transport, "tcp-raw", StringComparison.Ordinal))
        {
            await SendTcpAsync(request, timeout, cancellationToken).ConfigureAwait(false);
            return;
        }

        await SendUdpAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static async Task SendUdpAsync(CameraHttpRequest request, CancellationToken cancellationToken)
    {
        using var udp = new UdpClient();
        await udp.SendAsync(request.Bytes!, request.Bytes!.Length, request.Ip, request.Port).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SendTcpAsync(CameraHttpRequest request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var tcp = new TcpClient();
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeout > TimeSpan.Zero)
        {
            timeoutSource.CancelAfter(timeout);
        }

        try
        {
            await tcp.ConnectAsync(request.Ip, request.Port, timeoutSource.Token).ConfigureAwait(false);
            var stream = tcp.GetStream();
            await stream.WriteAsync(request.Bytes!, timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("Camera " + request.CameraName + " did not accept a VISCA connection.");
        }
    }
}
