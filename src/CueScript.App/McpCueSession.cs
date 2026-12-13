using System.Text.Json;
using CueScript;

namespace CueScript.App;

/// <summary>Runs cue-list tool calls on the UI thread that owns the live form.</summary>
internal sealed class McpCueSession : ICueListSession
{
    private readonly MainForm _form;

    public McpCueSession(MainForm form) => _form = form;

    public CueSessionSnapshot Snapshot() => OnUi(_form.CaptureForMcp);

    public CueMoveResult MoveBy(int delta) => OnUi(() => _form.MoveForMcp(delta));

    public CueMoveResult GoTo(double? order, int? index) => OnUi(() => _form.GoToForMcp(order, index));

    public CueRunResult RunCurrent() => OnUi(_form.RunForMcp);

    public CueLoadResult Load(string? path, string? content) => OnUi(() => _form.LoadForMcp(path, content));

    public CueFlagResult SetAutoAdvance(bool enabled) => OnUi(() => _form.SetAutoAdvanceForMcp(enabled));

    public BoardZonesResult ListBoardZones() => OnUi(_form.ListBoardZonesForMcp);

    public BoardPressResult PressBoardZone(string name) => OnUi(() => _form.PressBoardZoneForMcp(name));

    public CameraListResult ListCameras() => OnUi(_form.ListCamerasForMcp);

    public CameraTypesResult ListCameraTypes() => OnUi(_form.ListCameraTypesForMcp);

    public CueEditResult NewScript(string? title, bool confirm) => OnUi(() => _form.NewScriptForMcp(title, confirm));

    public CueEditResult SetScriptTitle(string title) => OnUi(() => _form.SetScriptTitleForMcp(title));

    public CueEditResult ClearScript(bool confirm) => OnUi(() => _form.ClearScriptForMcp(confirm));

    public CueEditResult AddCue(string text, int? at, string? time, string? duration) =>
        OnUi(() => _form.AddCueForMcp(text, at, time, duration));

    public CueEditResult UpdateCue(
        int? index,
        double? order,
        string? text,
        bool hasTime,
        string? time,
        bool hasDuration,
        string? duration) =>
        OnUi(() => _form.UpdateCueForMcp(index, order, text, hasTime, time, hasDuration, duration));

    public CueEditResult MoveCue(int from, int to) => OnUi(() => _form.MoveCueForMcp(from, to));

    public CueEditResult RemoveCue(int? index, double? order, bool confirm) =>
        OnUi(() => _form.RemoveCueForMcp(index, order, confirm));

    public CueEditResult AddStep(int? index, double? order, bool alt, ActionStep step) =>
        OnUi(() => _form.AddStepForMcp(index, order, alt, step));

    public CueEditResult RemoveStep(int? index, double? order, bool alt, int stepIndex) =>
        OnUi(() => _form.RemoveStepForMcp(index, order, alt, stepIndex));

    public CueScriptSnapshot GetScript() => OnUi(_form.GetScriptForMcp);

    public CueEditResult SaveScript(string path, bool confirm) => OnUi(() => _form.SaveScriptForMcp(path, confirm));

    public CueRecordingResult KeepRecording() => OnUi(_form.KeepRecordingForMcp);

    public CueRecordingResult StopRecording() => OnUi(_form.StopRecordingForMcp);

    public async Task<CameraCommandResult> RunCameraAsync(ActionStep step, CancellationToken cancellationToken)
    {
        var cameras = OnUi(_form.SnapshotCamerasForMcp);
        var timeout = OnUi(_form.CameraTimeoutForMcp);
        try
        {
            await CameraClient.ExecuteAsync(
                step,
                cameras,
                _form.AppendLogFromBackground,
                cancellationToken,
                timeout).ConfigureAwait(false);
            var description = CameraProtocol.Describe(step);
            return CameraCommandResult.Success(description + ".", description);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return CameraCommandResult.Fail("The camera did not respond in time.");
        }
        catch (OperationCanceledException)
        {
            return CameraCommandResult.Fail("The camera command was cancelled.");
        }
        catch (Exception ex)
        {
            _form.AppendLogFromBackground("Camera MCP: " + ex.Message);
            return CameraCommandResult.Fail(ex.Message, CameraProtocol.Describe(step));
        }
    }

    private T OnUi<T>(Func<T> action)
    {
        if (_form.IsDisposed)
        {
            throw new ObjectDisposedException(nameof(MainForm));
        }

        if (_form.InvokeRequired)
        {
            return (T)_form.Invoke(action)!;
        }

        return action();
    }
}

/// <summary>App-side MCP tools and the cue-list resource, backed by <see cref="MainForm"/>.</summary>
internal sealed class CueScriptMcpAdapter : IMcpToolProvider, IMcpResourceProvider
{
    private readonly McpToolRegistry _tools;
    private readonly CueListResourceProvider _resources;

    public CueScriptMcpAdapter(MainForm form)
    {
        var session = new McpCueSession(form);
        _tools = CueScriptMcpTools.CreateRegistry(session);
        _resources = new CueListResourceProvider(session);
    }

    public IReadOnlyList<McpToolDefinition> ListTools() => _tools.ListTools();

    public Task<McpToolCallResult> CallToolAsync(string name, JsonElement arguments, CancellationToken cancellationToken) =>
        _tools.CallToolAsync(name, arguments, cancellationToken);

    public IReadOnlyList<McpResourceDefinition> ListResources() => _resources.ListResources();

    public Task<McpResourceReadResult> ReadAsync(string uri, CancellationToken cancellationToken) =>
        _resources.ReadAsync(uri, cancellationToken);
}
