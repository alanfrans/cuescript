using System.Net;
using System.Net.Http;
using CueScript;

namespace CueScript.App;

internal static class CameraClient
{
    public static async Task ExecuteAsync(
        ActionStep step,
        IReadOnlyList<CameraDevice> cameras,
        Action<string> log,
        CancellationToken cancellationToken,
        TimeSpan? httpTimeout = null,
        CameraProfileCatalog? profiles = null)
    {
        var requests = CameraProtocol.BuildRequests(step, cameras, profiles);
        await SendAll(requests, log, cancellationToken, httpTimeout).ConfigureAwait(false);
    }

    public static async Task ExecuteProfileActionAsync(
        string actionKey,
        ActionStep step,
        CameraDevice camera,
        CameraProfile profile,
        Action<string> log,
        CancellationToken cancellationToken,
        TimeSpan? httpTimeout = null)
    {
        var requests = CameraTemplateEngine.BuildNamed(actionKey, step, camera, profile);
        await SendAll(requests, log, cancellationToken, httpTimeout).ConfigureAwait(false);
    }

    private static async Task SendAll(
        IReadOnlyList<CameraHttpRequest> requests,
        Action<string> log,
        CancellationToken cancellationToken,
        TimeSpan? httpTimeout)
    {
        foreach (var request in requests)
        {
            if (request.IsVisca)
            {
                var timeout = httpTimeout is { } limit && limit > TimeSpan.Zero
                    ? limit
                    : TimeSpan.FromSeconds(TimeoutSettings.DefaultCameraHttpSeconds);
                log("Camera " + request.CameraName + ": VISCA " + request.Transport + " " + request.Ip + ":" + request.Port);
                await ViscaClient.SendAsync(request, timeout, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await SendAsync(request, log, cancellationToken, httpTimeout).ConfigureAwait(false);
            }
            if (request.WaitAfterSeconds > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(request.WaitAfterSeconds), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task SendAsync(
        CameraHttpRequest request,
        Action<string> log,
        CancellationToken cancellationToken,
        TimeSpan? httpTimeout)
    {
        using var handler = new HttpClientHandler();
        if (request.UseDigest && !string.IsNullOrEmpty(request.User))
        {
            var cache = new CredentialCache();
            var uri = new Uri(request.Url);
            cache.Add(new Uri(uri.GetLeftPart(UriPartial.Authority)), "Digest", new NetworkCredential(request.User, request.Password ?? string.Empty));
            handler.Credentials = cache;
        }

        var timeout = httpTimeout is { } limit && limit > TimeSpan.Zero
            ? limit
            : TimeSpan.FromSeconds(TimeoutSettings.DefaultCameraHttpSeconds);
        using var client = new HttpClient(handler) { Timeout = timeout };
        log("Camera " + request.CameraName + ": " + request.Method + " " + request.Url);
        using var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Url);
        if (request.Method == "POST")
        {
            message.Content = new ByteArrayContent(Array.Empty<byte>());
        }

        using var response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("Camera " + request.CameraName + " returned HTTP " + (int)response.StatusCode + ".");
        }
    }
}
