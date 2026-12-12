using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CueScript;

namespace CueScript.App;

/// <summary>
/// Image board screen. Picks the picture, shows its pencil sketch or the original, and hosts the
/// clickable zones. Edits autosave to the board JSON, and a zone press goes back to the main window
/// through <see cref="ZoneRunRequested"/>, which runs the zone's script through the normal runner.
/// </summary>
internal sealed class BoardView : Panel
{
    private const int ToolbarHeight = 60;
    private const int SidePanelWidth = 260;
    private const int SidePanelFieldWidth = 220;
    private const int StatusHeight = 28;
    private const string ImageFilter = "Pictures (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp";
    private const string BoardFilter = "Image board (*.json)|*.json|All files (*.*)|*.*";

    private readonly Func<BoardSettings> _settings;
    private readonly Func<string> _defaultBoardPath;
    private readonly BoardCanvas _canvas;
    private readonly Panel _toolbar;
    private readonly FlowLayoutPanel _toolbarFlow;
    private readonly FlatButton _chooseImage;
    private readonly FlatButton _openBoard;
    private readonly FlatButton _editButton;
    private readonly FlatButton _wireframeButton;
    private readonly CheckBox _showOriginal;
    private readonly Label _darknessCaption;
    private readonly TrackBar _darkness;
    private readonly Label _darknessValue;
    private readonly Panel _sidePanel;
    private readonly FlowLayoutPanel _sideFlow;
    private readonly Label _sideTitle;
    private readonly Label _sideHint;
    private readonly Label _nameCaption;
    private readonly TextBox _nameBox;
    private readonly Label _scriptCaption;
    private readonly ComboBox _scriptBox;
    private readonly FlatButton _deleteButton;
    private readonly Label _status;
    private readonly System.Windows.Forms.Timer _saveTimer;

    private ImageBoard _board;
    private string? _boardPath;
    private LoadedBoardImage? _loaded;
    private Bitmap? _sketch;
    private IReadOnlyList<string> _scriptWords = Array.Empty<string>();
    private int _loadGeneration;
    private bool _suppressEvents;

    public BoardView(Func<BoardSettings> settings, Func<string> defaultBoardPath)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _defaultBoardPath = defaultBoardPath ?? throw new ArgumentNullException(nameof(defaultBoardPath));
        Dock = DockStyle.Fill;
        _board = NewBoard();

        _canvas = new BoardCanvas(settings) { Dock = DockStyle.Fill };
        _canvas.ZonesEdited += (_, _) => MarkDirty();
        _canvas.SelectionChanged += (_, _) => RefreshSidePanel();
        _canvas.ZoneRunRequested += (_, zone) => ZoneRunRequested?.Invoke(this, zone);

        _chooseImage = new FlatButton { Text = "Choose image…", Size = new Size(150, 34), Margin = new Padding(0, 0, 8, 0) };
        _chooseImage.Click += (_, _) => ChooseImage();
        _openBoard = new FlatButton { Text = "Open board…", Size = new Size(140, 34), Margin = new Padding(0, 0, 8, 0) };
        _openBoard.Click += (_, _) => OpenBoardDialog();
        _editButton = new FlatButton { Text = "Edit zones", Size = new Size(130, 34), Margin = new Padding(0, 0, 8, 0) };
        _editButton.Click += (_, _) => SetEditMode(!_canvas.EditMode);
        _wireframeButton = new FlatButton { Text = "Wireframe (W)", Size = new Size(150, 34), Margin = new Padding(0, 0, 8, 0) };
        _wireframeButton.Click += (_, _) => ToggleWireframe();
        _canvas.WireframeToggleRequested += (_, _) => ToggleWireframe();

