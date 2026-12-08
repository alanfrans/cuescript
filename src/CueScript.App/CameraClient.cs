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
        CancellationToken cancellationToken)
    {
        var requests = CameraProtocol.BuildRequests(step, cameras);
        foreach (var request in requests)
        {
            await SendAsync(request, log, cancellationToken).ConfigureAwait(false);
            if (request.WaitAfterSeconds > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(request.WaitAfterSeconds), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task SendAsync(CameraHttpRequest request, Action<string> log, CancellationToken cancellationToken)
    {
        using var handler = new HttpClientHandler();
        if (request.UseDigest && !string.IsNullOrEmpty(request.User))
        {
            var cache = new CredentialCache();
            var uri = new Uri(request.Url);
            cache.Add(new Uri(uri.GetLeftPart(UriPartial.Authority)), "Digest", new NetworkCredential(request.User, request.Password ?? string.Empty));
            handler.Credentials = cache;
        }

        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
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
