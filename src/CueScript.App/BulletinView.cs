using Microsoft.Win32;

namespace CueScript.App;

/// <summary>
/// Optional web page tab. Uses the built-in WinForms WebBrowser (Internet Explorer engine)
/// with IE11 emulation set for this exe under HKCU. WebView2 is not used because
/// it needs WebView2Loader.dll shipped with the app (or an undocumented runtime export).
/// When no URL is configured the tab shows an empty state.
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
    private readonly Label _empty = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        Text = "No web page configured.\r\n\r\nSet a URL in Settings to show a page here.\r\nImport page on the cue list reads that URL into cues."
    };
    private string _url = string.Empty;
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

        Controls.Add(_empty);
        Controls.Add(_browser);
        Controls.Add(_note);
        Controls.Add(bar);
        ShowEmpty();
    }

    public void SetUrl(string? url)
    {
        url ??= string.Empty;
        if (!string.Equals(_url, url, StringComparison.OrdinalIgnoreCase))
        {
            _url = url;
            _loadedOnce = false;
        }

        if (string.IsNullOrWhiteSpace(_url))
        {
            ShowEmpty();
        }
    }

    public void LoadPage(bool force)
    {
        if (string.IsNullOrWhiteSpace(_url))
        {
            ShowEmpty();
            return;
        }

        if (_loadedOnce && !force)
        {
            return;
        }

        _loadedOnce = true;
        _empty.Visible = false;
        _browser.Visible = true;
        _browser.BringToFront();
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

    private void ShowEmpty()
    {
        _browser.Visible = false;
        _empty.Visible = true;
        _empty.BringToFront();
        _urlLabel.Text = "No web page URL";
        _note.Text = "The web page tab is optional.";
    }

    private void OpenInBrowser()
    {
        if (string.IsNullOrWhiteSpace(_url))
        {
            _note.Text = "No web page URL is set.";
            return;
        }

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
        _empty.ForeColor = theme.MutedText;
        _empty.BackColor = theme.Background;
        _note.BackColor = theme.Surface;
        _note.ForeColor = theme.MutedText;
    }

    /// <summary>Asks the IE engine to use IE11 standards mode for this exe (HKCU only).</summary>
    public static void SetIe11Emulation()
    {
        try
        {
            var exe = Path.GetFileName(Environment.ProcessPath ?? "CueScript.exe");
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
