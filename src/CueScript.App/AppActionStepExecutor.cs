using System.Diagnostics;
using CueScript;

namespace CueScript.App;

internal sealed class AppActionStepExecutor : IActionStepExecutor
{
    private readonly ObsClient _obs;
    private readonly PowerShellScriptRunner _runner;
    private readonly string? _applicationDirectory;
    private readonly string? _configDirectory;
    private readonly Action<string> _log;
    private readonly Func<AppConfig> _config;

    public AppActionStepExecutor(
        ObsClient obs,
        PowerShellScriptRunner runner,
        string? applicationDirectory,
        string? configDirectory,
        Action<string> log,
        Func<AppConfig> config)
    {
        _config = config;
        _obs = obs;
        _runner = runner;
        _applicationDirectory = applicationDirectory;
        _configDirectory = configDirectory;
        _log = log;
    }

    public Task RunObsAsync(ActionStep step, CancellationToken cancellationToken) =>
        _obs.ExecuteAsync(step, _log, cancellationToken);

    public Task OpenAsync(ActionStep step, CancellationToken cancellationToken) =>
        OpenAsync(step, null, LineOption.Main, cancellationToken);

    public Task OpenAsync(ActionStep step, ServiceLine? line, LineOption option, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(step.Path))
        {
            return Task.CompletedTask;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var info = OpenLaunch.CreateStartInfo(step.Path, step.Arguments);
        if (!info.UseShellExecute)
        {
            ServiceEnvironment.Apply(info.Environment, line, option);
        }
        _log(OpenLaunch.IsBatchFile(step.Path)
            ? $"Open batch: {step.Path} (working folder {info.WorkingDirectory})"
            : "Open: " + step.Path);
        try
        {
            // Stream Deck Open starts the file or program and continues; do not wait.
            _ = Process.Start(info);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Could not open “" + step.Path + "”: " + ex.Message, ex);
        }

        return Task.CompletedTask;
    }

    public Task RunPowerShellAsync(
        ActionStep step,
        ServiceLine line,
        LineOption option,
        CancellationToken cancellationToken) =>
        _runner.RunStepAsync(
            step,
            line,
            _applicationDirectory,
            _configDirectory,
            _log,
            option,
            cancellationToken);
    public Task RunCameraAsync(ActionStep step, CancellationToken cancellationToken) =>
        CameraClient.ExecuteAsync(
            step,
            _config().Cameras,
            _log,
            cancellationToken,
            TimeSpan.FromSeconds(_config().Timeouts.CameraHttpSeconds));

    public Task RunMixerAsync(ActionStep step, CancellationToken cancellationToken) =>
        MixerClient.ExecuteAsync(step, _config().Mixer, _log, cancellationToken, _config().Timeouts);
}
