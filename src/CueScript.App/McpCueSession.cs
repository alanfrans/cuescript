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
