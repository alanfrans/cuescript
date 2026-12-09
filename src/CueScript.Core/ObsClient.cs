using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace CueScript;

/// <summary>
/// obs-websocket v5 client using only <see cref="ClientWebSocket"/> and System.Text.Json.
/// Connects lazily, never logs the password, and can reconnect if OBS restarts.
/// </summary>
public sealed class ObsClient : IAsyncDisposable
{
    public const int OutputsEventSubscription = 1 << 6;

    /// <summary>Raised for obs-websocket RecordStateChanged events (background thread).</summary>
    public event Action<RecordStateEvent>? RecordStateChanged;

    /// <summary>Asks OBS where recordings are saved (GetRecordDirectory).</summary>
    public async Task<string?> GetRecordDirectoryAsync(CancellationToken cancellationToken = default)
    {
        var response = await SendRequestAsync("GetRecordDirectory", null, cancellationToken).ConfigureAwait(false);
        if (!response.Success || response.ResponseData is not { } data)
        {
            return null;
        }

        return data.TryGetProperty("recordDirectory", out var dir) && dir.ValueKind == System.Text.Json.JsonValueKind.String
            ? dir.GetString()
            : null;
    }

    public const int AuthenticationFailedCloseCode = 4009;

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(TimeoutSettings.DefaultObsRequestSeconds);

    public TimeSpan RequestTimeout { get; set; } = DefaultTimeout;

    public TimeSpan ReconnectInitialDelay { get; set; } = TimeSpan.FromMilliseconds(TimeoutSettings.DefaultObsReconnectInitialMilliseconds);

    public TimeSpan ReconnectMaxDelay { get; set; } = TimeSpan.FromMilliseconds(TimeoutSettings.DefaultObsReconnectMaxMilliseconds);

    public TimeSpan CloseTimeout { get; set; } = TimeSpan.FromSeconds(TimeoutSettings.DefaultObsCloseSeconds);

    private static readonly TimeSpan ReceiveDrainTimeout = TimeSpan.FromMilliseconds(500);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<ObsRequestResponse>> _pending = new();
    private ObsConnectionOptions _options = new();
    private ClientWebSocket? _socket;
    private CancellationTokenSource? _loopCts;
    private Task? _receiveTask;
    private CancellationTokenSource? _reconnectCts;
    private bool _disposed;

    public bool IsConnected => _socket is { State: WebSocketState.Open } && _identified;

    private volatile bool _identified;
    private volatile bool _autoReconnect = true;

    public string? LastError { get; private set; }

    public ObsConnectionOptions Options => _options.Clone();

    public void Configure(ObsConnectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var previous = _options;
        _options = options.Clone();
        if (!previous.SameEndpoint(_options))
        {
            _ = DisconnectAsync();
        }
    }

