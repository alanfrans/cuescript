using System.Globalization;
using CueScript;

namespace CueScript.App;

internal sealed partial class MainForm
{
    internal CueSessionSnapshot CaptureForMcp()
    {
        return new CueSessionSnapshot
        {
            Status = new CueSessionStatus
            {
                LoadedFile = _reloadPath,
                Title = _loadedCues?.Title ?? _titleLabel.Text,
                Source = _loadedCues?.Source ?? string.Empty,
                CurrentIndex = _session.CurrentIndex,
                ItemCount = _loadedCues?.Items.Count ?? 0,
                LineCount = _session.Lines.Count,
                AutoAdvanceByTime = _config.AutoAdvanceByTime,
                DelaySeconds = _config.DelaySeconds,
                ObsConnected = _obs.IsConnected,
                ObsHost = string.IsNullOrWhiteSpace(_config.Obs.Host) ? ObsConnectionOptions.DefaultHost : _config.Obs.Host,
                ObsPort = _config.Obs.Port,
                CamerasConfigured = _config.Cameras?.Count ?? 0,
                MixerConfigured = !string.IsNullOrWhiteSpace(_config.Mixer?.Ip),
                CueListDirty = _cueListDirty,
                Recording = CaptureRecordingForMcp()
            },
            Items = BuildItemViews(),
            CueListJson = CueListResourceWriter.Write(_loadedCues)
        };
    }

    internal CueMoveResult MoveForMcp(int delta)
    {
        if (_session.Lines.Count == 0)
        {
            return CueMoveResult.Fail("No cues are loaded.");
        }

        var before = _session.CurrentIndex;
        if (!_session.MoveBy(delta, DateTime.UtcNow))
        {
            return CueMoveResult.Fail("No cues are loaded.");
        }

        ShowCurrentRow();
        var item = CurrentItemView();
        if (_session.CurrentIndex == before)
        {
            var edge = delta > 0 ? "Already on the last row." : "Already on the first row.";
            return CueMoveResult.Success(edge, false, item);
        }

        return CueMoveResult.Success("Highlighted " + (item?.Text ?? "the row") + ".", true, item);
    }

    internal CueMoveResult GoToForMcp(double? order, int? index)
    {
        if (_session.Lines.Count == 0)
        {
            return CueMoveResult.Fail("No cues are loaded.");
        }

        int target;
        if (order is double wanted)
        {
            target = FindOrder(wanted);
            if (target < 0)
            {
                return CueMoveResult.Fail("No cue has order " + wanted.ToString(CultureInfo.InvariantCulture) + ".");
            }
        }
        else if (index is int at)
        {
            target = at;
        }
        else
        {
            return CueMoveResult.Fail("Pass order or index.");
        }

        if (target < 0 || target >= _session.Lines.Count)
        {
            return CueMoveResult.Fail(
                "Index " + target + " is outside the list (0 to " + (_session.Lines.Count - 1) + ").");
        }

        _session.Select(target, LineOption.Main, DateTime.UtcNow);
        ShowCurrentRow();
        var item = CurrentItemView();
        return CueMoveResult.Success("Highlighted " + (item?.Text ?? "the row") + ".", true, item);
    }

    internal CueRunResult RunForMcp()
    {
        var line = _session.RunNow(DateTime.UtcNow);
        _lineList.Invalidate();
        if (line is null)
        {
            SetStatus("Nothing selected. Click a line first.");
            return CueRunResult.Fail("Nothing is highlighted. Highlight a cue first.");
        }

        var option = line.SelectedOption;
        var hasSteps = option == LineOption.Alt ? line.HasAlt : line.HasAction;
        var item = CurrentItemView();
        if (hasSteps)
        {
            SetStatus($"Run now ({option}): {line.Text}");
            _ = RunCommittedAsync(line, option);
            return CueRunResult.StartedNow("Running " + option + " steps for " + line.Text + ".", option.ToString(), item);
        }

        SetStatus($"Run now ({option}): {line.Text} — no action");
        return CueRunResult.NoSteps(line.Text + " has no " + option + " steps. It was marked visited.", option.ToString(), item);
    }

