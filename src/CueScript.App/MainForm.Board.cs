using CueScript;

namespace CueScript.App;

internal sealed partial class MainForm
{
    private string DefaultBoardPath() => Path.Combine(ConfigDirectory(), ImageBoardStore.DefaultFileName);

    private void RefreshBoardScripts() =>
        _boardView.SetScripts(BoardScripts.Names(_config.Triggers, _config.Begin, _config.End));

    private void LoadStartupBoard()
    {
        var configured = _config.ImageBoardPath;
        if (string.IsNullOrWhiteSpace(configured))
        {
            var fallback = DefaultBoardPath();
            _boardView.LoadStartup(File.Exists(fallback) ? fallback : null);
            return;
        }

        _boardView.LoadStartup(Path.IsPathRooted(configured) ? configured : Path.Combine(ConfigDirectory(), configured));
    }

    private void OnBoardPathChanged(string? path)
    {
        if (DemoMode || string.IsNullOrWhiteSpace(path) || string.Equals(_config.ImageBoardPath, path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _config.ImageBoardPath = path;
        TrySaveConfig(showDialog: false);
    }

    internal BoardPressResult StartBoardZone(BoardZone zone)
    {
        var word = zone.ScriptWord;
        if (string.IsNullOrWhiteSpace(word))
        {
            return BoardPressResult.Fail("Zone " + zone.Name + " has no script assigned.", zone.Name);
        }

        var match = BoardScripts.Find(_config.Triggers, _config.Begin, _config.End, word);
        if (match is null)
        {
            return BoardPressResult.Fail("Script " + word + " for zone " + zone.Name + " was not found in Settings.", zone.Name, word);
        }

        var steps = match.Mapping.GetEffectiveSteps();
        if (steps.Count == 0)
        {
            return BoardPressResult.Fail("Script " + word + " for zone " + zone.Name + " has no Main steps.", zone.Name, word);
        }

        var line = new ServiceLine(-1, zone.Name, match);
        _ = ExecuteStepsAsync(steps, line, LineOption.Main, CancellationToken.None);
        Log("Board zone " + zone.Name + " is running " + word + ".");
        return BoardPressResult.Started(zone.Name, word);
    }

    internal BoardZonesResult ListBoardZonesForMcp() => new()
    {
        ImagePath = _boardView.ResolvedImagePath,
        Zones = _boardView.Zones
            .Select(zone => new BoardZoneView { Name = zone.Name, ScriptWord = zone.ScriptWord, Rect = zone.Rect })
            .ToList()
    };

    internal BoardPressResult PressBoardZoneForMcp(string name)
    {
        var index = BoardZones.FindByName(_boardView.Zones, name);
        return index is int found
            ? StartBoardZone(_boardView.Zones[found])
            : BoardPressResult.Fail("No zone named " + name + " is on the image board.", name);
    }

    private string ConfigDirectory() => Path.GetDirectoryName(_config.LoadedFromPath) ?? _applicationDirectory;
}