    public async Task<ObsConnectionInfo> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        return await ReadConnectionInfoAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task EnsureConnectedAsync(CancellationToken cancellationToken = default)
    {
        if (IsConnected)
        {
            return;
        }

        await ConnectAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        await _gate.WaitAsync(timeout.Token).ConfigureAwait(false);
        try
        {
            if (IsConnected)
            {
                return;
            }

            await ConnectUnlockedAsync(timeout.Token).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DisconnectAsync()
    {
        _autoReconnect = false;
        _reconnectCts?.Cancel();
        await CloseSocketAsync("Disconnected by the app.").ConfigureAwait(false);
        _autoReconnect = !_disposed;
    }

    public async Task ExecuteAsync(TriggerMapping mapping, Action<string> log, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        if (!mapping.HasObsAction)
        {
            return;
        }

        await ExecuteAsync(mapping.ObsAction, mapping.ObsScene, mapping.ObsSource, log, cancellationToken)
            .ConfigureAwait(false);
    }

    public Task ExecuteAsync(ActionStep step, Action<string> log, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (step.Type != ActionStepType.Obs || step.ObsAction == ObsActionType.None)
        {
            return Task.CompletedTask;
        }

        return ExecuteAsync(step.ObsAction, step.ObsScene, step.ObsSource, log, cancellationToken);
    }

    public async Task ExecuteAsync(
        ObsActionType action,
        string? scene,
        string? source,
        Action<string> log,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (action == ObsActionType.None)
        {
            return;
        }

        try
        {
            await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
            var message = await ExecuteConnectedAsync(action, scene, source, cancellationToken).ConfigureAwait(false);
            log(message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var text = FriendlyError(ex, _options.WebSocketUrl);
            LastError = text;
            log(text);
            StartReconnect();
        }
    }

    public async Task<ObsRequestResponse> SendRequestAsync(string requestType, object? requestData = null, CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        return await SendRequestConnectedAsync(requestType, requestData, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _autoReconnect = false;
        _reconnectCts?.Cancel();
        await CloseSocketAsync("Disposed.").ConfigureAwait(false);
        _gate.Dispose();
        _loopCts?.Dispose();
        _reconnectCts?.Dispose();
    }

    private async Task ConnectUnlockedAsync(CancellationToken cancellationToken)
    {
        await CloseSocketUnlockedAsync("Reconnecting.").ConfigureAwait(false);

        var url = _options.WebSocketUrl;
        var socket = new ClientWebSocket();
        socket.Options.AddSubProtocol(ObsProtocol.JsonSubProtocol);
        try
        {
            await socket.ConnectAsync(new Uri(url), cancellationToken).ConfigureAwait(false);
            var helloJson = await ReceiveTextAsync(socket, cancellationToken).ConfigureAwait(false);
            var hello = ObsProtocol.ParseHello(helloJson);

            string? authentication = null;
            if (hello.AuthenticationRequired)
            {
                if (string.IsNullOrEmpty(_options.Password))
                {
                    throw new InvalidOperationException(
                        "OBS requires a WebSocket password. Enter it in Settings (Tools > WebSocket Server Settings in OBS).");
                }

                authentication = ObsAuth.CreateAuthenticationString(
                    _options.Password, hello.Salt!, hello.Challenge!);
            }

            // Subscribe to Outputs events (bit 6) so RecordStateChanged reaches us.
            var identify = ObsProtocol.BuildIdentify(authentication, eventSubscriptions: OutputsEventSubscription);
            await SendTextAsync(socket, identify, cancellationToken).ConfigureAwait(false);

            var identifiedJson = await ReceiveTextAsync(socket, cancellationToken).ConfigureAwait(false);
            _ = ObsProtocol.ParseIdentified(identifiedJson);

            _socket = socket;
            _identified = true;
            LastError = null;
            _loopCts = new CancellationTokenSource();
            _receiveTask = Task.Run(() => ReceiveLoopAsync(socket, _loopCts.Token), CancellationToken.None);
            _autoReconnect = true;
        }
        catch
        {
            socket.Dispose();
            _socket = null;
            _identified = false;
            throw;
        }
    }

    private async Task<string> ExecuteConnectedAsync(ObsActionType action, string? sceneName, string? sourceName, CancellationToken cancellationToken)
    {
        switch (action)
        {
            case ObsActionType.SetCurrentProgramScene:
                {
                    var scene = Require(sceneName, "scene name");
                    var response = await SendRequestConnectedAsync(
                        "SetCurrentProgramScene",
                        new { sceneName = scene },
                        cancellationToken).ConfigureAwait(false);
                    EnsureSuccess(response);
                    return $"OBS: switched program scene to “{scene}”.";
                }
            case ObsActionType.SetCurrentPreviewScene:
                {
                    var scene = Require(sceneName, "scene name");
                    var response = await SendRequestConnectedAsync(
                        "SetCurrentPreviewScene",
                        new { sceneName = scene },
                        cancellationToken).ConfigureAwait(false);
                    EnsureSuccess(response);
                    return $"OBS: switched preview scene to “{scene}”.";
                }
            case ObsActionType.TriggerStudioModeTransition:
                {
                    var response = await SendRequestConnectedAsync(
                        "TriggerStudioModeTransition",
                        null,
                        cancellationToken).ConfigureAwait(false);
                    EnsureSuccess(response);
                    return "OBS: triggered studio mode transition.";
                }
            case ObsActionType.ShowSource:
            case ObsActionType.HideSource:
                {
                    var scene = Require(sceneName, "scene name");
                    var source = Require(sourceName, "source name");
                    var enabled = action == ObsActionType.ShowSource;
                    var idResponse = await SendRequestConnectedAsync(
                        "GetSceneItemId",
                        new { sceneName = scene, sourceName = source },
                        cancellationToken).ConfigureAwait(false);
                    EnsureSuccess(idResponse);
                    var itemId = ObsProtocol.ReadSceneItemId(idResponse.ResponseData)
                        ?? throw new InvalidOperationException($"OBS did not return a scene item id for “{source}” in “{scene}”.");
                    var setResponse = await SendRequestConnectedAsync(
                        "SetSceneItemEnabled",
                        new { sceneName = scene, sceneItemId = itemId, sceneItemEnabled = enabled },
                        cancellationToken).ConfigureAwait(false);
                    EnsureSuccess(setResponse);
                    return enabled
                        ? $"OBS: showed source “{source}” in “{scene}”."
                        : $"OBS: hid source “{source}” in “{scene}”.";
                }
            case ObsActionType.StartStream:
                EnsureSuccess(await SendRequestConnectedAsync("StartStream", null, cancellationToken).ConfigureAwait(false));
                return "OBS: started streaming.";
            case ObsActionType.StopStream:
                EnsureSuccess(await SendRequestConnectedAsync("StopStream", null, cancellationToken).ConfigureAwait(false));
                return "OBS: stopped streaming.";
            case ObsActionType.StartRecord:
                EnsureSuccess(await SendRequestConnectedAsync("StartRecord", null, cancellationToken).ConfigureAwait(false));
                return "OBS: started recording.";
            case ObsActionType.StopRecord:
                EnsureSuccess(await SendRequestConnectedAsync("StopRecord", null, cancellationToken).ConfigureAwait(false));
                return "OBS: stopped recording.";
            case ObsActionType.ToggleRecord:
                EnsureSuccess(await SendRequestConnectedAsync("ToggleRecord", null, cancellationToken).ConfigureAwait(false));
                return "OBS: toggled recording.";
            default:
                return "No OBS action configured.";
        }
    }

    private async Task<ObsConnectionInfo> ReadConnectionInfoAsync(CancellationToken cancellationToken)
    {
        var version = await SendRequestConnectedAsync("GetVersion", null, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(version);
        var scenes = await SendRequestConnectedAsync("GetSceneList", null, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(scenes);
        string? current = null;
        if (scenes.ResponseData is { } data)
        {
            current = ObsProtocol.GetString(data, "currentProgramSceneName");
        }

        var sceneNames = ObsProtocol.ReadSceneNames(scenes.ResponseData);
        var sources = new List<string>();
        foreach (var sceneName in sceneNames)
        {
            try
            {
                var items = await SendRequestConnectedAsync(
                    "GetSceneItemList",
                    new { sceneName },
                    cancellationToken).ConfigureAwait(false);
                if (items.Success)
                {
                    foreach (var source in ObsProtocol.ReadSourceNames(items.ResponseData))
                    {
                        if (!sources.Contains(source, StringComparer.OrdinalIgnoreCase))
                        {
                            sources.Add(source);
                        }
                    }
                }
            }
            catch
            {
                // Scene item lists are optional; Test connection still succeeds with scenes only.
            }
        }

        return new ObsConnectionInfo
        {
            ObsStudioVersion = version.ResponseData is { } v ? ObsProtocol.GetString(v, "obsVersion") : null,
            ObsWebSocketVersion = version.ResponseData is { } w ? ObsProtocol.GetString(w, "obsWebSocketVersion") : null,
            Scenes = sceneNames,
            CurrentProgramScene = current,
            Sources = sources
        };
    }

    private async Task<ObsRequestResponse> SendRequestConnectedAsync(string requestType, object? requestData, CancellationToken cancellationToken)
    {
        if (_socket is not { State: WebSocketState.Open } socket || !_identified)
        {
            throw new InvalidOperationException(FriendlyError(null, _options.WebSocketUrl));
        }

        var requestId = Guid.NewGuid().ToString();
        var tcs = new TaskCompletionSource<ObsRequestResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[requestId] = tcs;
        try
        {
            var json = ObsProtocol.BuildRequest(requestType, requestId, requestData);
            await SendTextAsync(socket, json, cancellationToken).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);
            await using var registration = timeout.Token.Register(() => tcs.TrySetCanceled(timeout.Token));
            return await tcs.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"OBS did not answer {requestType} in time.");
        }
        finally
        {
            _pending.TryRemove(requestId, out _);
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                var json = await ReceiveTextAsync(socket, cancellationToken).ConfigureAwait(false);
                var (op, data) = ObsProtocol.ParseEnvelope(json);
                if (op == (int)ObsOpCode.Event)
                {
                    var recordEvent = RecordingNaming.ParseRecordStateChanged(json);
                    if (recordEvent is not null)
                    {
                        try
                        {
                            RecordStateChanged?.Invoke(recordEvent);
                        }
                        catch
                        {
                            // Listeners must not break the receive loop.
                        }
                    }

                    continue;
                }

                if (op != (int)ObsOpCode.RequestResponse)
                {
                    continue;
                }

                var response = ObsProtocol.ParseRequestResponseData(data);
                if (_pending.TryGetValue(response.RequestId, out var tcs))
                {
                    tcs.TrySetResult(response);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            LastError = FriendlyError(ex, _options.WebSocketUrl);
            FailPending(ex);
        }
        finally
        {
            var drop = _identified;
            _identified = false;
            if (drop && !_disposed && _autoReconnect)
            {
                StartReconnect();
            }
        }
    }

    private void StartReconnect()
    {
        if (_disposed || !_autoReconnect)
        {
            return;
        }

        var previous = Interlocked.Exchange(ref _reconnectCts, new CancellationTokenSource());
        try
        {
            previous?.Cancel();
            previous?.Dispose();
        }
        catch
        {
            // ignored
        }

        var cts = _reconnectCts;
        _ = Task.Run(async () =>
        {
            var delay = ReconnectInitialDelay;
            while (!_disposed && _autoReconnect && !IsConnected && cts is { IsCancellationRequested: false })
            {
                try
                {
                    await Task.Delay(delay, cts.Token).ConfigureAwait(false);
                    await ConnectAsync(cts.Token).ConfigureAwait(false);
                    return;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch
                {
                    var doubled = TimeSpan.FromMilliseconds(delay.TotalMilliseconds * 2);
                    delay = doubled > ReconnectMaxDelay ? ReconnectMaxDelay : doubled;
                }
            }
        }, CancellationToken.None);
    }

    private async Task CloseSocketAsync(string reason)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await CloseSocketUnlockedAsync(reason).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task CloseSocketUnlockedAsync(string reason)
    {
        _identified = false;
        FailPending(new InvalidOperationException("OBS connection closed. " + reason));
        try
        {
            _loopCts?.Cancel();
        }
        catch
        {
            // ignored
        }

        var socket = _socket;
        _socket = null;
        if (socket is not null)
        {
            try
            {
                if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                {
                    using var timeout = new CancellationTokenSource(CloseTimeout);
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "closing", timeout.Token)
                        .ConfigureAwait(false);
                }
            }
            catch
            {
                // ignored
            }

            socket.Dispose();
        }

        if (_receiveTask is { } receive)
        {
            try
            {
                await Task.WhenAny(receive, Task.Delay(ReceiveDrainTimeout)).ConfigureAwait(false);
            }
            catch
            {
                // ignored
            }
        }

        _loopCts?.Dispose();
        _loopCts = null;
        _receiveTask = null;
    }

    private void FailPending(Exception exception)
    {
        foreach (var pair in _pending)
        {
            if (_pending.TryRemove(pair.Key, out var tcs))
            {
                tcs.TrySetException(exception);
            }
        }
    }

    private static async Task SendTextAsync(ClientWebSocket socket, string json, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<string> ReceiveTextAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        using var message = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                var status = socket.CloseStatus;
                var description = socket.CloseStatusDescription ?? string.Empty;
                if ((int?)status == AuthenticationFailedCloseCode ||
                    description.Contains("Authentication", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "OBS authentication failed. Check the WebSocket password in Settings.");
                }

                throw new WebSocketException(
                    $"OBS closed the WebSocket connection ({(int?)status} {description}).".Trim());
            }

            message.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                return Encoding.UTF8.GetString(message.ToArray());
            }

            if (message.Length > 1_000_000)
            {
                throw new InvalidOperationException("OBS message was too large.");
            }
        }
    }

    private static void EnsureSuccess(ObsRequestResponse response)
    {
        if (!response.Success)
        {
            throw new InvalidOperationException("OBS " + response.StatusText);
        }
    }

    private static string Require(string? value, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"This OBS action needs a {label}.");
        }

        return value.Trim();
    }

