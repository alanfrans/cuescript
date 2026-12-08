namespace CueScript;

public interface IBulletinClient
{
    Task<BulletinDocument> FetchAsync(string url, CancellationToken cancellationToken = default);
}

/// <summary>
/// Downloads a web page and parses it with the optional HTML importer.
/// </summary>
public sealed class BulletinClient : IBulletinClient, IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public BulletinClient()
        : this(CreateDefaultClient(), ownsClient: true)
    {
    }

    public BulletinClient(HttpClient http)
        : this(http, ownsClient: false)
    {
    }

    private BulletinClient(HttpClient http, bool ownsClient)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _ownsClient = ownsClient;
    }

    public async Task<BulletinDocument> FetchAsync(string url, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        var html = await _http.GetStringAsync(new Uri(url, UriKind.Absolute), cancellationToken)
            .ConfigureAwait(false);
        return BulletinParser.ParseHtml(html, url);
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _http.Dispose();
        }
    }

    private static HttpClient CreateDefaultClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CueScript/2.0");
        return client;
    }
}
