using System.Diagnostics;
using System.Text;
using CueScript;

namespace CueScript.App;

internal sealed class PowerShellScriptRunner
{
    public Task RunStepAsync(
        ActionStep step,
        ServiceLine line,
        string? applicationDirectory,
        string? configDirectory,
        Action<string> log,
        LineOption option,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(step);
        return RunCoreAsync(
            step.ScriptPath,
            step.Command,
            line,
            applicationDirectory,
            configDirectory,
            log,
            option,
            cancellationToken);
    }

    public Task RunAsync(
        ServiceLine line,
        string? applicationDirectory,
        string? configDirectory,
        Action<string> log,
        LineOption option = LineOption.Main,
        CancellationToken cancellationToken = default)
    {
        var mapping = line.Trigger?.Mapping;
        if (mapping is null)
        {
            return Task.CompletedTask;
        }

        string? scriptPath;
        string? command;
        if (option == LineOption.Alt)
        {
            scriptPath = mapping.AltScriptPath;
            command = mapping.AltCommand;
        }
        else
        {
            scriptPath = mapping.ScriptPath;
            command = mapping.Command;
        }

        return RunCoreAsync(
            scriptPath,
            command,
            line,
            applicationDirectory,
            configDirectory,
            log,
            option,
            cancellationToken);
    }

    private async Task RunCoreAsync(
        string? scriptPath,
        string? command,
        ServiceLine line,
        string? applicationDirectory,
        string? configDirectory,
        Action<string> log,
        LineOption option,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(scriptPath) && string.IsNullOrWhiteSpace(command))
        {
            return;
        }

        var count = option == LineOption.Alt ? line.AltRunCount : line.RunCount;
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");

        string description;
        if (!string.IsNullOrWhiteSpace(scriptPath))
        {
            var path = AppConfig.ResolveScriptPath(scriptPath, configDirectory, applicationDirectory);
            if (path is null || !File.Exists(path))
            {
                log($"Script not found for '{line.Text}' ({option}): {scriptPath}");
                return;
            }

            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(path);
            psi.WorkingDirectory = Path.GetDirectoryName(path) ?? applicationDirectory ?? Environment.CurrentDirectory;
            description = path;
        }
        else
        {
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(command!);
            psi.WorkingDirectory = configDirectory ?? applicationDirectory ?? Environment.CurrentDirectory;
            description = "inline command";
        }

        psi.Environment["CUESCRIPT_LINE"] = line.Text;
        psi.Environment["CUESCRIPT_TRIGGER"] = line.Trigger?.Word ?? string.Empty;
        psi.Environment["CUESCRIPT_COUNT"] = count.ToString();
        psi.Environment["CUESCRIPT_OPTION"] = option.ToString();
        ServiceEnvironment.Apply(psi.Environment, line, option);

        log($"Running {option} ({line.Trigger?.Word ?? "script"}, count {count}): {description}");

        try
        {
            using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var output = new StringBuilder();
            var errors = new StringBuilder();
            process.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    lock (output)
                    {
                        output.AppendLine(e.Data);
                    }
                }
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    lock (errors)
                    {
                        errors.AppendLine(e.Data);
                    }
                }
            };

            if (!process.Start())
            {
                log("Failed to start powershell.exe.");
                return;
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

            string stdout;
            string stderr;
            lock (output)
            {
                stdout = output.ToString().TrimEnd();
            }

            lock (errors)
            {
                stderr = errors.ToString().TrimEnd();
            }

            if (stdout.Length > 0)
            {
                log(stdout);
            }

            if (stderr.Length > 0)
            {
                log("ERROR: " + stderr);
            }

            if (process.ExitCode != 0)
            {
                log($"Script exited with code {process.ExitCode}.");
            }
            else
            {
                log("Script finished.");
            }
        }
        catch (OperationCanceledException)
        {
            log("Script wait was cancelled.");
        }
        catch (Exception ex)
        {
            log("Failed to run script: " + ex.Message);
        }
    }
}
