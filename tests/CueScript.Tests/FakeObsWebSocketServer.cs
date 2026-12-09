using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CueScript.Tests;

/// <summary>
/// Minimal obs-websocket v5 stand-in for tests: Hello / Identify / Identified, then op 6/7 requests.
/// </summary>
internal sealed class FakeObsWebSocketServer : IAsyncDisposable
{
    private static readonly byte[] WebsocketMagic = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"u8.ToArray();

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<Task> _clients = new();
    private int _started;

    public int Port { get; }

    public string Password { get; init; } = ObsAuth.ProtocolExamplePassword;

    public string Salt { get; init; } = ObsAuth.ProtocolExampleSalt;

    public string Challenge { get; init; } = ObsAuth.ProtocolExampleChallenge;

    public bool RequireAuthentication { get; init; } = true;

    public string ObsVersion { get; init; } = "30.2.2";

    public string WebSocketVersion { get; init; } = "5.5.2";

    public List<string> Scenes { get; } = ["Program", "Message", "Announcements"];

    public ConcurrentQueue<string> ReceivedRequestTypes { get; } = new();

    public string? LastIdentifyAuthentication { get; private set; }

    public int SceneItemId { get; init; } = 12;

    public FakeObsWebSocketServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
    }

    public string Url => $"ws://127.0.0.1:{Port}";

    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return;
        }

        _ = AcceptLoopAsync();
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var tcp = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
                var task = Task.Run(() => HandleClientAsync(tcp), CancellationToken.None);
                lock (_clients)
                {
                    _clients.Add(task);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
        catch (ObjectDisposedException)
        {
            // shutting down
        }
    }

    private async Task HandleClientAsync(TcpClient tcp)
    {
        using (tcp)
        {
        await using var stream = tcp.GetStream();
        var subprotocol = await UpgradeAsync(stream, _cts.Token).ConfigureAwait(false);
        using var socket = WebSocket.CreateFromStream(
            stream,
            isServer: true,
            subProtocol: subprotocol,
            keepAliveInterval: TimeSpan.FromSeconds(30));

        try
        {
            var hello = BuildHello();
            await SendAsync(socket, hello, _cts.Token).ConfigureAwait(false);

            var identifyJson = await ReceiveAsync(socket, _cts.Token).ConfigureAwait(false);
            var (identifyOp, identifyData) = ObsProtocol.ParseEnvelope(identifyJson);
            if (identifyOp != (int)ObsOpCode.Identify)
            {
                await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "expected Identify", _cts.Token)
                    .ConfigureAwait(false);
                return;
            }

            LastIdentifyAuthentication = ObsProtocol.GetString(identifyData, "authentication");
            if (RequireAuthentication)
            {
                var expected = ObsAuth.CreateAuthenticationString(Password, Salt, Challenge);
                if (!string.Equals(LastIdentifyAuthentication, expected, StringComparison.Ordinal))
                {
                    await socket.CloseAsync((WebSocketCloseStatus)4009, "AuthenticationFailed", _cts.Token)
                        .ConfigureAwait(false);
                    return;
                }
            }

            await SendAsync(socket, """{"op":2,"d":{"negotiatedRpcVersion":1}}""", _cts.Token).ConfigureAwait(false);

            while (socket.State == WebSocketState.Open && !_cts.IsCancellationRequested)
            {
                var json = await ReceiveAsync(socket, _cts.Token).ConfigureAwait(false);
                var (op, data) = ObsProtocol.ParseEnvelope(json);
                if (op != (int)ObsOpCode.Request)
                {
                    continue;
                }

                var requestType = ObsProtocol.GetString(data, "requestType") ?? string.Empty;
                var requestId = ObsProtocol.GetString(data, "requestId") ?? string.Empty;
                ReceivedRequestTypes.Enqueue(requestType);
                var response = BuildResponse(requestType, requestId, data);
                await SendAsync(socket, response, _cts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
        catch (WebSocketException)
        {
            // client went away
        }
        }
    }

    private string BuildHello()
    {
        if (RequireAuthentication)
        {
            return JsonSerializer.Serialize(new
            {
                op = 0,
                d = new
                {
                    obsStudioVersion = ObsVersion,
                    obsWebSocketVersion = WebSocketVersion,
                    rpcVersion = 1,
                    authentication = new { challenge = Challenge, salt = Salt }
                }
            });
        }

        return JsonSerializer.Serialize(new
        {
            op = 0,
            d = new
            {
                obsStudioVersion = ObsVersion,
                obsWebSocketVersion = WebSocketVersion,
                rpcVersion = 1
            }
        });
    }

    private string BuildResponse(string requestType, string requestId, JsonElement request)
    {
        object status = new { result = true, code = 100 };
        object payload = requestType switch
        {
            "GetVersion" => new
            {
                requestType,
                requestId,
                requestStatus = status,
                responseData = new { obsVersion = ObsVersion, obsWebSocketVersion = WebSocketVersion, rpcVersion = 1 }
            },
            "GetSceneList" => new
            {
                requestType,
                requestId,
                requestStatus = status,
                responseData = new
                {
                    currentProgramSceneName = Scenes.Count > 0 ? Scenes[0] : null,
                    scenes = Scenes.Select((name, index) => new { sceneIndex = index, sceneName = name }).ToArray()
                }
            },
            "GetSceneItemId" => new
            {
                requestType,
                requestId,
                requestStatus = status,
                responseData = new { sceneItemId = SceneItemId }
            },
            _ => new { requestType, requestId, requestStatus = status }
        };

        return JsonSerializer.Serialize(new { op = 7, d = payload });
    }

    private static async Task<string?> UpgradeAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        // Read exactly through the header terminator so we don't consume WebSocket frame bytes.
        var headerBytes = new MemoryStream();
        var match = 0;
        var trailer = new byte[] { 13, 10, 13, 10 };
        var one = new byte[1];
        while (match < 4)
        {
            var read = await stream.ReadAsync(one, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new InvalidOperationException("No WebSocket upgrade request.");
            }

            headerBytes.WriteByte(one[0]);
            match = one[0] == trailer[match] ? match + 1 : (one[0] == trailer[0] ? 1 : 0);
        }

        var headerText = Encoding.ASCII.GetString(headerBytes.ToArray());
        var headerLines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        if (headerLines.Length == 0)
        {
            throw new InvalidOperationException("No WebSocket upgrade request.");
        }

        string? key = null;
        string? requestedProtocol = null;
        foreach (var line in headerLines.Skip(1))
        {
            var split = line.IndexOf(':');
            if (split < 0)
            {
                continue;
            }

            var name = line[..split].Trim();
            var value = line[(split + 1)..].Trim();
            if (name.Equals("Sec-WebSocket-Key", StringComparison.OrdinalIgnoreCase))
            {
                key = value;
            }
            else if (name.Equals("Sec-WebSocket-Protocol", StringComparison.OrdinalIgnoreCase))
            {
                requestedProtocol = value.Split(',')[0].Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException("WebSocket upgrade was missing Sec-WebSocket-Key.");
        }

        var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        var protocolHeader = string.IsNullOrEmpty(requestedProtocol)
            ? string.Empty
            : $"Sec-WebSocket-Protocol: {requestedProtocol}\r\n";
        var response =
            "HTTP/1.1 101 Switching Protocols\r\n" +
            "Upgrade: websocket\r\n" +
            "Connection: Upgrade\r\n" +
            $"Sec-WebSocket-Accept: {accept}\r\n" +
            protocolHeader +
            "\r\n";
        var bytes = Encoding.ASCII.GetBytes(response);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        return string.IsNullOrEmpty(requestedProtocol) ? null : requestedProtocol;
    }

    private static async Task SendAsync(WebSocket socket, string json, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> ReceiveAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        using var message = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                throw new WebSocketException("Client closed.");
            }

            message.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                return Encoding.UTF8.GetString(message.ToArray());
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        List<Task> copy;
        lock (_clients)
        {
            copy = _clients.ToList();
        }

        try
        {
            await Task.WhenAny(Task.WhenAll(copy), Task.Delay(1000)).ConfigureAwait(false);
        }
        catch
        {
            // ignored
        }

        _cts.Dispose();
    }
}
