using System.Diagnostics;

namespace CueScript.Tests;

public class ActionStepTests
{
    [Fact]
    public void Legacy_obs_and_script_migrate_to_two_main_steps()
    {
        var config = AppConfig.LoadFromJson("""
            {
              "triggers": [
                {
                  "word": "Song",
                  "obsAction": "SetCurrentProgramScene",
                  "obsScene": "Worship",
                  "scriptPath": "scripts/example-song.ps1"
                }
              ]
            }
            """);

        var trigger = config.Triggers[0];
        Assert.Equal(2, trigger.Steps.Count);
        Assert.Equal(ActionStepType.Obs, trigger.Steps[0].Type);
        Assert.Equal(ObsActionType.SetCurrentProgramScene, trigger.Steps[0].ObsAction);
        Assert.Equal("Worship", trigger.Steps[0].ObsScene);
        Assert.Equal(ActionStepType.PowerShell, trigger.Steps[1].Type);
        Assert.Equal("scripts/example-song.ps1", trigger.Steps[1].ScriptPath);
        Assert.True(trigger.HasObsAction);
        Assert.True(trigger.HasScript);
        Assert.True(trigger.HasAction);
    }

    [Fact]
    public void Legacy_alt_script_migrates_to_an_Alt_PowerShell_step()
    {
        var config = AppConfig.LoadFromJson("""
            {
              "triggers": [
                { "word": "Song", "scriptPath": "main.ps1", "altScriptPath": "scripts/example-alt.ps1" }
              ]
            }
            """);

        var trigger = config.Triggers[0];
        Assert.Single(trigger.AltSteps);
        Assert.Equal(ActionStepType.PowerShell, trigger.AltSteps[0].Type);
        Assert.Equal("scripts/example-alt.ps1", trigger.AltSteps[0].ScriptPath);
        Assert.True(trigger.HasAltScript);
        Assert.Equal("scripts/example-alt.ps1", trigger.AltScriptPath);
    }

    [Fact]
    public void Existing_steps_are_not_duplicated_when_legacy_fields_are_also_present()
    {
        var config = AppConfig.LoadFromJson("""
            {
              "triggers": [
                {
                  "word": "Song",
                  "obsAction": "SetCurrentProgramScene",
                  "obsScene": "Worship",
                  "scriptPath": "legacy.ps1",
                  "steps": [
                    { "type": "Open", "path": "c:\\camera\\frontcampos0.bat" }
                  ]
                }
              ]
            }
            """);

        Assert.Single(config.Triggers[0].Steps);
        Assert.Equal(ActionStepType.Open, config.Triggers[0].Steps[0].Type);
        Assert.Equal(@"c:\camera\frontcampos0.bat", config.Triggers[0].Steps[0].Path);
    }

    [Fact]
    public void Open_only_steps_count_as_an_action()
    {
        var trigger = new TriggerMapping
        {
            Word = "Opening",
            Steps = [AppConfig.OpenStep(@"c:\camera\frontcampos0.bat")]
        };
        Assert.True(trigger.HasAction);
        Assert.False(trigger.HasScript);
        Assert.False(trigger.HasObsAction);
    }

