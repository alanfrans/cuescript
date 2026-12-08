using System.Diagnostics;

namespace ObsScript.Tests;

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
    public void Opening_sample_has_the_seven_church_steps_and_exact_bat_paths()
    {
        var trigger = AppConfig.OpeningTrigger();
        Assert.Equal("Opening", trigger.Word);
        Assert.Equal(7, trigger.Steps.Count);
        Assert.Equal("Front Camera", trigger.Steps[0].ObsScene);
        Assert.Equal(@"C:\camera\FrontCamPos0.bat", trigger.Steps[1].Path);
        Assert.Equal(3, trigger.Steps[2].Seconds);
        Assert.Equal("Front Camera", trigger.Steps[3].ObsScene);
        Assert.Equal(@"C:\camera\MainPos6.bat", trigger.Steps[4].Path);
        Assert.Equal(1, trigger.Steps[5].Seconds);
        Assert.Equal("Main Camera", trigger.Steps[6].ObsScene);
        Assert.Equal(ActionStepType.Open, trigger.Steps[1].Type);
        Assert.Equal(ActionStepType.Open, trigger.Steps[4].Type);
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
        var info = OpenLaunch.CreateStartInfo("https://bulletin.lpcc.us");
        Assert.Equal("https://bulletin.lpcc.us", info.FileName);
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