        _showOriginal = new CheckBox
        {
            Text = "Show original",
            AutoSize = true,
            Margin = new Padding(8, 9, 0, 0)
        };
        _showOriginal.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents)
            {
                return;
            }

            _board.Sketch.ShowOriginal = _showOriginal.Checked;
            _canvas.ShowOriginal = _showOriginal.Checked;
            MarkDirty();
            FocusCanvas();
        };

        _darknessCaption = new Label
        {
            Text = "Sketch darkness",
            AutoSize = true,
            Margin = new Padding(20, 13, 8, 0)
        };
        _darkness = new TrackBar
        {
            Minimum = 0,
            Maximum = BoardSketchSettings.MaxDarkness,
            TickStyle = TickStyle.None,
            SmallChange = 1,
            LargeChange = 10,
            Width = 180,
            Margin = new Padding(0, 6, 0, 0)
        };
        _darkness.ValueChanged += (_, _) => OnDarknessChanged();
        _darknessValue = new Label
        {
            AutoSize = false,
            Width = 48,
            Height = 22,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(4, 12, 0, 0)
        };

        _toolbarFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(12, 12, 12, 6)
        };
        _toolbarFlow.Controls.Add(_chooseImage);
        _toolbarFlow.Controls.Add(_openBoard);
        _toolbarFlow.Controls.Add(_editButton);
        _toolbarFlow.Controls.Add(_wireframeButton);
        _toolbarFlow.Controls.Add(_showOriginal);
        _toolbarFlow.Controls.Add(_darknessCaption);
        _toolbarFlow.Controls.Add(_darkness);
        _toolbarFlow.Controls.Add(_darknessValue);
        _toolbar = new Panel { Dock = DockStyle.Top, Height = ToolbarHeight };
        _toolbar.Controls.Add(_toolbarFlow);

        _sideTitle = new Label { Text = "No zone selected", AutoSize = true, Font = Theme.UiFont(11f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 6) };
        _sideHint = new Label
        {
            Text = "Drag on the picture to draw a zone. Drag a zone to move it, or drag its corners and edges to resize. Delete removes the selected zone.",
            AutoSize = false,
            Width = SidePanelFieldWidth,
            Height = 92,
            Margin = new Padding(0, 0, 0, 10)
        };
        _nameCaption = new Label { Text = "Name", AutoSize = true, Margin = new Padding(0, 4, 0, 2) };
        _nameBox = new TextBox { Width = SidePanelFieldWidth, Enabled = false };
        _nameBox.Leave += (_, _) => CommitName();
        _nameBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                CommitName();
            }
        };
        _scriptCaption = new Label { Text = "Runs script", AutoSize = true, Margin = new Padding(0, 10, 0, 2) };
        _scriptBox = new ComboBox
        {
            Width = SidePanelFieldWidth,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Enabled = false
        };
        _scriptBox.SelectedIndexChanged += (_, _) => OnScriptChanged();
        _deleteButton = new FlatButton { Text = "Delete zone", Size = new Size(SidePanelFieldWidth, 34), Margin = new Padding(0, 14, 0, 0), Enabled = false };
        _deleteButton.Click += (_, _) =>
        {
            _canvas.DeleteSelected();
            FocusCanvas();
        };

        _sideFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(14)
        };
        _sideFlow.Controls.Add(_sideTitle);
        _sideFlow.Controls.Add(_sideHint);
        _sideFlow.Controls.Add(_nameCaption);
        _sideFlow.Controls.Add(_nameBox);
        _sideFlow.Controls.Add(_scriptCaption);
        _sideFlow.Controls.Add(_scriptBox);
        _sideFlow.Controls.Add(_deleteButton);
        _sidePanel = new Panel { Dock = DockStyle.Right, Width = SidePanelWidth, Visible = false };
        _sidePanel.Controls.Add(_sideFlow);

        _status = new Label
        {
            Dock = DockStyle.Bottom,
            Height = StatusHeight,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 0, 0)
        };

        _saveTimer = new System.Windows.Forms.Timer { Interval = SaveIntervalMilliseconds() };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveNow();
        };

        Controls.Add(_canvas);
        Controls.Add(_sidePanel);
        Controls.Add(_status);
        Controls.Add(_toolbar);

        _canvas.SetZones(_board.Zones);
        _darknessValue.Text = _darkness.Value + "%";
        _status.Text = "Choose a picture to start. Zones you draw are saved next to the board file.";
        ApplyTheme();
    }

    public event EventHandler<string?>? BoardPathChanged;

    public event EventHandler<BoardZone>? ZoneRunRequested;

    /// <summary>Zones on the open board, in the order they were drawn.</summary>
    public IReadOnlyList<BoardZone> Zones => _board.Zones;

    /// <summary>Picture path as it resolves on disk, or null when no picture is set.</summary>
    public string? ResolvedImagePath =>
        string.IsNullOrWhiteSpace(_boardPath) ? _board.ImagePath : ImageBoardStore.ResolveImagePath(_board, _boardPath);

    public void LoadStartup(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            ShowNewBoard();
            return;
        }

        if (!File.Exists(path))
        {
            ShowNewBoard();
            _boardPath = path;
            SetStatus("The board file " + path + " was not found. Choose a picture to start it again.");
            return;
        }

        OpenBoardFile(path, announce: false);
    }

    /// <summary>Reloads the picture when the blur or working size changed, and redraws the sketch with the current settings.</summary>
    public void Reconfigure()
    {
        var settings = _settings();
        if (_loaded is not null &&
            (_loaded.BlurRadius != settings.SketchBlurRadius || _loaded.MaxDimension != settings.SketchMaxDimension))
        {
            _ = LoadImageAsync(ResolvedImagePath);
            return;
        }

        RenderSketch();
        _canvas.Invalidate();
    }

    /// <summary>Feeds the script picker the names Settings uses: Begin, End, then triggers.</summary>
    public void SetScripts(IReadOnlyList<string> words)
    {
        _scriptWords = words ?? Array.Empty<string>();
        RefreshSidePanel();
    }

    public void SetStatus(string text) => _status.Text = text;

    public void FlushPendingSave()
    {
        if (_saveTimer.Enabled)
        {
            _saveTimer.Stop();
            SaveNow();
        }
    }

    public void ApplyTheme()
    {
        var theme = Theme.Current;
        BackColor = theme.Background;
        _toolbar.BackColor = theme.Background;
        _toolbarFlow.BackColor = theme.Background;
        _showOriginal.ForeColor = theme.Text;
        _showOriginal.BackColor = theme.Background;
        _darknessCaption.ForeColor = theme.MutedText;
        _darknessValue.ForeColor = theme.Text;
        _darknessValue.BackColor = theme.Background;
        _darkness.BackColor = theme.Background;
        _sidePanel.BackColor = theme.Surface;
        _sideFlow.BackColor = theme.Surface;
        _sideTitle.ForeColor = theme.Text;
        _sideHint.ForeColor = theme.MutedText;
        _sideHint.BackColor = theme.Surface;
        _nameCaption.ForeColor = theme.MutedText;
        _nameCaption.BackColor = theme.Surface;
        _scriptCaption.ForeColor = theme.MutedText;
        _scriptCaption.BackColor = theme.Surface;
        _nameBox.BackColor = theme.Input;
        _nameBox.ForeColor = theme.Text;
        _scriptBox.BackColor = theme.Input;
        _scriptBox.ForeColor = theme.Text;
        _status.BackColor = theme.Background;
        _status.ForeColor = theme.MutedText;
        _canvas.BackColor = theme.Background;
        _canvas.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            FlushPendingSave();
            _saveTimer.Dispose();
            ReleaseImage();
        }

        base.Dispose(disposing);
    }

    private ImageBoard NewBoard()
    {
        var board = new ImageBoard();
        board.Sketch.Darkness = Math.Clamp(_settings().DefaultDarkness, 0, BoardSketchSettings.MaxDarkness);
        return board;
    }

    private int SaveIntervalMilliseconds() => Math.Max(1, _settings().SaveDelayMilliseconds);

    private void ShowNewBoard()
    {
        _board = NewBoard();
        _boardPath = null;
        ApplyBoardToControls();
        _ = LoadImageAsync(null);
    }

    private void OpenBoardFile(string path, bool announce)
    {
        ImageBoard board;
        try
        {
            board = ImageBoardStore.Load(path, _settings().MinZoneSize);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            SetStatus("Could not open the board: " + ex.Message);
            if (announce)
            {
                MessageBox.Show(FindForm(), "Could not open the image board.\n\n" + ex.Message, "CueScript",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            return;
        }

        _board = board;
        _boardPath = path;
        ApplyBoardToControls();
        _ = LoadImageAsync(ResolvedImagePath);
        SetStatus(announce
            ? "Opened " + Path.GetFileName(path) + " with " + board.Zones.Count + (board.Zones.Count == 1 ? " zone." : " zones.")
            : "Board loaded from " + Path.GetFileName(path) + ".");
        if (announce)
        {
            BoardPathChanged?.Invoke(this, path);
        }
    }

    private void ApplyBoardToControls()
    {
        _suppressEvents = true;
        try
        {
            _darkness.Value = Math.Clamp(_board.Sketch.Darkness, _darkness.Minimum, _darkness.Maximum);
            _darknessValue.Text = _darkness.Value + "%";
            _showOriginal.Checked = _board.Sketch.ShowOriginal;
        }
        finally
        {
            _suppressEvents = false;
        }

        _canvas.ShowOriginal = _board.Sketch.ShowOriginal;
        _canvas.ShowWireframe = _board.Sketch.ShowWireframe;
        _canvas.SetZones(_board.Zones);
        UpdateToggleButtons();
        RefreshSidePanel();
    }

    /// <summary>Called when the Board tab is opened: keyboard focus starts on the top-left zone.</summary>
    public void ActivateBoard()
    {
        _canvas.ResetFocus();
        FocusCanvas();
    }

    private void FocusCanvas() => _canvas.Focus();

    private void ToggleWireframe()
    {
        _board.Sketch.ShowWireframe = !_board.Sketch.ShowWireframe;
        _canvas.ShowWireframe = _board.Sketch.ShowWireframe;
        UpdateToggleButtons();
        MarkDirty();
        FocusCanvas();
    }

    private void UpdateToggleButtons()
    {
        _wireframeButton.Accent = _board.Sketch.ShowWireframe;
        _wireframeButton.Invalidate();
    }

    private void OpenBoardDialog()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Open image board",
            Filter = BoardFilter,
            CheckFileExists = true
        };
        if (_boardPath is not null && Directory.Exists(Path.GetDirectoryName(_boardPath)))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(_boardPath);
        }

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        FlushPendingSave();
        OpenBoardFile(dialog.FileName, announce: true);
        ActivateBoard();
    }

    private void ChooseImage()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose a picture",
            Filter = ImageFilter,
            CheckFileExists = true
        };
        if (_board.ImagePath is not null && File.Exists(_board.ImagePath))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(_board.ImagePath);
        }

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _board.ImagePath = dialog.FileName;
        EnsureBoardPath();
        MarkDirty();
        _ = LoadImageAsync(dialog.FileName);
        ActivateBoard();
    }

    private void EnsureBoardPath()
    {
        if (!string.IsNullOrWhiteSpace(_boardPath))
        {
            return;
        }

        _boardPath = _defaultBoardPath();
        BoardPathChanged?.Invoke(this, _boardPath);
    }

    private void MarkDirty()
    {
        EnsureBoardPath();
        _saveTimer.Interval = SaveIntervalMilliseconds();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveNow()
    {
        if (string.IsNullOrWhiteSpace(_boardPath))
        {
            return;
        }

        try
        {
            ImageBoardStore.Save(_boardPath, _board);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus("Could not save the board: " + ex.Message);
        }
    }

    private void SetEditMode(bool edit)
    {
        _canvas.EditMode = edit;
        _editButton.Text = edit ? "Done editing" : "Edit zones";
        _editButton.Accent = edit;
        _sidePanel.Visible = edit;
        _editButton.Invalidate();
        FocusCanvas();
        SetStatus(edit
            ? "Edit mode. Drag on the picture to draw a zone; click a zone to edit it."
            : "Run mode. Click a zone to run its script.");
    }

    private void OnDarknessChanged()
    {
        _darknessValue.Text = _darkness.Value + "%";
        if (_suppressEvents)
        {
            return;
        }

        _board.Sketch.Darkness = _darkness.Value;
        RenderSketch();
        MarkDirty();
    }

    private void OnScriptChanged()
    {
        if (_suppressEvents || _canvas.SelectedZone is not BoardZone zone)
        {
            return;
        }

        zone.ScriptWord = (_scriptBox.SelectedItem as ScriptChoice)?.Word;
        MarkDirty();
        _canvas.Invalidate();
    }

    private void CommitName()
    {
        if (_suppressEvents || _canvas.SelectedIndex is not int index || index >= _board.Zones.Count)
        {
            return;
        }

        var zone = _board.Zones[index];
        var desired = string.IsNullOrWhiteSpace(_nameBox.Text) ? zone.Name : _nameBox.Text;
        var name = BoardZones.UniqueName(_board.Zones, desired, index);
        if (name == zone.Name && _nameBox.Text == name)
        {
            return;
        }

        zone.Name = name;
        _suppressEvents = true;
        try
        {
            _nameBox.Text = name;
        }
        finally
        {
            _suppressEvents = false;
        }

        MarkDirty();
        _canvas.Invalidate();
    }

    private void RefreshSidePanel()
    {
        var zone = _canvas.SelectedZone;
        _suppressEvents = true;
        try
        {
            _sideTitle.Text = zone is null ? "No zone selected" : "Selected zone";
            _nameBox.Text = zone?.Name ?? string.Empty;
            _nameBox.Enabled = zone is not null;
            _deleteButton.Enabled = zone is not null;
            _scriptBox.Enabled = zone is not null;
            BuildScriptChoices(zone?.ScriptWord);
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void BuildScriptChoices(string? selectedWord)
    {
        _scriptBox.Items.Clear();
        _scriptBox.Items.Add(new ScriptChoice(null, "(none)"));
        foreach (var word in _scriptWords)
        {
            _scriptBox.Items.Add(new ScriptChoice(word, word));
        }

        if (!string.IsNullOrWhiteSpace(selectedWord) &&
            !_scriptWords.Any(word => string.Equals(word, selectedWord, StringComparison.OrdinalIgnoreCase)))
        {
            _scriptBox.Items.Add(new ScriptChoice(selectedWord, selectedWord + " (not in Settings)"));
        }

        _scriptBox.SelectedIndex = 0;
        for (var i = 0; i < _scriptBox.Items.Count; i++)
        {
            if (_scriptBox.Items[i] is ScriptChoice choice &&
                choice.Word is not null &&
                string.Equals(choice.Word, selectedWord, StringComparison.OrdinalIgnoreCase))
            {
                _scriptBox.SelectedIndex = i;
                break;
            }
        }
    }

    private async Task LoadImageAsync(string? path)
    {
        var generation = ++_loadGeneration;
        var settings = _settings();
        ReleaseImage();

        if (string.IsNullOrWhiteSpace(path))
        {
            ShowPlaceholder(settings, "Choose a picture to start.\nZones can be drawn on this blank frame.");
            return;
        }

        if (!File.Exists(path))
        {
            ShowPlaceholder(settings, "Picture not found:\n" + path + "\n\nChoose the picture again.");
            SetStatus("The picture file is missing. Choose the picture again.");
            return;
        }

        ShowPlaceholder(settings, "Loading picture…");
        try
        {
            var loaded = await Task.Run(() => BoardImageLoader.Load(path, settings)).ConfigureAwait(true);
            if (generation != _loadGeneration || IsDisposed)
            {
                loaded.Dispose();
                return;
            }

            _loaded = loaded;
            _sketch = new Bitmap(loaded.Original.Width, loaded.Original.Height, PixelFormat.Format32bppArgb);
            RenderSketch();
            _canvas.SetImages(loaded.Original, _sketch);
            _canvas.SetFrame(loaded.Original.Width, loaded.Original.Height, string.Empty);
            SetStatus(Path.GetFileName(path) + " · sketch at " + loaded.Original.Width + "×" + loaded.Original.Height + " px.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException or InvalidOperationException or ExternalException)
        {
            if (generation != _loadGeneration)
            {
                return;
            }

            ShowPlaceholder(settings, "Could not open this picture.\n" + ex.Message);
            SetStatus("Could not open the picture: " + ex.Message);
        }
    }

    private void ShowPlaceholder(BoardSettings settings, string message)
    {
        _canvas.SetImages(null, null);
        _canvas.SetFrame(settings.PlaceholderWidth, settings.PlaceholderHeight, message);
    }

    private void ReleaseImage()
    {
        _canvas.SetImages(null, null);
        _loaded?.Dispose();
        _loaded = null;
        _sketch?.Dispose();
        _sketch = null;
    }

    private void RenderSketch()
    {
        if (_loaded is null || _sketch is null)
        {
            return;
        }

        var gray = PencilSketch.Render(_loaded.Source, _board.Sketch.Darkness, _settings().MaxInkGain);
        BoardBitmaps.WriteBgra(_sketch, PencilSketch.GrayToBgra(gray));
        _canvas.Invalidate();
    }

    private sealed record ScriptChoice(string? Word, string Label)
    {
        public override string ToString() => Label;
    }
}
