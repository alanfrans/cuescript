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
/// Pass that move as <c>leaveToken</c> instead. Only a Delay with
/// <see cref="ActionStep.EndEarlyOnLeave"/> watches it, and the remaining steps
/// then run immediately. Every other step ignores it.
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
        CancellationToken cancellationToken = default,
        CancellationToken leaveToken = default,
        Action<ActionStep, IReadOnlyList<ActionStep>>? afterStep = null)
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
                        if (await DelayEndedEarlyAsync(step, cancellationToken, leaveToken).ConfigureAwait(false))
                        {
                            log("Delay ended early: moved to another item");
                        }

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

                afterStep?.Invoke(step, runnable.GetRange(i + 1, runnable.Count - i - 1));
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

    /// <summary>
    /// Returns true when a flagged delay stopped because <paramref name="leaveToken"/>
    /// fired. Real cancellation still throws.
    /// </summary>
    private async Task<bool> DelayEndedEarlyAsync(
        ActionStep step,
        CancellationToken cancellationToken,
        CancellationToken leaveToken)
    {
        var duration = TimeSpan.FromSeconds(Math.Max(0, step.Seconds));
        if (!step.EndEarlyOnLeave)
        {
            await _delay(duration, cancellationToken).ConfigureAwait(false);
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (leaveToken.IsCancellationRequested)
        {
            return true;
        }

        if (!leaveToken.CanBeCanceled)
        {
            await _delay(duration, cancellationToken).ConfigureAwait(false);
            return false;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, leaveToken);
        try
        {
            await _delay(duration, linked.Token).ConfigureAwait(false);
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested
                                                 && leaveToken.IsCancellationRequested)
        {
            return true;
        }
    }
}
