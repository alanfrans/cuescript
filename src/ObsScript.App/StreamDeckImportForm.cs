using System.Text;
using ObsScript;

namespace ObsScript.App;

internal sealed class StreamDeckImportPick
{
    public bool Selected { get; set; } = true;

    public required StreamDeckMultiAction Action { get; init; }

    public string TriggerWord { get; set; } = string.Empty;

    public bool AssignToAlt { get; set; }
}

internal sealed class StreamDeckImportForm : Form
{
    private readonly StreamDeckImportResult _result;
    private readonly List<StreamDeckImportPick> _picks;
    private readonly DataGridView _grid;
    private readonly TextBox _details;

    public IReadOnlyList<StreamDeckImportPick> Picks => _picks;

    public StreamDeckImportForm(StreamDeckImportResult result)
    {
        Load += (_, _) => { Theme.Apply(this); DialogChrome.Apply(this); };
        _result = result;
        _picks = result.MultiActions
            .Select(action => new StreamDeckImportPick
            {
                Action = action,
                TriggerWord = string.IsNullOrWhiteSpace(action.Title) ? "Imported" : action.Title.Trim()
            })
            .ToList();

        Text = "Import from Stream Deck";
        Width = 980;
        Height = 680;
        MinimumSize = new Size(720, 480);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10.5F);
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        ShowInTaskbar = false;

