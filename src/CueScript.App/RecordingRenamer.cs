using CueScript;

namespace CueScript.App;

/// <summary>
/// Renames OBS recordings after the service item that was selected when the recording started.
/// Listens to RecordStateChanged, retries while the file is locked, and also renames a remuxed
/// .mp4 sibling if one appears (harmless when OBS records straight to MP4).
/// </summary>
internal sealed class RecordingRenamer
{
    private readonly ObsClient _obs;
    private readonly Func<AppConfig> _config;
    private readonly Func<RecordingItem?> _currentItem;
    private readonly Action<string> _log;
    private readonly object _gate = new();

    private RecordingItem? _startedItem;
    private DateTime _startedAt;
    private bool _recording;

    public string? LastRecordingPath { get; private set; }

    public RecordingRenamer(ObsClient obs, Func<AppConfig> config, Func<RecordingItem?> currentItem, Action<string> log)
    {
        _obs = obs;
        _config = config;
        _currentItem = currentItem;
        _log = log;
        _obs.RecordStateChanged += OnRecordStateChanged;
    }

    private void OnRecordStateChanged(RecordStateEvent e)
    {
        if (RecordingNaming.IsStarted(e.OutputState))
        {
            lock (_gate)
            {
                _recording = true;
                _startedAt = DateTime.Now;
                _startedItem = _currentItem();
            }

            _log("OBS recording started. It will be named after: " + (_startedItem?.Item ?? "(nothing selected)"));
            return;
        }

        if (!RecordingNaming.IsStopped(e.OutputState))
        {
            return;
        }

        RecordingItem? item;
        DateTime startedAt;
        lock (_gate)
        {
            if (!_recording)
            {
                return;
            }

            _recording = false;
            item = _startedItem;
            startedAt = _startedAt;
        }

        var config = _config();
        if (!config.NameRecordings)
        {
            if (!string.IsNullOrWhiteSpace(e.OutputPath))
            {
                LastRecordingPath = e.OutputPath;
            }

            _log("OBS recording stopped. Naming recordings after the service item is off.");
            return;
        }

        if (item is null)
        {
            _log("OBS recording stopped, but no service item was selected when it started. Not renaming.");
            return;
        }

        _ = Task.Run(() => RenameAsync(e.OutputPath, item, startedAt, config.RecordingNameFormat, config.Timeouts));
    }

    private async Task RenameAsync(string? outputPath, RecordingItem item, DateTime startedAt, string format, TimeoutSettings? timeouts)
    {
        var limits = timeouts ?? new TimeoutSettings();
        var fileTimeout = TimeSpan.FromSeconds(limits.RecordingFileSeconds);
        var poll = TimeSpan.FromMilliseconds(limits.RecordingPollMilliseconds);
        var remuxPoll = TimeSpan.FromMilliseconds(limits.RecordingRemuxPollMilliseconds);
        var remuxWatch = TimeSpan.FromSeconds(limits.RecordingRemuxWatchSeconds);
        try
        {
            var source = outputPath;
            if (string.IsNullOrWhiteSpace(source) || !await WaitForFileAsync(source, fileTimeout, poll).ConfigureAwait(false))
            {
                source = await FindNewestRecordingAsync(startedAt).ConfigureAwait(false);
            }

            if (string.IsNullOrWhiteSpace(source) || !File.Exists(source))
            {
                _log("Could not find the recording file to rename.");
                return;
            }

            var directory = Path.GetDirectoryName(source) ?? string.Empty;
            var extension = Path.GetExtension(source);
            var baseName = RecordingNaming.FormatName(format, item, startedAt);
            var target = RecordingNaming.UniquePath(directory, baseName, extension, File.Exists);
            if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
            {
                LastRecordingPath = source;
                return;
            }

            if (await MoveWithRetryAsync(source, target, fileTimeout, poll).ConfigureAwait(false))
            {
                LastRecordingPath = target;
                _log("Renamed recording: " + Path.GetFileName(source) + " → " + Path.GetFileName(target));
                await WatchRemuxAsync(source, target, remuxWatch, remuxPoll, fileTimeout, poll).ConfigureAwait(false);
            }
            else
            {
                _log("Could not rename recording (file stayed locked): " + source);
            }
        }
        catch (Exception ex)
        {
            _log("Recording rename failed: " + ex.Message);
        }
    }

    private static async Task<bool> WaitForFileAsync(string path, TimeSpan timeout, TimeSpan poll)
    {
        var end = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < end)
        {
            if (File.Exists(path))
            {
                return true;
            }

            await Task.Delay(poll).ConfigureAwait(false);
        }

        return File.Exists(path);
    }

    private static async Task<bool> MoveWithRetryAsync(string source, string target, TimeSpan timeout, TimeSpan poll)
    {
        var end = DateTime.UtcNow + timeout;
        while (true)
        {
            try
            {
                File.Move(source, target);
                return true;
            }
            catch (IOException) when (DateTime.UtcNow < end)
            {
                await Task.Delay(poll).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException) when (DateTime.UtcNow < end)
            {
                await Task.Delay(poll).ConfigureAwait(false);
            }
        }
    }

    private async Task<string?> FindNewestRecordingAsync(DateTime startedAt)
    {
        try
        {
            var directory = await _obs.GetRecordDirectoryAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return null;
            }

            var newest = new DirectoryInfo(directory)
                .GetFiles()
                .Where(f => f.CreationTime >= startedAt.AddSeconds(-5) || f.LastWriteTime >= startedAt.AddSeconds(-5))
                .OrderByDescending(f => f.LastWriteTime)
                .FirstOrDefault();
            if (newest is not null)
            {
                _log("Using newest recording in " + directory + ": " + newest.Name);
            }

            return newest?.FullName;
        }
        catch (Exception ex)
        {
            _log("Could not look up the recording folder: " + ex.Message);
            return null;
        }
    }

    /// <summary>If OBS remuxes the recording to mp4 with the same base name, rename that file too.</summary>
    private async Task WatchRemuxAsync(
        string originalSource,
        string renamedTarget,
        TimeSpan watch,
        TimeSpan remuxPoll,
        TimeSpan fileTimeout,
        TimeSpan poll)
    {
        var extension = Path.GetExtension(originalSource);
        if (string.Equals(extension, ".mp4", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var directory = Path.GetDirectoryName(originalSource) ?? string.Empty;
        var sibling = Path.Combine(directory, Path.GetFileNameWithoutExtension(originalSource) + ".mp4");
        var end = DateTime.UtcNow + watch;
        while (DateTime.UtcNow < end)
        {
            if (File.Exists(sibling))
            {
                var targetDirectory = Path.GetDirectoryName(renamedTarget) ?? directory;
                var mp4Target = RecordingNaming.UniquePath(
                    targetDirectory,
                    Path.GetFileNameWithoutExtension(renamedTarget),
                    ".mp4",
                    File.Exists);
                if (await MoveWithRetryAsync(sibling, mp4Target, fileTimeout, poll).ConfigureAwait(false))
                {
                    LastRecordingPath = mp4Target;
                    _log("Renamed remuxed recording: " + Path.GetFileName(sibling) + " → " + Path.GetFileName(mp4Target));
                }

                return;
            }

            await Task.Delay(remuxPoll).ConfigureAwait(false);
        }
    }
}
