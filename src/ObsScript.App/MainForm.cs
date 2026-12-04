using ObsScript;

namespace ObsScript.App;

internal sealed class MainForm : Form
{
    private static readonly Color CurrentColor = Color.FromArgb(186, 232, 186);
    private static readonly Color VisitedColor = Color.FromArgb(220, 220, 220);
    private static readonly Color IdleColor = Color.White;
    private static readonly Color CurrentText = Color.FromArgb(20, 50, 20);
    private static readonly Color IdleText = Color.FromArgb(30, 30, 30);

    private readonly ServiceSession _session = new();
    private readonly PowerShellScriptRunner _runner = new();
    private readonly System.Windows.Forms.Timer _tickTimer;
    private readonly string _applicationDirectory;

    private AppConfig _config = AppConfig.CreateDefault();
    private BulletinDocument? _bulletin;
    private bool _syncingSelection;

    private readonly Label _titleLabel;
    private readonly Label _sourceLabel;
    private readonly NumericUpDown _delayBox;
    private readonly ListBox _lineList;
    private readonly TextBox _logBox;
    private readonly StatusStrip _status;
    private readonly ToolStripStatusLabel _statusLabel;

    public MainForm()
    {
        _applicationDirectory = AppContext.BaseDirectory;

        Text = "obsscript";
        Width = 980;
        Height = 760;
        MinimumSize = new Size(720, 520);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 11F);
        KeyPreview = true;
        BackColor = Color.FromArgb(243, 241, 236);