        var intro = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 64,
            Padding = new Padding(12, 10, 12, 4),
            Text = "These multi-actions were found in Stream Deck profiles. Check the ones to import, " +
                   "set the trigger word, and choose Main or Alt. A Multi Action Switch (two sequences) " +
                   "assigned to Main also fills Alt when a second sequence was found. " +
                   "This mapping is best-effort and should be checked on the church computer."
        };

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            BorderStyle = BorderStyle.FixedSingle
        };
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "selected",
            HeaderText = "Import",
            FillWeight = 10,
            TrueValue = true,
            FalseValue = false
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "title",
            HeaderText = "Multi-action",
            FillWeight = 22,
            ReadOnly = true
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "summary",
            HeaderText = "Steps",
            FillWeight = 36,
            ReadOnly = true
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "word",
            HeaderText = "Trigger word",
            FillWeight = 20
        });
        var assignColumn = new DataGridViewComboBoxColumn
        {
            Name = "assign",
            HeaderText = "Assign to",
            FillWeight = 12,
            FlatStyle = FlatStyle.Flat
        };
        assignColumn.Items.AddRange("Main", "Alt");
        _grid.Columns.Add(assignColumn);

        foreach (var pick in _picks)
        {
            var skipped = pick.Action.Steps.Count(item => item.Step.Type == ActionStepType.Skipped);
            var runnable = pick.Action.Steps.Count(item => item.Step.IsRunnable);
            var summary = runnable + " step" + (runnable == 1 ? "" : "s");
            if (skipped > 0)
            {
                summary += ", " + skipped + " skipped";
            }

            if (pick.Action.AltSteps.Count > 0)
            {
                summary += "; Alt: " + pick.Action.AltSteps.Count;
            }

            _grid.Rows.Add(true, pick.Action.Title, summary, pick.TriggerWord, "Main");
        }

        _grid.SelectionChanged += (_, _) => ShowDetails();
        _grid.CellValueChanged += GridOnChanged;
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty)
            {
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };

        _details = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9.5F)
        };

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterDistance = 320,
            Padding = new Padding(12, 0, 12, 0)
        };
        split.Panel1.Controls.Add(_grid);
        split.Panel2.Controls.Add(_details);
        var detailsLabel = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 22,
            Text = "Selected multi-action steps"
        };
        split.Panel2.Controls.Add(detailsLabel);

        var import = new FlatButton { Text = "Import selected", AutoSize = true };
        import.Click += (_, _) => AcceptImport();
        var export = new FlatButton { Text = "Export what I found…", AutoSize = true };
        export.Click += (_, _) => ExportDump();
        var cancel = new FlatButton { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        AcceptButton = import;
        CancelButton = cancel;
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 12)
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(import);
        buttons.Controls.Add(export);

        Controls.Add(split);
        Controls.Add(buttons);
        Controls.Add(intro);
        if (_grid.Rows.Count > 0)
        {
            _grid.Rows[0].Selected = true;
            ShowDetails();
        }
    }

    private void GridOnChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _picks.Count)
        {
            return;
        }

        var row = _grid.Rows[e.RowIndex];
        var pick = _picks[e.RowIndex];
        pick.Selected = row.Cells["selected"].Value is true or "true" or "True";
        pick.TriggerWord = Convert.ToString(row.Cells["word"].Value)?.Trim() ?? pick.TriggerWord;
        pick.AssignToAlt = string.Equals(Convert.ToString(row.Cells["assign"].Value), "Alt", StringComparison.OrdinalIgnoreCase);
    }

    private void ShowDetails()
    {
        if (_grid.CurrentRow is null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _picks.Count)
        {
            _details.Text = string.Empty;
            return;
        }

        var action = _picks[_grid.CurrentRow.Index].Action;
        var sb = new StringBuilder();
        sb.AppendLine(action.Title);
        if (!string.IsNullOrWhiteSpace(action.ProfileName))
        {
            sb.AppendLine("Profile: " + action.ProfileName);
        }

        sb.AppendLine("Source: " + action.SourcePath);
        sb.AppendLine();
        Append(sb, "Main", action.Steps);
        if (action.AltSteps.Count > 0)
        {
            sb.AppendLine();
            Append(sb, "Alt", action.AltSteps);
        }

        _details.Text = sb.ToString();
    }

    private static void Append(StringBuilder sb, string label, IReadOnlyList<StreamDeckImportedStep> steps)
    {
        sb.AppendLine(label + ":");
        for (var i = 0; i < steps.Count; i++)
        {
            sb.Append(i + 1).Append(". ").AppendLine(steps[i].Step.Describe());
            if (!string.IsNullOrWhiteSpace(steps[i].SourceType))
            {
                sb.Append("    ").AppendLine(steps[i].SourceType);
            }
        }
    }

    private void AcceptImport()
    {
        SyncRows();
        if (!_picks.Any(pick => pick.Selected))
        {
            MessageBox.Show(this, "Check at least one multi-action to import.", "obsscript",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        foreach (var pick in _picks.Where(item => item.Selected))
        {
            if (string.IsNullOrWhiteSpace(pick.TriggerWord))
            {
                MessageBox.Show(this, "Each imported multi-action needs a trigger word.", "obsscript",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    private void SyncRows()
    {
        for (var i = 0; i < _picks.Count && i < _grid.Rows.Count; i++)
        {
            GridOnChanged(_grid, new DataGridViewCellEventArgs(0, i));
        }
    }

    private void ExportDump()
    {
        var dump = _result.FormatDiagnosticDump();
        using var dialog = new SaveFileDialog
        {
            Title = "Export what I found",
            Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
            FileName = "obsscript-streamdeck-import.txt"
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            File.WriteAllText(dialog.FileName, dump);
            try
            {
                Clipboard.SetText(dump);
                MessageBox.Show(this, "Saved to " + dialog.FileName + " and copied to the clipboard.", "obsscript",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch
            {
                MessageBox.Show(this, "Saved to " + dialog.FileName + ".", "obsscript",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}


internal enum StreamDeckImportSourceKind
{
    Cancel,
    UsualFolders,
    ChooseFile,
    ChooseFolder
}

internal sealed class StreamDeckImportSourceForm : Form
{
    public StreamDeckImportSourceKind Kind { get; private set; } = StreamDeckImportSourceKind.Cancel;

    public StreamDeckImportSourceForm()
    {
        Load += (_, _) => { Theme.Apply(this); DialogChrome.Apply(this); };
        Text = "Import from Stream Deck";
        Width = 560;
        Height = 240;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10.5F);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        var intro = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            Text = "Import Multi Actions from Stream Deck, then edit them in Settings " +
                   "(trigger word, steps, scene names, program or preview, delays, and bat paths)." +
                   Environment.NewLine + Environment.NewLine +
                   "Scan the usual Stream Deck folders, or choose a .streamDeckProfile file " +
                   "(for example Church.streamDeckProfile) or a profile folder."
        };

        var usual = new FlatButton { Text = "Usual folders", AutoSize = true, DialogResult = DialogResult.None };
        usual.Click += (_, _) => Accept(StreamDeckImportSourceKind.UsualFolders);
        var file = new FlatButton { Text = "Choose file…", AutoSize = true };
        file.Click += (_, _) => Accept(StreamDeckImportSourceKind.ChooseFile);
        var folder = new FlatButton { Text = "Choose folder…", AutoSize = true };
        folder.Click += (_, _) => Accept(StreamDeckImportSourceKind.ChooseFolder);
        var cancel = new FlatButton { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        CancelButton = cancel;
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 12)
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(file);
        buttons.Controls.Add(folder);
        buttons.Controls.Add(usual);

        Controls.Add(intro);
        Controls.Add(buttons);
    }

    private void Accept(StreamDeckImportSourceKind kind)
    {
        Kind = kind;
        DialogResult = DialogResult.OK;
        Close();
    }
}
