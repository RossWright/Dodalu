using Avalonia.Threading;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed class ProjectStateWatcherController : IDisposable
{
    private readonly DodaluProjectService _projects;
    private readonly Action<Func<Task>> _scheduleUiWork;
    private readonly TimeSpan _reloadDelay;
    private readonly object _watcherGate = new();
    private readonly List<FileSystemWatcher> _watchers = [];
    private CancellationTokenSource? _reloadDebounce;
    private DateTimeOffset _suppressReloadsUntil = DateTimeOffset.MinValue;
    private bool _disposed;

    public ProjectStateWatcherController(DodaluProjectService projects)
        : this(
            projects,
            work => Dispatcher.UIThread.Post(async () => await work()),
            TimeSpan.FromMilliseconds(150))
    {
    }

    public ProjectStateWatcherController(
        DodaluProjectService projects,
        Action<Func<Task>> scheduleUiWork,
        TimeSpan reloadDelay)
    {
        _projects = projects;
        _scheduleUiWork = scheduleUiWork;
        _reloadDelay = reloadDelay;
    }

    public string? ProjectRoot { get; private set; }

    public event EventHandler<ProjectStateReloadedEventArgs>? StateReloaded;

    /// <summary>
    /// Ignore file-watcher reloads for a short window after this window writes dodalu.json
    /// (so local saves / undo are not treated as foreign edits).
    /// </summary>
    public void SuppressReloadsFor(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            return;
        }

        var until = DateTimeOffset.UtcNow.Add(duration);
        lock (_watcherGate)
        {
            if (until > _suppressReloadsUntil)
            {
                _suppressReloadsUntil = until;
            }
        }
    }

    /// <summary>
    /// Replace the suppress deadline (used to end a long live-edit suppress window).
    /// </summary>
    public void SuppressReloadsUntil(DateTimeOffset untilUtc)
    {
        lock (_watcherGate)
        {
            _suppressReloadsUntil = untilUtc;
        }
    }

    public void WatchProject(string projectRoot, IEnumerable<string>? alsoWatchDirectories = null)
    {
        ThrowIfDisposed();
        StopWatching();
        ProjectRoot = projectRoot;

        if (!Directory.Exists(projectRoot))
        {
            return;
        }

        AddWatcher(projectRoot);
        AddNotesWatcher(projectRoot);
        if (alsoWatchDirectories is null)
        {
            return;
        }

        foreach (var directory in alsoWatchDirectories)
        {
            if (string.IsNullOrWhiteSpace(directory)
                || !Directory.Exists(directory)
                || string.Equals(
                    Path.GetFullPath(directory),
                    Path.GetFullPath(projectRoot),
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            AddWatcher(directory);
        }
    }

    private void AddWatcher(string directory)
    {
        var watcher = new FileSystemWatcher(directory)
        {
            Filter = "*.json",
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
        };
        FileSystemEventHandler changed = (_, args) =>
        {
            if (IsBoardFile(args.Name))
            {
                QueueReload();
            }
        };
        RenamedEventHandler renamed = (_, args) =>
        {
            if (IsBoardFile(args.Name) || IsBoardFile(args.OldName))
            {
                QueueReload();
            }
        };
        watcher.Changed += changed;
        watcher.Created += changed;
        watcher.Renamed += renamed;
        watcher.EnableRaisingEvents = true;
        _watchers.Add(watcher);
    }

    private void AddNotesWatcher(string projectRoot)
    {
        var watcher = new FileSystemWatcher(projectRoot)
        {
            Filter = $"*{CardNotesRules.FileSuffix}",
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
        };
        FileSystemEventHandler changed = (_, _) => QueueReload();
        RenamedEventHandler renamed = (_, _) => QueueReload();
        watcher.Changed += changed;
        watcher.Created += changed;
        watcher.Deleted += changed;
        watcher.Renamed += renamed;
        watcher.EnableRaisingEvents = true;
        _watchers.Add(watcher);
    }

    private static bool IsBoardFile(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var file = Path.GetFileName(name);
        return string.Equals(file, DodaluBoardStore.ContentFileName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(file, DodaluLookStore.LookFileName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(file, DodaluWorkStore.WorkFileName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(file, ProjectShellSessionService.FileName, StringComparison.OrdinalIgnoreCase);
    }

    public void ClearProject()
    {
        StopWatching();
        ProjectRoot = null;
    }

    public async Task ReloadCurrentProjectAsync()
    {
        var projectRoot = ProjectRoot;
        if (_disposed || string.IsNullOrWhiteSpace(projectRoot))
        {
            return;
        }

        try
        {
            var state = await _projects.LoadStateAsync(projectRoot);
            _scheduleUiWork(async () =>
            {
                if (_disposed || !string.Equals(ProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                StateReloaded?.Invoke(this, new ProjectStateReloadedEventArgs(projectRoot, state));
                await Task.CompletedTask;
            });
        }
        catch
        {
            // The file may be mid-write; the next file watcher event handles it.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopWatching();
    }

    private void QueueReload()
    {
        if (_disposed)
        {
            return;
        }

        CancellationTokenSource debounce;
        lock (_watcherGate)
        {
            _reloadDebounce?.Cancel();
            _reloadDebounce?.Dispose();
            _reloadDebounce = new CancellationTokenSource();
            debounce = _reloadDebounce;
        }

        _ = DebouncedReloadAsync(debounce.Token);
    }

    private async Task DebouncedReloadAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Wait out local-write suppress so late FS events still coalesce into one
            // reload afterward (skipped by the UI if the loaded state matches).
            while (true)
            {
                TimeSpan delay;
                lock (_watcherGate)
                {
                    var suppressRemaining = _suppressReloadsUntil - DateTimeOffset.UtcNow;
                    delay = suppressRemaining > TimeSpan.Zero
                        ? suppressRemaining + _reloadDelay
                        : _reloadDelay;
                }

                await Task.Delay(delay, cancellationToken);

                lock (_watcherGate)
                {
                    if (DateTimeOffset.UtcNow < _suppressReloadsUntil)
                    {
                        continue;
                    }
                }

                await ReloadCurrentProjectAsync();
                return;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void StopWatching()
    {
        lock (_watcherGate)
        {
            _reloadDebounce?.Cancel();
            _reloadDebounce?.Dispose();
            _reloadDebounce = null;
        }

        foreach (var watcher in _watchers)
        {
            watcher.Dispose();
        }

        _watchers.Clear();
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}

public sealed class ProjectStateReloadedEventArgs : EventArgs
{
    public ProjectStateReloadedEventArgs(string projectRoot, DodaluState state)
    {
        ProjectRoot = projectRoot;
        State = state;
    }

    public string ProjectRoot { get; }
    public DodaluState State { get; }
}
