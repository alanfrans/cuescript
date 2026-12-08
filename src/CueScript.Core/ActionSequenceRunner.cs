namespace CueScript;

public interface IActionStepExecutor
{
    Task RunObsAsync(ActionStep step, CancellationToken cancellationToken);

    Task OpenAsync(ActionStep step, CancellationToken cancellationToken);

    Task OpenAsync(ActionStep step, ServiceLine line, LineOption option, CancellationToken cancellationToken) =>
        OpenAsync(step, cancellationToken);

    Task RunPowerShellAsync(ActionStep step, ServiceLine line, LineOption option, CancellationToken cancellationToken);

    Task RunCameraAsync(ActionStep step, CancellationToken cancellationToken);

    Task RunMixerAsync(ActionStep step, CancellationToken cancellationToken);
}

/// <summary>
/// Runs an ordered list of steps on a background task. A failed step is logged
/// and the sequence continues. Callers should not cancel a sequence just because
/// the operator moved to another line — let it finish, as Stream Deck does.
/// </summary>
public sealed class ActionSequenceRunner
{
    private readonly IActionStepExecutor _executor;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public ActionSequenceRunner(
        IActionStepExecutor executor,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _delay = delay ?? Task.Delay;
    }

    public async Task RunAsync(
        IReadOnlyList<ActionStep> steps,
        ServiceLine line,
        LineOption option,
        Action<string> log,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(log);

        var runnable = steps.Where(step => step.IsRunnable).ToList();
        foreach (var skipped in steps.Where(step => step.Type == ActionStepType.Skipped))
        {
            log("Skipping imported step: " + skipped.Describe());
        }

        if (runnable.Count == 0)
        {
            return;
        }

        log($"Starting {option} sequence ({runnable.Count} step{(runnable.Count == 1 ? "" : "s")}) for: {line.Text}");
        for (var i = 0; i < runnable.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var step = runnable[i];
            log($"Step {i + 1}/{runnable.Count}: {step.Describe()}");
            try
            {
                switch (step.Type)
                {
                    case ActionStepType.Delay:
                        await _delay(TimeSpan.FromSeconds(Math.Max(0, step.Seconds)), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case ActionStepType.Obs:
                        await _executor.RunObsAsync(step, cancellationToken).ConfigureAwait(false);
                        break;
                    case ActionStepType.Open:
                        await _executor.OpenAsync(step, line, option, cancellationToken).ConfigureAwait(false);
                        break;
                    case ActionStepType.PowerShell:
                        await _executor.RunPowerShellAsync(step, line, option, cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case ActionStepType.Camera:
                        await _executor.RunCameraAsync(step, cancellationToken).ConfigureAwait(false);
                        break;
                    case ActionStepType.Mixer:
                        await _executor.RunMixerAsync(step, cancellationToken).ConfigureAwait(false);
                        break;
                }
            }
            catch (OperationCanceledException)
            {
                log("Sequence cancelled.");
                throw;
            }
            catch (Exception ex)
            {
                log($"Step {i + 1} failed: {ex.Message} (continuing)");
            }
        }

        log("Sequence finished.");
    }
}
