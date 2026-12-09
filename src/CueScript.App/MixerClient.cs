using System.Net.WebSockets;
using System.Text;
using CueScript;

namespace CueScript.App;

/// <summary>Sends Soundcraft Ui text messages over a websocket. Untested on a real Ui16.</summary>
internal static class MixerClient
{
    public static async Task ExecuteAsync(
        ActionStep step,
        MixerSettings mixer,
        Action<string> log,
        CancellationToken cancellationToken,
        TimeoutSettings? timeouts = null)
    {
        if (string.IsNullOrWhiteSpace(mixer.Ip))
        {
            throw new InvalidOperationException("Mixer IP is not set in Settings.");
        }

        var limits = timeouts ?? new TimeoutSettings();
        using var socket = new ClientWebSocket();
        var uri = new Uri(MixerProtocol.WebSocketUrl(mixer.Ip, mixer.Port));
        using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        connectTimeout.CancelAfter(TimeSpan.FromSeconds(limits.MixerConnectSeconds));
        await socket.ConnectAsync(uri, connectTimeout.Token).ConfigureAwait(false);
        log("Mixer connected: " + uri);

        var state = new MixerListenState();
        var listen = Task.Run(() => ListenAsync(socket, state, cancellationToken), cancellationToken);
        await SendFrameAsync(socket, MixerProtocol.KeepAlive, cancellationToken).ConfigureAwait(false);

        try
        {
            switch (step.MixerAction)
            {
                case MixerAction.MuteChannel:
                    await SendCommandAsync(socket, MixerProtocol.Mute(step.MixerChannel, true), log, cancellationToken).ConfigureAwait(false);
                    break;
                case MixerAction.UnmuteChannel:
                    await SendCommandAsync(socket, MixerProtocol.Mute(step.MixerChannel, false), log, cancellationToken).ConfigureAwait(false);
                    break;
                case MixerAction.SetChannelLevel:
                    await SendCommandAsync(socket, MixerProtocol.ChannelLevel(step.MixerChannel, step.MixerLevel), log, cancellationToken).ConfigureAwait(false);
                    break;
                case MixerAction.SetMasterLevel:
                    await SendCommandAsync(socket, MixerProtocol.MasterLevel(step.MixerLevel), log, cancellationToken).ConfigureAwait(false);
                    break;
                case MixerAction.MuteGroupOn:
                case MixerAction.MuteGroupOff:
                    await Task.Delay(limits.MixerMuteGroupWaitMilliseconds, cancellationToken).ConfigureAwait(false);
                    var on = step.MixerAction == MixerAction.MuteGroupOn;
                    var mask = MixerProtocol.ApplyMuteGroup(state.MuteGroupMask ?? 0, step.MixerMuteGroup, on);
                    if (state.MuteGroupMask is null)
                    {
                        log("Mixer did not report the current mute-group mask. Sending only the selected group.");
                    }

                    await SendCommandAsync(socket, MixerProtocol.MuteGroupMask(mask), log, cancellationToken).ConfigureAwait(false);
                    break;
                case MixerAction.LoadShow:
                    await SendCommandAsync(socket, MixerProtocol.LoadShow(step.MixerShow ?? string.Empty), log, cancellationToken).ConfigureAwait(false);
                    break;
                case MixerAction.LoadSnapshot:
                    await SendCommandAsync(socket, MixerProtocol.LoadSnapshot(step.MixerShow ?? string.Empty, step.MixerSnapshot ?? string.Empty), log, cancellationToken).ConfigureAwait(false);
                    break;
                case MixerAction.FadeChannel:
                    await FadeAsync(socket, step, log, cancellationToken).ConfigureAwait(false);
                    break;
            }
        }
        finally
        {
            try
            {
                if (socket.State == WebSocketState.Open)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch
            {
                // Closing is best-effort.
            }

            try
            {
                await listen.ConfigureAwait(false);
            }
            catch
            {
                // Listener ends when the socket closes.
            }
        }
    }

    private static async Task FadeAsync(ClientWebSocket socket, ActionStep step, Action<string> log, CancellationToken cancellationToken)
    {
        var steps = Math.Max(1, (int)Math.Round(Math.Max(0.2, step.Seconds) * 10));
        var from = 0d;
        log("Mixer fade starts from 0 because the current fader position is not read. " + MixerProtocol.UntestedNote);
        var levels = MixerProtocol.FadeLevels(from, step.MixerLevel, steps);
        var pause = TimeSpan.FromSeconds(step.Seconds / steps);
        foreach (var level in levels)
        {
            await SendCommandAsync(socket, MixerProtocol.ChannelLevel(step.MixerChannel, level), log, cancellationToken).ConfigureAwait(false);
            await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task SendCommandAsync(ClientWebSocket socket, string message, Action<string> log, CancellationToken cancellationToken)
    {
        log("Mixer send: " + MixerProtocol.Frame(message));
        await SendFrameAsync(socket, MixerProtocol.Frame(message), cancellationToken).ConfigureAwait(false);
    }

    private static async Task SendFrameAsync(ClientWebSocket socket, string frame, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(frame);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, cancellationToken).ConfigureAwait(false);
    }

    private static async Task ListenAsync(ClientWebSocket socket, MixerListenState state, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        var text = new StringBuilder();
        while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                break;
            }

            text.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
            if (!result.EndOfMessage)
            {
                continue;
            }

            foreach (var line in text.ToString().Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("3:::", StringComparison.Ordinal))
                {
                    trimmed = trimmed[4..];
                }

                if (trimmed.StartsWith("SETD^mgmask^", StringComparison.Ordinal))
                {
                    var value = trimmed["SETD^mgmask^".Length..];
                    if (int.TryParse(value, out var mask))
                    {
                        state.MuteGroupMask = mask;
                    }
                }
            }

            text.Clear();
        }
    }

    private sealed class MixerListenState
    {
        public int? MuteGroupMask { get; set; }
    }
}
