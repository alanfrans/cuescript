namespace CueScript.Tests;

public class McpStdioTests
{
    private const string Token = "stdio-secret-token-77";

    [Fact]
    public async Task Bridge_forwards_a_request_and_does_not_write_the_token_to_stdout()
    {
        string? seenToken = null;
        var output = new StringWriter();
        var input = new StringReader("""{"jsonrpc":"2.0","id":8,"method":"ping"}""" + "\n");
        var code = await McpStdioBridge.RunAsync(
            input,
            output,
            () => new McpClientEndpoint
            {
                Url = new Uri("http://127.0.0.1:9/mcp"),
                BearerToken = Token,
                Enabled = true
            },
            (url, token, body, _) =>
            {
                seenToken = token;
                Assert.Contains("\"method\":\"ping\"", body, StringComparison.Ordinal);
                Assert.Equal("http://127.0.0.1:9/mcp", url.ToString());
                return Task.FromResult(new McpForwardResponse(200, """{"jsonrpc":"2.0","id":8,"result":{}}"""));
            });

        Assert.Equal(0, code);
        Assert.Equal(Token, seenToken);
        var text = output.ToString();
        Assert.Contains("\"id\":8", text, StringComparison.Ordinal);
        Assert.Contains("\"result\":{}", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, text, StringComparison.Ordinal);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bridge_returns_a_clear_error_when_the_app_is_not_running()
    {
        var output = new StringWriter();
        var input = new StringReader("""{"jsonrpc":"2.0","id":4,"method":"tools/list"}""" + "\n");
        await McpStdioBridge.RunAsync(
            input,
            output,
            () => new McpClientEndpoint
            {
                Url = new Uri("http://127.0.0.1:9/mcp"),
                BearerToken = Token,
                Enabled = false
            },
            (_, _, _, _) => throw new HttpRequestException("Connection refused"));

        var text = output.ToString();
        Assert.Contains("\"id\":4", text, StringComparison.Ordinal);
        Assert.Contains("not running", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("MCP server is off", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bridge_accepts_a_pretty_printed_message_split_across_lines()
    {
        var output = new StringWriter();
        var input = new StringReader("{\n  \"jsonrpc\": \"2.0\",\n  \"id\": 5,\n  \"method\": \"ping\"\n}\n");
        string? forwarded = null;
        await McpStdioBridge.RunAsync(
            input,
            output,
            () => new McpClientEndpoint { Url = new Uri("http://127.0.0.1:9/mcp"), Enabled = true },
            (_, _, body, _) =>
            {
                forwarded = body;
                return Task.FromResult(new McpForwardResponse(200, """{"jsonrpc":"2.0","id":5,"result":{}}"""));
            });

        Assert.Contains("\"method\": \"ping\"", forwarded, StringComparison.Ordinal);
        Assert.Contains("\"id\":5", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bridge_writes_nothing_for_a_notification()
    {
        var output = new StringWriter();
        var input = new StringReader("""{"jsonrpc":"2.0","method":"notifications/initialized"}""" + "\n");
        await McpStdioBridge.RunAsync(
            input,
            output,
            () => new McpClientEndpoint { Url = new Uri("http://127.0.0.1:9/mcp"), Enabled = true },
            (_, _, _, _) => Task.FromResult(new McpForwardResponse(202, "")));
        Assert.Equal(string.Empty, output.ToString());
    }

    [Fact]
    public async Task Bridge_reaches_a_live_loopback_server_and_sends_the_bearer_token()
    {
        var server = new McpServer(new McpToolRegistry());
        using var host = McpLoopbackHost.StartOnFreePort(server, Token);
        var output = new StringWriter();
        var input = new StringReader("""{"jsonrpc":"2.0","id":1,"method":"ping"}""" + "\n");
        var code = await McpStdioBridge.RunAsync(
            input,
            output,
            () => new McpClientEndpoint
            {
                Url = new Uri(host.Url),
                BearerToken = Token,
                Enabled = true
            });

        Assert.Equal(0, code);
        var text = output.ToString();
        Assert.Contains("\"result\":{}", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Endpoint_from_config_reads_port_and_token()
    {
        var root = Path.Combine(Path.GetTempPath(), "cuescript-mcp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "config.json"), """
                { "mcpEnabled": true, "mcpPort": 9123, "mcpToken": "from-config" }
                """);
            var endpoint = McpStdioBridge.EndpointFromConfig(root);
            Assert.True(endpoint.Enabled);
            Assert.Equal("http://127.0.0.1:9123/mcp", endpoint.Url.ToString());
            Assert.Equal("from-config", endpoint.BearerToken);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
