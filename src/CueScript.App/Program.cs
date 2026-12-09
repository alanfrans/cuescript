using System.Text;
using CueScript;

namespace CueScript.App;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--mcp-stdio", StringComparison.OrdinalIgnoreCase))
        {
            return RunMcpStdio();
        }

        if (args.Length >= 2 && args[0] == "--render-screens")
        {
            ScreenshotHarness.Run(args[1]);
            return 0;
        }

        BulletinView.SetIe11Emulation();
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }

    /// <summary>
    /// A WinExe has no console. Clients such as Claude Desktop redirect stdin and stdout,
    /// and those handles are available from OpenStandardInput and OpenStandardOutput
    /// without AllocConsole. Only JSON-RPC response lines are written to stdout.
    /// </summary>
    static int RunMcpStdio()
    {
        try
        {
            var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            using var input = new StreamReader(Console.OpenStandardInput(), utf8);
            using var output = new StreamWriter(Console.OpenStandardOutput(), utf8)
            {
                AutoFlush = true,
                NewLine = "\n"
            };
            var config = AppConfig.LoadOrDefault(AppContext.BaseDirectory);
            return McpStdioBridge.RunAsync(
                input,
                output,
                () => McpStdioBridge.EndpointFromConfig(AppContext.BaseDirectory),
                httpTimeout: TimeSpan.FromSeconds(config.Timeouts.McpHttpSeconds)).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            try
            {
                Console.Error.WriteLine("CueScript MCP stdio bridge failed: " + ex.Message);
            }
            catch (IOException)
            {
                // Stderr is closed when the parent did not redirect it.
            }

            return 1;
        }
    }
}
