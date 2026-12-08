using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace CueScript.Tests;

public class McpHttpTests
{
    private const string Token = "mcp-test-token-9f3a";

    private readonly McpHttpProcessor _open;
    private readonly McpHttpProcessor _locked;

    public McpHttpTests()
    {
        var server = new McpServer(new McpToolRegistry());
        _open = new McpHttpProcessor(server);
        _locked = new McpHttpProcessor(server, () => Token);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("http://127.0.0.1:8765", true)]
    [InlineData("http://localhost:3000", true)]
    [InlineData("http://[::1]:9", true)]
    [InlineData("https://evil.example", false)]
    [InlineData("null", false)]
    [InlineData("http://127.0.0.1.evil.example", false)]
    [InlineData("file://localhost/tmp", false)]
    public void Origin_allows_only_localhost(string? origin, bool allowed)
    {
        Assert.Equal(allowed, McpOrigin.IsAllowed(origin));
    }

    [Theory]
    [InlineData("127.0.0.1:8765", true)]
    [InlineData("localhost", true)]
    [InlineData("[::1]:8765", true)]
    [InlineData("evil.example", false)]
    [InlineData("evil.example:8765", false)]
    public void Host_header_must_be_loopback(string host, bool allowed)
    {
        Assert.Equal(allowed, McpOrigin.IsAllowedHost(host));
    }

    [Fact]
    public async Task Forbidden_origin_is_rejected_before_the_method_runs()
    {
        var response = await _open.ProcessAsync(new McpHttpRequest
        {
            Origin = "https://evil.example",
            Body = """{"jsonrpc":"2.0","id":1,"method":"ping"}"""
        });
        Assert.Equal(403, response.StatusCode);
        Assert.Contains("Forbidden origin", response.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_is_method_not_allowed()
    {
        var response = await _open.ProcessAsync(new McpHttpRequest { Method = "GET" });
        Assert.Equal(405, response.StatusCode);
        Assert.Equal("POST", response.Headers!["Allow"]);
    }

    [Fact]
    public async Task Missing_token_and_wrong_token_are_unauthorized_and_the_body_does_not_echo_it()
    {
        var missing = await _locked.ProcessAsync(Post("""{"jsonrpc":"2.0","id":3,"method":"ping"}"""));
        Assert.Equal(401, missing.StatusCode);
        Assert.Equal("Bearer", missing.Headers!["WWW-Authenticate"]);
        Assert.DoesNotContain(Token, missing.Body, StringComparison.Ordinal);

        var wrong = await _locked.ProcessAsync(Post(
            """{"jsonrpc":"2.0","id":3,"method":"ping"}""",
            "Bearer not-the-token"));
        Assert.Equal(401, wrong.StatusCode);
        Assert.DoesNotContain(Token, wrong.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("not-the-token", wrong.Body, StringComparison.Ordinal);

        var basic = await _locked.ProcessAsync(Post(
            """{"jsonrpc":"2.0","id":3,"method":"ping"}""",
            "Basic " + Token));
        Assert.Equal(401, basic.StatusCode);
    }

    [Fact]
    public async Task Matching_bearer_token_is_accepted_and_an_unset_token_does_not_require_one()
    {
        var locked = await _locked.ProcessAsync(Post(
            """{"jsonrpc":"2.0","id":3,"method":"ping"}""",
            "Bearer " + Token));
        Assert.Equal(200, locked.StatusCode);
        Assert.Contains("\"result\":{}", locked.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, locked.Body, StringComparison.Ordinal);

        var open = await _open.ProcessAsync(Post("""{"jsonrpc":"2.0","id":3,"method":"ping"}"""));
        Assert.Equal(200, open.StatusCode);
    }

    [Fact]
    public async Task Notification_post_returns_202_with_no_body()
    {
        var response = await _open.ProcessAsync(Post("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));
        Assert.Equal(202, response.StatusCode);
        Assert.True(string.IsNullOrEmpty(response.Body));
    }

    [Fact]
    public async Task Non_json_content_type_is_rejected()
    {
        var response = await _open.ProcessAsync(new McpHttpRequest
        {
            ContentType = "text/plain",
            Body = """{"jsonrpc":"2.0","id":1,"method":"ping"}"""
        });
        Assert.Equal(415, response.StatusCode);
    }

    [Fact]
    public async Task Loopback_listener_serves_post_and_rejects_get_and_a_bad_origin()
    {
        var server = new McpServer(new McpToolRegistry());
        using var host = McpLoopbackHost.StartOnFreePort(server, Token);
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        using var ping = new HttpRequestMessage(HttpMethod.Post, host.Url)
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"ping"}""", Encoding.UTF8, "application/json")
        };
        ping.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        using var pingResponse = await client.SendAsync(ping);
        var pingBody = await pingResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, pingResponse.StatusCode);
        Assert.Contains("\"result\":{}", pingBody, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, pingBody, StringComparison.Ordinal);

        using var getResponse = await client.GetAsync(host.Url);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, getResponse.StatusCode);

        using var evil = new HttpRequestMessage(HttpMethod.Post, host.Url)
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"ping"}""", Encoding.UTF8, "application/json")
        };
        evil.Headers.TryAddWithoutValidation("Origin", "https://evil.example");
        evil.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        using var evilResponse = await client.SendAsync(evil);
        Assert.Equal(HttpStatusCode.Forbidden, evilResponse.StatusCode);

        using var other = await client.GetAsync("http://127.0.0.1:" + host.Port + "/");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    private static McpHttpRequest Post(string body, string? authorization = null) => new()
    {
        Body = body,
        ContentType = "application/json",
        Authorization = authorization
    };
}
