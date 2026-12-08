using Microsoft.Win32;

namespace ObsScript.App;

/// <summary>
/// Bulletin tab. Uses the built-in WinForms WebBrowser (Internet Explorer engine)
/// with IE11 emulation set for this exe under HKCU. WebView2 is not used because
/// it needs WebView2Loader.dll shipped with the app (or an undocumented runtime export).
/// </summary>
internal sealed class BulletinView : Panel
{
    private readonly WebBrowser _browser = new()
    {
        Dock = DockStyle.Fill,
        ScriptErrorsSuppressed = true,
        AllowWebBrowserDrop = false,
        IsWebBrowserContextMenuEnabled = true
    };

    private readonly Label _urlLabel = new()
    {
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft
    };

    private readonly Label _note = new()
    {
        Dock = DockStyle.Bottom,
        Height = 24,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(12, 0, 0, 0)
    };

    private readonly Panel _bar;
    private string _url = AppConfig.DefaultBulletinUrl;
    private bool _loadedOnce;

    public BulletinView()
    {
        Dock = DockStyle.Fill;
        var bar = new Panel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(14, 10, 14, 6) };
        _bar = bar;
        var reload = new FlatButton { Text = "Reload", Size = new Size(96, 34), Margin = new Padding(6, 0, 0, 0) };
        reload.Click += (_, _) => LoadPage(force: true);
        var open = new FlatButton { Text = "Open in browser", Size = new Size(150, 34), Margin = new Padding(6, 0, 0, 0), Accent = true };
        open.Click += (_, _) => OpenInBrowser();
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            WrapContents = false
        };
        buttons.Controls.Add(open);
        buttons.Controls.Add(reload);
        bar.Controls.Add(_urlLabel);
        bar.Controls.Add(buttons);

        _browser.DocumentCompleted += (_, _) =>
            _note.Text = "Shown with the built-in Internet Explorer engine. If the page looks plain or a section will not fold, use Open in browser.";
        _browser.Navigated += (_, e) => _urlLabel.Text = e.Url?.ToString() ?? _url;

        Controls.Add(_browser);
        Controls.Add(_note);
        Controls.Add(bar);
    }

    public void SetUrl(string url)
    {
        if (!string.Equals(_url, url, StringComparison.OrdinalIgnoreCase))
        {
            _url = url;
            _loadedOnce = false;
        }
    }

    public void LoadPage(bool force)
    {
        if (_loadedOnce && !force)
        {
            return;
        }

        _loadedOnce = true;
        _urlLabel.Text = _url;
        try
        {
            _browser.Navigate(_url);
        }
        catch (Exception ex)
        {
            _note.Text = "Could not show the page: " + ex.Message + "  Use Open in browser.";
        }
    }

    private void OpenInBrowser()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _note.Text = "Could not open the browser: " + ex.Message;
        }
    }

    public void ApplyTheme()
    {
        var theme = Theme.Current;
        BackColor = theme.Background;
        _bar.BackColor = theme.Background;
        _urlLabel.ForeColor = theme.MutedText;
        _note.BackColor = theme.Surface;
        _note.ForeColor = theme.MutedText;
    }

    /// <summary>Asks the IE engine to use IE11 standards mode for this exe (HKCU only).</summary>
    public static void SetIe11Emulation()
    {
        try
        {
            var exe = Path.GetFileName(Environment.ProcessPath ?? "ObsScript.exe");
            using var key = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION", writable: true);
            key?.SetValue(exe, 11001, RegistryValueKind.DWord);
        }
        catch
        {
            // Not fatal: the page still loads in the default IE mode.
        }
    }
}