        _titleLabel = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = Color.FromArgb(31, 63, 96),
            Text = "Order of Service",
            TextAlign = ContentAlignment.MiddleLeft
        };

        _sourceLabel = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(91, 100, 117),
            Text = "Not loaded yet",
            TextAlign = ContentAlignment.MiddleLeft
        };

        var delayCaption = new Label
        {
            AutoSize = true,
            Text = "Delay (seconds):",
            TextAlign = ContentAlignment.MiddleRight,
            Anchor = AnchorStyles.Right
        };

        _delayBox = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 600,
            DecimalPlaces = 0,
            Width = 70,
            Value = AppConfig.DefaultDelaySeconds,
            Anchor = AnchorStyles.Left
        };
        _delayBox.ValueChanged += (_, _) =>
        {
            _config.DelaySeconds = (int)_delayBox.Value;
            _session.Delay = _config.Delay;
        };

        var reloadButton = NewButton("Reload", (_, _) => _ = ReloadAsync());
        var settingsButton = NewButton("Settings", (_, _) => OpenSettings());
        var loadFileButton = NewButton("Load file", (_, _) => LoadFromFile());
        var pasteButton = NewButton("Paste text", (_, _) => PasteText());

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 6,
            RowCount = 2,
            Padding = new Padding(12, 10, 12, 4),
            AutoSize = false
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(_titleLabel, 0, 0);
        header.Controls.Add(delayCaption, 1, 0);
        header.Controls.Add(_delayBox, 2, 0);
        header.Controls.Add(reloadButton, 3, 0);
        header.Controls.Add(settingsButton, 4, 0);
        var extraButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(0)
        };
        extraButtons.Controls.Add(loadFileButton);
        extraButtons.Controls.Add(pasteButton);
        header.Controls.Add(extraButtons, 5, 0);
        header.Controls.Add(_sourceLabel, 0, 1);
        header.SetColumnSpan(_sourceLabel, 6);

        _lineList = new ListBox
        {
            Dock = DockStyle.Fill,
            DrawMode = DrawMode.OwnerDrawFixed,
            IntegralHeight = false,
            Font = new Font("Segoe UI", 14F),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White
        };
        _lineList.ItemHeight = 40;
        _lineList.DrawItem += LineListOnDrawItem;
        _lineList.SelectedIndexChanged += LineListOnSelectedIndexChanged;
        _lineList.KeyDown += LineListOnKeyDown;

        _logBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 9.5F),
            BackColor = Color.FromArgb(250, 249, 246)
        };

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            BackColor = Color.FromArgb(230, 226, 217),
            SplitterWidth = 8
        };

        var listHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 4) };
        listHost.Controls.Add(_lineList);
        var logHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 8) };
        var logLabel = new Label
        {
            Text = "Script log",
            Dock = DockStyle.Top,
            Height = 22,
            ForeColor = Color.FromArgb(91, 100, 117)
        };
        logHost.Controls.Add(_logBox);
        logHost.Controls.Add(logLabel);

        split.Panel1.Controls.Add(listHost);
        split.Panel2.Controls.Add(logHost);

        _statusLabel = new ToolStripStatusLabel
        {
            Spring = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "Ready"
        };
        _status = new StatusStrip { SizingGrip = false };
        _status.Items.Add(_statusLabel);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 3,
            ColumnCount = 1
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(header, 0, 0);
        root.Controls.Add(split, 0, 1);
        root.Controls.Add(_status, 0, 2);
        Controls.Add(root);

        _tickTimer = new System.Windows.Forms.Timer { Interval = 100 };
        _tickTimer.Tick += (_, _) => OnTick();

        Load += async (_, _) =>
        {
            split.SplitterDistance = Math.Max(360, (int)(ClientSize.Height * 0.68));
            LoadConfig();
            _tickTimer.Start();
            await ReloadAsync();
        };

        FormClosed += (_, _) => _tickTimer.Stop();
        KeyDown += MainFormOnKeyDown;
    }

    private static Button NewButton(string text, EventHandler onClick)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 4, 10, 4),
            Margin = new Padding(4, 2, 0, 2),
            UseVisualStyleBackColor = true
        };
        button.Click += onClick;
        return button;
    }

    private void LoadConfig()
    {
        _config = AppConfig.LoadOrDefault(_applicationDirectory);
        _delayBox.Value = Math.Clamp(_config.DelaySeconds, (int)_delayBox.Minimum, (int)_delayBox.Maximum);
        _session.Delay = _config.Delay;
        Log($"Config loaded from {_config.LoadedFromPath ?? "built-in defaults"}.");
    }

    private void SaveConfig()
    {
        try
        {
            var path = _config.SavePreferred(_applicationDirectory);
            Log("Saved settings to " + path);
        }
        catch (Exception ex)
        {
            Log("Could not save settings: " + ex.Message);
            MessageBox.Show(this, "Could not save settings: " + ex.Message, "obsscript",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task ReloadAsync()
    {
        var url = string.IsNullOrWhiteSpace(_config.BulletinUrl)
            ? AppConfig.DefaultBulletinUrl
            : _config.BulletinUrl.Trim();

        SetStatus("Loading " + url + "…");
        try
        {
            using var client = new BulletinClient();
            var bulletin = await client.FetchAsync(url);
            ApplyBulletin(bulletin);
            Log($"Loaded {bulletin.Lines.Count} items from {url}.");
        }
        catch (Exception ex)
        {
            Log("Could not load bulletin from " + url + ": " + ex.Message);
            SetStatus("Bulletin fetch failed. Use Load file or Paste text, or retry Reload.");
            MessageBox.Show(
                this,
                "Could not load the bulletin from " + url + ".\n\n" +
                ex.Message + "\n\nYou can still use Load file or Paste text to work offline.",
                "obsscript",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void ApplyBulletin(BulletinDocument bulletin)
    {
        _bulletin = bulletin;
        _session.LoadLines(bulletin.Lines, _config.Triggers);
        _titleLabel.Text = string.IsNullOrWhiteSpace(bulletin.DateLabel)
            ? bulletin.Title
            : bulletin.Title;
        _sourceLabel.Text = $"{bulletin.Lines.Count} items · {bulletin.Source}";
        RefreshLineList();
        SetStatus("Loaded. Click a line or use the arrow keys. Scripts run after the delay.");
    }

    private void LoadFromFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Load order of service",
            Filter = "Bulletin or text (*.html;*.htm;*.txt)|*.html;*.htm;*.txt|All files (*.*)|*.*",
            CheckFileExists = true
        };

        var sample = Path.Combine(_applicationDirectory, "order-of-service.txt");
        if (File.Exists(sample))
        {
            dialog.InitialDirectory = _applicationDirectory;
            dialog.FileName = sample;
        }

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var text = File.ReadAllText(dialog.FileName);
            ApplyBulletin(BulletinParser.Parse(text, dialog.FileName));
            Log("Loaded from file: " + dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "obsscript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void PasteText()
    {
        using var dialog = new PasteForm();
        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.PastedText))
        {
            return;
        }

        try
        {
            ApplyBulletin(BulletinParser.Parse(dialog.PastedText, "pasted text"));
            Log("Loaded pasted text.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "obsscript", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenSettings()
    {
        using var dialog = new SettingsForm(_config);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _config = dialog.Result;
        _delayBox.Value = Math.Clamp(_config.DelaySeconds, (int)_delayBox.Minimum, (int)_delayBox.Maximum);
        _session.Delay = _config.Delay;
        _session.ApplyTriggers(_config.Triggers);
        SaveConfig();
        RefreshLineList();
    }

    private void RefreshLineList()
    {
        _syncingSelection = true;
        try
        {
            _lineList.BeginUpdate();
            _lineList.Items.Clear();
            foreach (var line in _session.Lines)
            {
                _lineList.Items.Add(line);
            }

            _lineList.SelectedIndex = _session.CurrentIndex ?? -1;
        }
        finally
        {
            _lineList.EndUpdate();
            _syncingSelection = false;
            _lineList.Invalidate();
        }
    }

    private void LineListOnSelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_syncingSelection)
        {
            return;
        }

        var index = _lineList.SelectedIndex;
        if (index < 0)
        {
            return;
        }

        _session.Select(index, DateTime.UtcNow);
        _lineList.Invalidate();
        UpdateCurrentStatus();
    }

    private void MainFormOnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Up or Keys.Down)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            MoveHighlight(e.KeyCode == Keys.Down ? 1 : -1);
        }
    }

    private void LineListOnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Up or Keys.Down)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            MoveHighlight(e.KeyCode == Keys.Down ? 1 : -1);
        }
    }

    private void MoveHighlight(int delta)
    {
        if (!_session.MoveBy(delta, DateTime.UtcNow))
        {
            return;
        }

        _syncingSelection = true;
        try
        {
            _lineList.SelectedIndex = _session.CurrentIndex ?? -1;
        }
        finally
        {
            _syncingSelection = false;
        }

        if (_session.CurrentIndex is int index)
        {
            _lineList.TopIndex = Math.Max(0, index - 3);
        }

        _lineList.Invalidate();
        UpdateCurrentStatus();
    }

    private void OnTick()
    {
        var now = DateTime.UtcNow;
        if (_session.Tick(now))
        {
            _lineList.Invalidate();
            var line = _session.CurrentLine;
            if (line is not null)
            {
                if (line.HasScript)
                {
                    SetStatus($"Running script for: {line.Text}");
                    var configDir = Path.GetDirectoryName(_config.LoadedFromPath) ?? _applicationDirectory;
                    _ = _runner.RunAsync(line, _applicationDirectory, configDir, message =>
                    {
                        if (IsHandleCreated && !IsDisposed)
                        {
                            BeginInvoke(() => Log(message));
                        }
                    });
                }
                else
                {
                    SetStatus("Committed (no script): " + line.Text);
                    Log("No script for this line; marked visited.");
                }
            }
        }
        else if (_session.IsPendingCommit && _session.CurrentLine is ServiceLine pending)
        {
            var remaining = _session.RemainingDelay(now);
            var seconds = Math.Ceiling(remaining.TotalSeconds);
            SetStatus(seconds <= 0
                ? "Committing…"
                : $"Holding “{TrimForStatus(pending.Text)}” — script in {seconds:0}s");
            _lineList.Invalidate();
        }
    }

    private void UpdateCurrentStatus()
    {
        if (_session.CurrentLine is not ServiceLine line)
        {
            SetStatus("No line selected.");
            return;
        }

        var script = line.HasScript ? $"trigger “{line.Trigger!.Word}”" : "no script";
        SetStatus($"Current: {line.Text}  ({script})");
    }

    private void LineListOnDrawItem(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || e.Index >= _session.Lines.Count)
        {
            return;
        }

        var line = _session.Lines[e.Index];
        Color back;
        Color fore = IdleText;
        if (line.IsCurrent)
        {
            back = CurrentColor;
            fore = CurrentText;
        }
        else if (line.IsVisited)
        {
            back = VisitedColor;
        }
        else
        {
            back = IdleColor;
        }

        using var backBrush = new SolidBrush(back);
        e.Graphics.FillRectangle(backBrush, e.Bounds);

        var textRect = new Rectangle(e.Bounds.X + 12, e.Bounds.Y, e.Bounds.Width - 90, e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            line.Text,
            _lineList.Font,
            textRect,
            fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        string? right = null;
        if (line.ShowCount)
        {
            right = "×" + line.RunCount;
        }
        else if (line.IsCurrent && _session.IsPendingCommit)
        {
            var seconds = Math.Ceiling(_session.RemainingDelay(DateTime.UtcNow).TotalSeconds);
            if (seconds > 0)
            {
                right = seconds.ToString("0") + "s";
            }
        }

        if (right is not null)
        {
            var countRect = new Rectangle(e.Bounds.Right - 78, e.Bounds.Y, 66, e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                right,
                _lineList.Font,
                countRect,
                Color.FromArgb(80, 80, 80),
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        if (e.State.HasFlag(DrawItemState.Focus))
        {
            e.DrawFocusRectangle();
        }
    }

    private void Log(string message)
    {
        var stamp = DateTime.Now.ToString("h:mm:ss tt");
        _logBox.AppendText($"[{stamp}] {message}{Environment.NewLine}");
    }

    private void SetStatus(string text) => _statusLabel.Text = text;

    private static string TrimForStatus(string text) =>
        text.Length <= 60 ? text : text[..57] + "…";
}