    public static string FriendlyError(Exception? exception, string url)
    {
        if (exception is InvalidOperationException && !string.IsNullOrWhiteSpace(exception.Message) &&
            exception.Message.StartsWith("OBS ", StringComparison.Ordinal))
        {
            return exception.Message;
        }

        if (exception is InvalidOperationException { Message: { } message } &&
            (message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
             message.Contains("authentication", StringComparison.OrdinalIgnoreCase) ||
             message.Contains("scene", StringComparison.OrdinalIgnoreCase) ||
             message.Contains("source", StringComparison.OrdinalIgnoreCase)))
        {
            return message;
        }

        if (exception is TimeoutException)
        {
            return exception.Message;
        }

        var close = FindCloseStatus(exception);
        if (close == AuthenticationFailedCloseCode)
        {
            return "OBS authentication failed. Check the WebSocket password in Settings.";
        }

        return $"OBS not reachable at {url}. Is OBS open, and is the WebSocket server enabled under Tools > WebSocket Server Settings?";
    }

    private static int? FindCloseStatus(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is WebSocketException ws && ws.WebSocketErrorCode == WebSocketError.ConnectionClosedPrematurely)
            {
                return null;
            }

            var text = current.Message;
            if (text.Contains(AuthenticationFailedCloseCode.ToString(), StringComparison.Ordinal))
            {
                return AuthenticationFailedCloseCode;
            }
        }

        return null;
    }
}