    internal CueLoadResult LoadForMcp(string? path, string? content)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                if (!File.Exists(path))
                {
                    return CueLoadResult.Fail("File not found: " + path);
                }

                LoadCueFile(path, rememberPath: true);
            }
            else if (content is not null)
            {
                _reloadPaste = content;
                _reloadPath = null;
                _reloadWebUrl = null;
                _config.CueListPath = null;
                ApplyCueList(CueListParser.Parse(content, "pasted text"));
                _cueListDirty = false;
                Log("Loaded pasted text from MCP.");
            }
            else
            {
                return CueLoadResult.Fail("Pass path or content.");
            }

            var saved = TrySaveConfig(showDialog: false);
            var title = _loadedCues?.Title ?? "Cue list";
            var count = _loadedCues?.Items.Count ?? 0;
            var message = "Loaded " + title + " (" + count + " cues).";
            if (!saved)
            {
                message += " The list is showing, but settings could not be saved.";
            }

            return CueLoadResult.Success(message, title, count);
        }
        catch (Exception ex)
        {
            return CueLoadResult.Fail(ex.Message);
        }
    }

    internal CameraListResult ListCamerasForMcp()
    {
        var cameras = new List<CameraView>(_config.Cameras.Count);
        foreach (var camera in _config.Cameras)
        {
            var profile = CameraProfileCatalog.Active.Find(camera.Type);
            cameras.Add(new CameraView
            {
                Name = camera.Name,
                Type = CameraType.Canonical(camera.Type),
                Ip = camera.Ip ?? string.Empty,
                Port = camera.Port,
                Address = camera.Address,
                Protocol = profile?.Protocol ?? string.Empty,
                Transport = profile?.Transport,
                HasLogin = !string.IsNullOrWhiteSpace(camera.User) || !string.IsNullOrWhiteSpace(camera.Password),
                HasAbsolute = profile is not null && profile.TryGetAction("absolute", out _)
            });
        }

        return new CameraListResult { Cameras = cameras };
    }

    internal CameraTypesResult ListCameraTypesForMcp()
    {
        var types = new List<CameraTypeView>(CameraProfileCatalog.Active.Profiles.Count);
        foreach (var profile in CameraProfileCatalog.Active.Profiles)
        {
            types.Add(new CameraTypeView
            {
                Name = profile.Name,
                Protocol = profile.Protocol,
                Transport = profile.Transport,
                DefaultPort = profile.DefaultPort,
                Auth = string.IsNullOrWhiteSpace(profile.Auth) ? "none" : profile.Auth,
                BuiltIn = profile.BuiltIn,
                OverridesBuiltIn = profile.OverridesBuiltIn,
                HasAbsolute = profile.TryGetAction("absolute", out _),
                Actions = profile.Actions.Keys.ToList()
            });
        }

        return new CameraTypesResult { Types = types };
    }

    internal IReadOnlyList<CameraDevice> SnapshotCamerasForMcp() =>
        _config.Cameras.Select(camera => camera.Clone()).ToList();

    internal TimeSpan CameraTimeoutForMcp() =>
        TimeSpan.FromSeconds((_config.Timeouts ?? new TimeoutSettings()).CameraHttpSeconds);

    internal void AppendLogFromBackground(string message) => LogFromRun(message);

    internal bool CueListNeedsConfirm() =>
        _cueListDirty || (_loadedCues?.Items.Count ?? 0) > 0;

    internal CueList CurrentCueList() =>
        _loadedCues ?? CueListEditing.Empty("Cue list");

    internal CueEditResult NewScriptForMcp(string? title, bool confirm)
    {
        if (CueListNeedsConfirm() && !confirm)
        {
            return CueEditResult.Fail(
                "The current list has cues or unsaved edits. Pass confirm true to replace it with a blank list.");
        }

        ForgetCueListSource();
        ApplyCueList(CueListEditing.Empty(title));
        _cueListDirty = true;
        TrySaveConfig(showDialog: false);
        Log("Started a new cue list" + (string.IsNullOrWhiteSpace(title) ? "." : ": " + title.Trim() + "."));
        return CueEditResult.Success("Started a new cue list.", CurrentCueList());
    }

    internal CueEditResult SetScriptTitleForMcp(string title)
    {
        var list = CueListEditing.WithTitle(CurrentCueList(), title);
        _loadedCues = list;
        _titleLabel.Text = list.Title;
        _cueListDirty = true;
        Log("Cue list title is now “" + list.Title + "”.");
        return CueEditResult.Success("Title is “" + list.Title + "”.", list);
    }

    internal CueEditResult ClearScriptForMcp(bool confirm)
    {
        if (!confirm)
        {
            return CueEditResult.Fail("Clearing the cue list discards unsaved cues. Pass confirm true to continue.");
        }

        var title = CurrentCueList().Title;
        ForgetCueListSource();
        ApplyCueList(CueListEditing.Empty(title));
        _cueListDirty = true;
        TrySaveConfig(showDialog: false);
        Log("Cleared the cue list.");
        return CueEditResult.Success("Cleared the cue list.", CurrentCueList());
    }

    internal CueEditResult AddCueForMcp(string text, int? at, string? time, string? duration)
    {
        var result = CueListEditing.AddCue(CurrentCueList(), text, at, time, duration);
        return ApplyEdit(result);
    }

    internal CueEditResult UpdateCueForMcp(
        int? index,
        double? order,
        string? text,
        bool hasTime,
        string? time,
        bool hasDuration,
        string? duration)
    {
        var result = CueListEditing.UpdateCue(CurrentCueList(), index, order, text, hasTime, time, hasDuration, duration);
        return ApplyEdit(result);
    }

    internal CueEditResult MoveCueForMcp(int from, int to)
    {
        var result = CueListEditing.MoveCue(CurrentCueList(), from, to);
        return ApplyEdit(result);
    }

    internal CueEditResult RemoveCueForMcp(int? index, double? order, bool confirm)
    {
        var result = CueListEditing.RemoveCue(CurrentCueList(), index, order, confirm);
        return ApplyEdit(result);
    }

    internal CueEditResult AddStepForMcp(int? index, double? order, bool alt, ActionStep step)
    {
        var result = CueListEditing.AddStep(CurrentCueList(), index, order, alt, step);
        return ApplyEdit(result);
    }

    internal CueEditResult RemoveStepForMcp(int? index, double? order, bool alt, int stepIndex)
    {
        var result = CueListEditing.RemoveStep(CurrentCueList(), index, order, alt, stepIndex);
        return ApplyEdit(result);
    }

    internal CueScriptSnapshot GetScriptForMcp()
    {
        var list = CurrentCueList();
        return new CueScriptSnapshot
        {
            Title = list.Title,
            Source = list.Source,
            Path = _reloadPath,
            Dirty = _cueListDirty,
            Items = list.Items,
            Json = CueListEditing.WriteFileJson(list)
        };
    }

    internal CueEditResult SaveScriptForMcp(string path, bool confirm)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return CueEditResult.Fail("Pass path, the .json file to write.");
        }

        string full;
        try
        {
            full = Path.GetFullPath(path.Trim());
        }
        catch (Exception ex)
        {
            return CueEditResult.Fail("That path is not valid: " + ex.Message);
        }

        if (File.Exists(full) && !confirm)
        {
            return CueEditResult.Fail("That file already exists. Pass confirm true to overwrite it.");
        }

        var list = CurrentCueList();
        try
        {
            var folder = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(full, CueListEditing.WriteFileJson(list));
        }
        catch (Exception ex)
        {
            return CueEditResult.Fail("Could not write " + full + ": " + ex.Message);
        }

        _reloadPath = full;
        _reloadPaste = null;
        _reloadWebUrl = null;
        _config.CueListPath = full;
        _cueListDirty = false;
        _loadedCues = new CueList(list.Title, full, list.Items);
        _sourceLabel.Text = list.Items.Count == 0
            ? "No cues loaded"
            : $"{list.Items.Count} cues · {full}";
        TrySaveConfig(showDialog: false);
        Log("Saved cue list to " + full + ".");
        return CueEditResult.Success("Saved " + list.Title + " to " + full + ".", CurrentCueList());
    }

    private CueEditResult ApplyEdit(CueEditResult result)
    {
        if (!result.Ok)
        {
            return result;
        }

        ApplyCueList(result.List);
        _cueListDirty = true;
        Log(result.Message);
        return result;
    }

    private void ForgetCueListSource()
    {
        _reloadPath = null;
        _reloadPaste = null;
        _reloadWebUrl = null;
        _config.CueListPath = null;
    }

    internal CueFlagResult SetAutoAdvanceForMcp(bool enabled)
    {
        _config.AutoAdvanceByTime = enabled;
        _lastAutoIndex = null;
        SetAutoAdvanceChecked(enabled);
        var saved = TrySaveConfig(showDialog: false);
        var message = enabled ? "Auto-advance by time is on." : "Auto-advance by time is off.";
        if (!saved)
        {
            message += " The change is live, but settings could not be saved.";
        }

        return new CueFlagResult { Ok = true, Enabled = _config.AutoAdvanceByTime, Message = message };
    }

    internal void RestartMcpHost()
    {
        StopMcpHost();
        if (!_config.McpEnabled)
        {
            Log("MCP server is off.");
            return;
        }

        try
        {
            var adapter = new CueScriptMcpAdapter(this);
            var server = new McpServer(
                adapter,
                adapter,
                serverVersion: CueScriptInfo.Version,
                instructions: CueScriptMcpTools.Instructions);
            _mcpHost = McpLoopbackHost.Start(server, _config.McpPort, _config.McpToken);
            var auth = string.IsNullOrWhiteSpace(_config.McpToken) ? "no token" : "bearer token required";
            Log("MCP listening on " + _mcpHost.Url + " (" + auth + ").");
        }
        catch (Exception ex)
        {
            Log("MCP server did not start: " + ex.Message);
        }
    }

    internal void StopMcpHost()
    {
        var host = _mcpHost;
        _mcpHost = null;
        host?.Dispose();
    }

    private void ShowCurrentRow()
    {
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

    private List<CueSessionItem> BuildItemViews()
    {
        var list = new List<CueSessionItem>(_session.Lines.Count);
        var cueOrdinal = 0;
        var cues = _loadedCues?.Items;
        for (var i = 0; i < _session.Lines.Count; i++)
        {
            var line = _session.Lines[i];
            CueItem? cue = null;
            if (line.Kind == ServiceLineKind.Item && cues is not null && cueOrdinal < cues.Count)
            {
                cue = cues[cueOrdinal++];
            }

            list.Add(new CueSessionItem
            {
                Index = i,
                Kind = line.Kind switch
                {
                    ServiceLineKind.Begin => "begin",
                    ServiceLineKind.End => "end",
                    _ => "item"
                },
                Order = cue?.Order,
                Text = line.Text,
                Time = cue?.Time,
                Duration = cue?.Duration,
                HasSteps = line.HasAction,
                HasAltSteps = line.HasAlt,
                IsCurrent = _session.CurrentIndex == i,
                Option = line.SelectedOption.ToString()
            });
        }

        return list;
    }

    private CueSessionItem? CurrentItemView()
    {
        if (_session.CurrentIndex is not int index)
        {
            return null;
        }

        var items = BuildItemViews();
        return index >= 0 && index < items.Count ? items[index] : null;
    }

    private int FindOrder(double wanted)
    {
        var cueOrdinal = 0;
        var cues = _loadedCues?.Items;
        for (var i = 0; i < _session.Lines.Count; i++)
        {
            if (_session.Lines[i].Kind != ServiceLineKind.Item)
            {
                continue;
            }

            var cue = cues is not null && cueOrdinal < cues.Count ? cues[cueOrdinal] : null;
            cueOrdinal++;
            if (cue is not null && (cue.Order.Equals(wanted) || Math.Abs(cue.Order - wanted) < 0.0000001))
            {
                return i;
            }
        }

        return -1;
    }
}
