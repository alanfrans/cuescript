namespace CueScript.App;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--render-screens")
        {
            ScreenshotHarness.Run(args[1]);
            return;
        }

        BulletinView.SetIe11Emulation();
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
