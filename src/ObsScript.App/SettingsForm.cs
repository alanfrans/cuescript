using ObsScript;

namespace ObsScript.App;

internal sealed class SettingsForm : Form
{
    private readonly TextBox _urlBox;
    private readonly NumericUpDown _delayBox;
    private readonly DataGridView _grid;
    private readonly AppConfig _original;

    public AppConfig Result { get; private set; }

    public SettingsForm(AppConfig current)
    {
        _original = current;
        Result = current;

        Text = "obsscript settings";
        Width = 860;
        Height = 520;
        MinimumSize = new Size(640, 400);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10.5F);
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        var urlLabel = new Label { AutoSize = true, Text = "Bulletin URL:", Anchor = AnchorStyles.Left };
        _urlBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Text = current.BulletinUrl
        };

        var delayLabel = new Label { AutoSize = true, Text = "Delay (seconds):", Anchor = AnchorStyles.Left };
        _delayBox = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 600,
            Value = Math.Clamp(current.DelaySeconds, 0, 600),
            Width = 80,
            Anchor = AnchorStyles.Left
        };

        var intro = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 48,
            Text = "If a line contains a trigger word or phrase (case-insensitive, whole word), " +
                   "that trigger's script runs after the delay. The first matching trigger in this list wins. " +
                   "Use a script path (.ps1) or an inline command, not both — the path is used when both are set."
        };

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = true,
            AllowUserToDeleteRows = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            RowHeadersVisible = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            BorderStyle = BorderStyle.FixedSingle
        };
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "word",
            HeaderText = "Trigger word or phrase",
            FillWeight = 30
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "scriptPath",
            HeaderText = "Script path (.ps1)",
            FillWeight = 40
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "command",
            HeaderText = "Inline command",
            FillWeight = 40
        });

        foreach (var trigger in current.Triggers)
        {
            _grid.Rows.Add(trigger.Word, trigger.ScriptPath ?? string.Empty, trigger.Command ?? string.Empty);
        }

        var browseButton = new Button { Text = "Browse script…", AutoSize = true };
        browseButton.Click += (_, _) => BrowseScript();
        var removeButton = new Button { Text = "Remove row", AutoSize = true };
        removeButton.Click += (_, _) =>
        {
            if (_grid.CurrentRow is { IsNewRow: false } row)
            {
                _grid.Rows.Remove(row);
            }
        };

        var ok = new Button { Text = "Save", DialogResult = DialogResult.None, AutoSize = true };
        ok.Click += (_, _) => TryAccept();
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        AcceptButton = ok;
        CancelButton = cancel;

        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            RowCount = 3,
            AutoSize = true,
            Padding = new Padding(12, 12, 12, 4)
        };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.Controls.Add(urlLabel, 0, 0);
        top.Controls.Add(_urlBox, 1, 0);
        top.SetColumnSpan(_urlBox, 3);
        top.Controls.Add(delayLabel, 0, 1);
        top.Controls.Add(_delayBox, 1, 1);
        top.Controls.Add(intro, 0, 2);
        top.SetColumnSpan(intro, 4);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 12)
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        buttons.Controls.Add(removeButton);
        buttons.Controls.Add(browseButton);

        var gridHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 12, 0) };
        gridHost.Controls.Add(_grid);

        Controls.Add(gridHost);
        Controls.Add(buttons);
        Controls.Add(top);
    }

    private void BrowseScript()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose a PowerShell script",
            Filter = "PowerShell scripts (*.ps1)|*.ps1|All files (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (_grid.CurrentRow is null)
        {
            var index = _grid.Rows.Add(string.Empty, dialog.FileName, string.Empty);
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
        }
        else
        {
            _grid.CurrentRow.Cells["scriptPath"].Value = dialog.FileName;
        }
    }

    private void TryAccept()
    {
        _grid.EndEdit();
        var triggers = new List<TriggerMapping>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var word = Convert.ToString(row.Cells["word"].Value)?.Trim() ?? string.Empty;
            var script = Convert.ToString(row.Cells["scriptPath"].Value)?.Trim();
            var command = Convert.ToString(row.Cells["command"].Value)?.Trim();
            if (word.Length == 0 && string.IsNullOrEmpty(script) && string.IsNullOrEmpty(command))
            {
                continue;
            }

            if (word.Length == 0)
            {
                MessageBox.Show(this, "Each trigger needs a word or phrase.", "obsscript",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            triggers.Add(new TriggerMapping
            {
                Word = word,
                ScriptPath = string.IsNullOrEmpty(script) ? null : script,
                Command = string.IsNullOrEmpty(command) ? null : command
            });
        }

        Result = new AppConfig
        {
            BulletinUrl = string.IsNullOrWhiteSpace(_urlBox.Text)
                ? AppConfig.DefaultBulletinUrl
                : _urlBox.Text.Trim(),
            DelaySeconds = (int)_delayBox.Value,
            Triggers = triggers,
            LoadedFromPath = _original.LoadedFromPath
        };
        DialogResult = DialogResult.OK;
        Close();
    }
}
