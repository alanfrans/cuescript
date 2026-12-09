using System.Drawing.Imaging;
using CueScript;

namespace CueScript.App;

internal sealed partial class MainForm
{
    /// <summary>Set by <c>--render-screens</c>: do not save window placement, and load the sample cue list.</summary>
    internal static bool DemoMode { get; set; }

    internal void LoadDemoCues()
    {
        var sample = Path.Combine(_applicationDirectory, "cue-list.json");
        if (!File.Exists(sample))
        {
            sample = Path.Combine(_applicationDirectory, "cues.txt");
        }

        ApplyCueList(CueListParser.Parse(File.ReadAllText(sample), sample));
    }

    internal void DemoSelect(int index, bool alt)
    {
        if (index >= 0 && index < _session.Lines.Count)
        {
            _session.Select(index, alt ? LineOption.Alt : LineOption.Main, DateTime.UtcNow.AddSeconds(-1.2));
            _lineList.SelectedIndex = index;
            _lineList.TopIndex = Math.Max(0, index - 2);
            _lineList.Invalidate();
        }
    }

    internal int DemoLineCount => _session.Lines.Count;

    internal void DemoMarkVisited(int count)
    {
        for (var i = 0; i < count && i < _session.Lines.Count; i++)
        {
            _session.Select(i, LineOption.Main, DateTime.UtcNow.AddSeconds(-30));
            _session.Tick(DateTime.UtcNow);
        }
    }

    internal void DemoSetTheme(Theme theme)
    {
        Theme.Current = theme;
        ApplyThemeToMain();
    }

    internal void DemoShowPage(NavPage page) => ShowPage(page);

    internal AppConfig DemoConfig => _config;

    internal ObsClient DemoObs => _obs;
}

/// <summary>
/// Tiny render harness: <c>CueScript.exe --render-screens &lt;folder&gt;</c> opens the main window, Settings
/// and the Web page tab with sample data and saves PNGs of each (screen capture of the form bounds).
/// </summary>
internal static class ScreenshotHarness
{
    public static void Run(string folder)
    {
        Directory.CreateDirectory(folder);
        MainForm.DemoMode = true;
        ApplicationConfiguration.Initialize();
        var form = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
        form.Show();
        Pump(1500);
        form.DemoMarkVisited(3);
        form.DemoSelect(Math.Min(5, form.DemoLineCount - 1), alt: false);
        Pump(500);
        Capture(form, Path.Combine(folder, "01-service-dark.png"));

        form.DemoShowPage(NavPage.WebPage);
        Pump(2500);
        Capture(form, Path.Combine(folder, "03-bulletin-dark.png"));
        form.DemoShowPage(NavPage.Service);
        Pump(300);

        using (var settings = new SettingsForm(form.DemoConfig, form.DemoObs)
               { StartPosition = FormStartPosition.Manual, Location = new Point(30, 30) })
        {
            settings.Show();
            Pump(1200);
            Capture(settings, Path.Combine(folder, "02-settings-dark.png"));
            settings.Close();
        }

        using (var maker = new ScriptMakerForm(form.DemoConfig.Cameras, "", _ => Task.CompletedTask)
               { StartPosition = FormStartPosition.Manual, Location = new Point(30, 30) })
        {
            maker.Show();
            Pump(1000);
            Capture(maker, Path.Combine(folder, "05-script-maker-dark.png"));
            maker.Close();
        }


        using (var devices = new DevicesForm(form.DemoConfig.Cameras, "")
               { StartPosition = FormStartPosition.Manual, Location = new Point(30, 30) })
        {
            devices.Show();
            Pump(1000);
            Capture(devices, Path.Combine(folder, "06-cameras-dark.png"));
            devices.Close();
        }

        using (var step = new StepEditForm(
                   new ActionStep { Type = ActionStepType.Camera, CameraName = "Side", CameraAction = CameraAction.PanTilt, Direction = PanTiltDirection.Left, PanSpeed = 2, TiltSpeed = 2, Seconds = 35 },
                   [], [], () => form.DemoConfig.Cameras)
               { StartPosition = FormStartPosition.Manual, Location = new Point(30, 30) })
        {
            step.Show();
            Pump(1000);
            Capture(step, Path.Combine(folder, "07-step-editor-camera-dark.png"));
            step.Close();
        }

        using (var source = new StreamDeckImportSourceForm { StartPosition = FormStartPosition.Manual, Location = new Point(30, 30) })
        {
            source.Show();
            Pump(800);
            Capture(source, Path.Combine(folder, "08-streamdeck-source-dark.png"));
            source.Close();
        }

        form.Close();

        var light = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
        light.Show();
        Pump(1500);
        light.DemoSetTheme(Theme.Light);
        light.DemoMarkVisited(3);
        light.DemoSelect(Math.Min(5, light.DemoLineCount - 1), alt: false);
        Pump(500);
        Capture(light, Path.Combine(folder, "04-service-light.png"));
        light.Close();
    }

    private static void Pump(int milliseconds)
    {
        var end = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < end)
        {
            Application.DoEvents();
            Thread.Sleep(15);
        }
    }

    private static void Capture(Form form, string path)
    {
        using var bitmap = new Bitmap(form.Width, form.Height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.CopyFromScreen(form.Location, Point.Empty, form.Size);
        }

        bitmap.Save(path, ImageFormat.Png);
    }
}
