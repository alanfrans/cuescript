using System.Diagnostics;
using System.Text;
using ObsScript;

namespace ObsScript.App;

internal sealed class PowerShellScriptRunner
{
    public async Task RunAsync(
        ServiceLine line,
        string? applicationDirectory,
        string? configDirectory,
        Action<string> log,
        CancellationToken cancellationToken = default)
    {
        var mapping = line.Trigger?.Mapping;
        if (mapping is null || !mapping.HasScript)
        {
            return;
        }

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
        if (!string.IsNullOrWhiteSpace(mapping.ScriptPath))
        {
            var path = AppConfig.ResolveScriptPath(mapping.ScriptPath, configDirectory, applicationDirectory);
            if (path is null || !File.Exists(path))
            {
                log($"Script not found for '{line.Text}': {mapping.ScriptPath}");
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
            psi.ArgumentList.Add(mapping.Command!);
            psi.WorkingDirectory = configDirectory ?? applicationDirectory ?? Environment.CurrentDirectory;
            description = "inline command";
        }

        psi.Environment["OBSSCRIPT_LINE"] = line.Text;
        psi.Environment["OBSSCRIPT_TRIGGER"] = mapping.Word;
        psi.Environment["OBSSCRIPT_COUNT"] = line.RunCount.ToString();

        log($"Running ({mapping.Word}, count {line.RunCount}): {description}");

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