    [Fact]
    public void OpenLaunch_runs_bat_files_with_cmd_and_the_bat_folder()
    {
        var info = OpenLaunch.CreateStartInfo(@"c:\camera\frontcampos0.bat");
        Assert.Equal("cmd.exe", info.FileName);
        Assert.Equal(@" /c ""c:\camera\frontcampos0.bat""", " " + info.Arguments);
        Assert.Equal(@"c:\camera", info.WorkingDirectory, ignoreCase: true);
        Assert.False(info.UseShellExecute);
        Assert.True(info.CreateNoWindow);
        Assert.Equal(ProcessWindowStyle.Hidden, info.WindowStyle);

        var withArgs = OpenLaunch.CreateStartInfo(@"c:\camera\MainPos6.bat", "/preset 6");
        Assert.Contains(@"c:\camera\MainPos6.bat", withArgs.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/preset 6", withArgs.Arguments, StringComparison.Ordinal);
        Assert.Equal(@"c:\camera", withArgs.WorkingDirectory, ignoreCase: true);
    }

    [Fact]
    public void OpenLaunch_uses_ShellExecute_for_urls()
    {
        var info = OpenLaunch.CreateStartInfo("https://example.invalid/page");
        Assert.Equal("https://example.invalid/page", info.FileName);
        Assert.True(info.UseShellExecute);
        Assert.True(string.IsNullOrEmpty(info.WorkingDirectory));
    }

    [Fact]
    public async Task Runner_executes_steps_in_order_including_decimal_delays()
    {
        var delays = new List<TimeSpan>();
        var executed = new List<string>();
        var executor = new RecordingExecutor(executed);
        var runner = new ActionSequenceRunner(executor, (delay, _) =>
        {
            delays.Add(delay);
            executed.Add("delay:" + delay.TotalSeconds.ToString("0.###"));
            return Task.CompletedTask;
        });

        var steps = new List<ActionStep>
        {
            AppConfig.SceneStep("turn to audience cam"),
            AppConfig.OpenStep(@"c:\camera\frontcampos0.bat"),
            AppConfig.DelayStep(3),
            AppConfig.SceneStep("turn to audience cam"),
            AppConfig.OpenStep(@"c:\camera\MainPos6.bat"),
            AppConfig.DelayStep(1.5),
            AppConfig.SceneStep("Speaker")
        };
        var line = new ServiceLine(0, "Opening");
        await runner.RunAsync(steps, line, LineOption.Main, _ => { });

        Assert.Equal(
            new[]
            {
                "obs:turn to audience cam",
                @"open:c:\camera\frontcampos0.bat",
                "delay:3",
                "obs:turn to audience cam",
                @"open:c:\camera\MainPos6.bat",
                "delay:1.5",
                "obs:Speaker"
            },
            executed);
        Assert.Equal(TimeSpan.FromSeconds(3), delays[0]);
        Assert.Equal(TimeSpan.FromSeconds(1.5), delays[1]);
    }

    [Fact]
    public async Task Runner_logs_a_failed_step_and_continues()
    {
        var executed = new List<string>();
        var logs = new List<string>();
        var executor = new RecordingExecutor(executed, failOpen: true);
        var runner = new ActionSequenceRunner(executor, (_, _) => Task.CompletedTask);
        var steps = new List<ActionStep>
        {
            AppConfig.SceneStep("A"),
            AppConfig.OpenStep(@"c:\camera\frontcampos0.bat"),
            AppConfig.SceneStep("B")
        };

        await runner.RunAsync(steps, new ServiceLine(0, "Opening"), LineOption.Main, logs.Add);

        Assert.Equal(new[] { "obs:A", "obs:B" }, executed);
        Assert.Contains(logs, line => line.Contains("failed", StringComparison.OrdinalIgnoreCase)
                                      && line.Contains("continuing", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(logs, line => line.Contains("Sequence finished", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Flagged_delay_ends_when_leave_is_signaled_and_later_steps_run()
    {
        var executed = new List<string>();
        var logs = new List<string>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var leave = new CancellationTokenSource();
        using var unblock = new CancellationTokenSource();
        var runner = new ActionSequenceRunner(new RecordingExecutor(executed), async (_, token) =>
        {
            entered.TrySetResult();
            await WaitUntilCanceled(token, unblock.Token);
        });

        var run = runner.RunAsync(
            ChoirSteps(endEarly: true),
            new ServiceLine(0, "Choir"),
            LineOption.Main,
            logs.Add,
            leaveToken: leave.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            leave.Cancel();
            await run.WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally
        {
            unblock.Cancel();
        }

        Assert.Equal(new[] { "open:start-record", "open:stop-record" }, executed);
        Assert.Contains(logs, line => line.Contains("Delay ended early: moved to another item", StringComparison.Ordinal));
        Assert.Contains(logs, line => line.Contains("ends early if you move on", StringComparison.Ordinal));
        Assert.Contains(logs, line => line.Contains("Sequence finished", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains("Sequence cancelled", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unflagged_delay_ignores_leave_and_the_next_step_waits()
    {
        var executed = new List<string>();
        var logs = new List<string>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var leave = new CancellationTokenSource();
        CancellationToken seen = default;
        var runner = new ActionSequenceRunner(new RecordingExecutor(executed), (_, token) =>
        {
            seen = token;
            entered.TrySetResult();
            return release.Task;
        });

        var run = runner.RunAsync(
            ChoirSteps(endEarly: false),
            new ServiceLine(0, "Choir"),
            LineOption.Main,
            logs.Add,
            leaveToken: leave.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            leave.Cancel();
            await Task.Delay(50);
            Assert.False(seen.IsCancellationRequested);
            Assert.Equal(new[] { "open:start-record" }, executed);
            release.TrySetResult();
            await run.WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally
        {
            release.TrySetResult();
        }

        Assert.Equal(new[] { "open:start-record", "open:stop-record" }, executed);
        Assert.DoesNotContain(logs, line => line.Contains("ended early", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Flagged_delay_ends_immediately_when_leave_is_already_signaled()
    {
        var executed = new List<string>();
        var logs = new List<string>();
        using var leave = new CancellationTokenSource();
        leave.Cancel();
        using var unblock = new CancellationTokenSource();
        var runner = new ActionSequenceRunner(new RecordingExecutor(executed), (_, token) => WaitUntilCanceled(token, unblock.Token));

        try
        {
            await runner.RunAsync(
                    ChoirSteps(endEarly: true),
                    new ServiceLine(0, "Choir"),
                    LineOption.Main,
                    logs.Add,
                    leaveToken: leave.Token)
                .WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally
        {
            unblock.Cancel();
        }

        Assert.Equal(new[] { "open:start-record", "open:stop-record" }, executed);
        Assert.Contains(logs, line => line.Contains("Delay ended early: moved to another item", StringComparison.Ordinal));
        Assert.Contains(logs, line => line.Contains("Sequence finished", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Flagged_delay_waits_when_the_operator_stays_on_the_item()
    {
        var executed = new List<string>();
        var logs = new List<string>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var leave = new CancellationTokenSource();
        var runner = new ActionSequenceRunner(new RecordingExecutor(executed), (_, token) =>
        {
            entered.TrySetResult();
            return release.Task.WaitAsync(token);
        });

        var run = runner.RunAsync(
            ChoirSteps(endEarly: true),
            new ServiceLine(0, "Choir"),
            LineOption.Main,
            logs.Add,
            leaveToken: leave.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            await Task.Delay(50);
            Assert.Equal(new[] { "open:start-record" }, executed);
            release.TrySetResult();
            await run.WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally
        {
            release.TrySetResult();
        }

        Assert.Equal(new[] { "open:start-record", "open:stop-record" }, executed);
        Assert.DoesNotContain(logs, line => line.Contains("ended early", StringComparison.OrdinalIgnoreCase));
        Assert.False(leave.IsCancellationRequested);
    }

    [Fact]
    public async Task Real_cancel_during_a_flagged_delay_still_throws()
    {
        var executed = new List<string>();
        var logs = new List<string>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancel = new CancellationTokenSource();
        using var leave = new CancellationTokenSource();
        using var unblock = new CancellationTokenSource();
        var runner = new ActionSequenceRunner(new RecordingExecutor(executed), async (_, token) =>
        {
            entered.TrySetResult();
            await WaitUntilCanceled(token, unblock.Token);
        });

        var run = runner.RunAsync(
            ChoirSteps(endEarly: true),
            new ServiceLine(0, "Choir"),
            LineOption.Main,
            logs.Add,
            cancel.Token,
            leave.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        }
        finally
        {
            unblock.Cancel();
        }

        Assert.Equal(new[] { "open:start-record" }, executed);
        Assert.Contains(logs, line => line.Contains("Sequence cancelled.", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains("ended early", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(logs, line => line.Contains("Sequence finished", StringComparison.Ordinal));
    }

    [Fact]
    public void Delay_end_early_round_trips_and_old_configs_stay_unchanged()
    {
        var flagged = new ActionStep { Type = ActionStepType.Delay, Seconds = 300, EndEarlyOnLeave = true };
        Assert.Equal("Delay 300 seconds (ends early if you move on)", flagged.Describe());
        Assert.Equal("Delay 1 second (ends early if you move on)",
            new ActionStep { Type = ActionStepType.Delay, Seconds = 1, EndEarlyOnLeave = true }.Describe());
        Assert.Equal("Delay 300 seconds", new ActionStep { Type = ActionStepType.Delay, Seconds = 300 }.Describe());

        var clone = flagged.Clone();
        Assert.True(clone.EndEarlyOnLeave);
        Assert.Equal(300, clone.Seconds);
        Assert.NotSame(flagged, clone);

        var config = new AppConfig
        {
            Triggers =
            [
                new TriggerMapping { Word = "Choir", Steps = [flagged] },
                new TriggerMapping { Word = "Prayer", Steps = [new ActionStep { Type = ActionStepType.Delay, Seconds = 4 }] }
            ]
        };
        var json = config.ToJson();
        Assert.Contains("\"endEarlyOnLeave\": true", json, StringComparison.Ordinal);
        Assert.Equal(1, CountOf(json, "endEarlyOnLeave"));

        var loaded = AppConfig.LoadFromJson(json);
        Assert.True(loaded.Triggers[0].Steps[0].EndEarlyOnLeave);
        Assert.Equal(300, loaded.Triggers[0].Steps[0].Seconds);
        Assert.False(loaded.Triggers[1].Steps[0].EndEarlyOnLeave);

        var old = AppConfig.LoadFromJson("""
            {
              "triggers": [
                { "word": "Choir", "steps": [ { "type": "Delay", "seconds": 300 } ] }
              ]
            }
            """);
        Assert.False(old.Triggers[0].Steps[0].EndEarlyOnLeave);
        Assert.Equal(300, old.Triggers[0].Steps[0].Seconds);
        Assert.Equal("Delay 300 seconds", old.Triggers[0].Steps[0].Describe());

        var explicitFalse = AppConfig.LoadFromJson("""
            {
              "triggers": [
                { "word": "Choir", "steps": [ { "type": "Delay", "seconds": 2, "endEarlyOnLeave": false } ] }
              ]
            }
            """);
        Assert.False(explicitFalse.Triggers[0].Steps[0].EndEarlyOnLeave);
        Assert.DoesNotContain("endEarlyOnLeave", explicitFalse.ToJson(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Exported_scripts_keep_the_full_delay_and_note_that_early_end_is_inside_the_app()
    {
        var cameras = Array.Empty<CameraDevice>();
        var flagged = new ActionStep { Type = ActionStepType.Delay, Seconds = 300, EndEarlyOnLeave = true };
        var fractional = new ActionStep { Type = ActionStepType.Delay, Seconds = 1.5, EndEarlyOnLeave = true };
        var plain = new ActionStep { Type = ActionStepType.Delay, Seconds = 4 };
        const string note = "In CueScript this delay ends early if you move to another item. A standalone script always waits the full time.";

        var bat = ScriptExporter.BuildBatch([flagged], cameras, includeLogin: false);
        Assert.Contains("timeout /t 300 /nobreak >nul", bat);
        Assert.Contains("REM " + note, bat);
        Assert.True(bat.IndexOf("REM " + note, StringComparison.Ordinal) < bat.IndexOf("timeout /t 300", StringComparison.Ordinal));

        var fractionalBat = ScriptExporter.BuildBatch([fractional], cameras, includeLogin: false);
        Assert.Contains("Start-Sleep -Seconds 1.5", fractionalBat);
        Assert.Contains("REM " + note, fractionalBat);

        var plainBat = ScriptExporter.BuildBatch([plain], cameras, includeLogin: false);
        Assert.Contains("timeout /t 4 /nobreak >nul", plainBat);
        Assert.DoesNotContain("CueScript this delay", plainBat);

        var ps = ScriptExporter.BuildPowerShell([flagged, plain], cameras, mixer: null, includeLogin: false);
        Assert.Contains("Start-Sleep -Seconds 300", ps);
        Assert.Contains("Start-Sleep -Seconds 4", ps);
        Assert.Contains("# " + note, ps);
        Assert.Equal(1, CountOf(ps, "CueScript this delay"));
    }

    private static List<ActionStep> ChoirSteps(bool endEarly) =>
    [
        AppConfig.OpenStep("start-record"),
        new ActionStep { Type = ActionStepType.Delay, Seconds = 300, EndEarlyOnLeave = endEarly },
        AppConfig.OpenStep("stop-record")
    ];

    private static async Task WaitUntilCanceled(CancellationToken token, CancellationToken unblock)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, unblock);
        await Task.Delay(Timeout.Infinite, linked.Token);
    }

    private static int CountOf(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private sealed class RecordingExecutor : IActionStepExecutor
    {
        private readonly List<string> _executed;
        private readonly bool _failOpen;

        public RecordingExecutor(List<string> executed, bool failOpen = false)
        {
            _executed = executed;
            _failOpen = failOpen;
        }

        public Task RunObsAsync(ActionStep step, CancellationToken cancellationToken)
        {
            _executed.Add("obs:" + step.ObsScene);
            return Task.CompletedTask;
        }

        public Task OpenAsync(ActionStep step, CancellationToken cancellationToken)
        {
            if (_failOpen)
            {
                throw new InvalidOperationException("open failed");
            }

            _executed.Add("open:" + step.Path);
            return Task.CompletedTask;
        }

        public Task RunPowerShellAsync(
            ActionStep step,
            ServiceLine line,
            LineOption option,
            CancellationToken cancellationToken)
        {
            _executed.Add("ps:" + (step.ScriptPath ?? step.Command));
            return Task.CompletedTask;
        }

        public Task RunCameraAsync(ActionStep step, CancellationToken cancellationToken)
        {
            _executed.Add("camera:" + step.Describe());
            return Task.CompletedTask;
        }

        public Task RunMixerAsync(ActionStep step, CancellationToken cancellationToken)
        {
            _executed.Add("mixer:" + step.Describe());
            return Task.CompletedTask;
        }
    }
}
