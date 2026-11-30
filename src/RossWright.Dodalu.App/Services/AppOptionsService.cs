using RossWright.MetalOculus.Avalonia;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services.Shell;

namespace RossWright.Dodalu.App.Services;

public sealed class AppOptionsService
{
    private readonly RecentFolderService _store;
    private readonly IRecentProjectsShellList _shellList;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private AppSettings _current = new();
    private bool _loaded;

    public AppOptionsService(RecentFolderService store, IRecentProjectsShellList shellList)
    {
        _store = store;
        _shellList = shellList;
    }

    public AppSettings Current => Clone(_current);

    public async Task LoadAsync()
    {
        await _gate.WaitAsync();
        try
        {
            _current = Normalize(await _store.LoadAsync());
            _loaded = true;
            await _store.SaveAsync(_current);
            PublishShellList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            return;
        }

        await LoadAsync();
    }

    /// <summary>
    /// Ensures <paramref name="folder"/> is in the catalog (append if new) and
    /// records last-access time. Never reorders existing catalog entries.
    /// </summary>
    public async Task EnrollKnownBoardAsync(string folder)
    {
        await EnsureLoadedAsync();
        await _gate.WaitAsync();
        try
        {
            var path = NormalizePath(folder);
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            if (!ContainsPath(_current.KnownBoards, path))
            {
                _current.KnownBoards.Add(path);
            }

            _current.BoardLastAccessUtc[path] = DateTimeOffset.UtcNow;
            await _store.SaveAsync(_current);
            PublishShellList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveKnownBoardAsync(string folder)
    {
        await EnsureLoadedAsync();
        await _gate.WaitAsync();
        try
        {
            RemovePath(_current.KnownBoards, folder);
            RemoveAccessEntry(_current.BoardLastAccessUtc, folder);
            await _store.SaveAsync(_current);
            PublishShellList();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Replaces a catalog path in place (same slot) and remaps last-access time.
    /// </summary>
    public async Task ReplaceKnownBoardPathAsync(string previousFolder, string nextFolder)
    {
        await EnsureLoadedAsync();
        await _gate.WaitAsync();
        try
        {
            var previous = NormalizePath(previousFolder);
            var next = NormalizePath(nextFolder);
            if (string.IsNullOrWhiteSpace(previous) || string.IsNullOrWhiteSpace(next))
            {
                return;
            }

            if (string.Equals(previous, next, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            DateTimeOffset? access = null;
            if (_current.BoardLastAccessUtc.TryGetValue(previous, out var previousAccess)
                || (FindCanonicalPath(_current.KnownBoards, previous) is { } canonical
                    && _current.BoardLastAccessUtc.TryGetValue(canonical, out previousAccess)))
            {
                access = previousAccess;
            }

            var replaced = false;
            for (var i = 0; i < _current.KnownBoards.Count; i++)
            {
                if (!string.Equals(_current.KnownBoards[i], previous, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (ContainsPath(_current.KnownBoards, next)
                    && !string.Equals(_current.KnownBoards[i], next, StringComparison.OrdinalIgnoreCase))
                {
                    _current.KnownBoards.RemoveAt(i);
                }
                else
                {
                    _current.KnownBoards[i] = next;
                    replaced = true;
                }

                break;
            }

            if (!replaced && !ContainsPath(_current.KnownBoards, next))
            {
                _current.KnownBoards.Add(next);
            }

            RemoveAccessEntry(_current.BoardLastAccessUtc, previous);
            _current.BoardLastAccessUtc[next] = access ?? DateTimeOffset.UtcNow;
            await _store.SaveAsync(_current);
            PublishShellList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveMissingKnownBoardAsync(string folder)
    {
        if (Directory.Exists(folder))
        {
            return;
        }

        await RemoveKnownBoardAsync(folder);
    }

    /// <summary>Replaces catalog order (manual drag). Paths not already known are ignored.</summary>
    public async Task ReorderKnownBoardsAsync(IReadOnlyList<string> orderedPaths)
    {
        await EnsureLoadedAsync();
        await _gate.WaitAsync();
        try
        {
            var known = new HashSet<string>(_current.KnownBoards, StringComparer.OrdinalIgnoreCase);
            var next = new List<string>();
            foreach (var path in orderedPaths)
            {
                var normalized = NormalizePath(path);
                if (string.IsNullOrWhiteSpace(normalized) || !known.Contains(normalized))
                {
                    continue;
                }

                if (ContainsPath(next, normalized))
                {
                    continue;
                }

                next.Add(FindCanonicalPath(_current.KnownBoards, normalized) ?? normalized);
            }

            foreach (var leftover in _current.KnownBoards)
            {
                if (!ContainsPath(next, leftover))
                {
                    next.Add(leftover);
                }
            }

            _current.KnownBoards = next;
            await _store.SaveAsync(_current);
            PublishShellList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SetBoardSortPrefsAsync(bool autoSort, BoardSortBy sortBy, bool descending)
    {
        await EnsureLoadedAsync();
        await _gate.WaitAsync();
        try
        {
            var normalized = BoardSortModes.Normalize(sortBy);
            // As Arranged always wins over a stale autoSort flag from callers.
            if (normalized == BoardSortBy.AsArranged)
            {
                autoSort = false;
            }
            else if (!autoSort)
            {
                normalized = BoardSortBy.AsArranged;
            }

            _current.BoardAutoSort = autoSort && normalized != BoardSortBy.AsArranged;
            _current.BoardSortBy = BoardSortModes.ToStorage(normalized);
            _current.BoardSortDescending = descending;
            await _store.SaveAsync(_current);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SetThemeModeAsync(string themeMode)
    {
        await EnsureLoadedAsync();
        await _gate.WaitAsync();
        try
        {
            _current.ThemeMode = ProjectThemeModes.Normalize(themeMode);
            await _store.SaveAsync(_current);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Zoom, help pane, and board-edit pane. The string is a coalesce key for drags.
    /// </summary>
    public Action<AppChromeSnapshot, string?>? BeforeChromeChange { get; set; }

    public async Task SetUiZoomAsync(double uiZoom)
    {
        await EnsureLoadedAsync();
        await _gate.WaitAsync();
        try
        {
            var next = UiZoomLevels.Normalize(uiZoom);
            if (Math.Abs(_current.UiZoom - next) < 0.0001)
            {
                return;
            }

            BeforeChromeChange?.Invoke(new AppChromeSnapshot { UiZoom = _current.UiZoom }, "app:zoom");
            _current.UiZoom = next;
            await _store.SaveAsync(_current);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Parent folder for new project boards. Uses the saved path when set;
    /// otherwise an OS-smart default (Documents on Windows/macOS, home on Linux).
    /// </summary>
    public async Task<string> GetDefaultProjectPathAsync()
    {
        await EnsureLoadedAsync();
        var stored = NormalizePath(_current.DefaultProjectPath);
        if (!string.IsNullOrWhiteSpace(stored))
        {
            return stored;
        }

        return ResolveOsDefaultProjectPath();
    }

    public async Task SetDefaultProjectPathAsync(string path)
    {
        await EnsureLoadedAsync();
        await _gate.WaitAsync();
        try
        {
            var normalized = NormalizePath(path);
            _current.DefaultProjectPath = string.IsNullOrWhiteSpace(normalized)
                ? null
                : normalized;
            await _store.SaveAsync(_current);
        }
        finally
        {
            _gate.Release();
        }
    }

    public static string ResolveOsDefaultProjectPath()
    {
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
        {
            var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrWhiteSpace(documents))
            {
                return Path.GetFullPath(documents);
            }
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(home))
        {
            home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
        }

        if (string.IsNullOrWhiteSpace(home))
        {
            home = Environment.CurrentDirectory;
        }

        return Path.GetFullPath(home);
    }

    /// <summary>
    /// Persists Help pane geometry without replacing the rest of app settings.
    /// (A full <see cref="SaveAsync"/> of <see cref="Current"/> before load can wipe KnownBoards.)
    /// </summary>
    public async Task SaveHelpPaneAsync(HelpPaneLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        await EnsureLoadedAsync();
        await _gate.WaitAsync();
        try
        {
            if (HelpLayoutsEqual(_current.HelpPane, layout))
            {
                return;
            }

            BeforeChromeChange?.Invoke(
                new AppChromeSnapshot { HelpPane = CloneHelpPane(_current.HelpPane) },
                "app:help-pane");
            _current.HelpPane = CloneHelpPane(layout);
            await _store.SaveAsync(_current);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveBoardEditPaneAsync(HelpPaneLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        await EnsureLoadedAsync();
        await _gate.WaitAsync();
        try
        {
            if (HelpLayoutsEqual(_current.BoardEditPane, layout))
            {
                return;
            }

            BeforeChromeChange?.Invoke(
                new AppChromeSnapshot { BoardEditPane = CloneHelpPane(_current.BoardEditPane) },
                "app:board-edit-pane");
            _current.BoardEditPane = CloneHelpPane(layout);
            await _store.SaveAsync(_current);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(AppSettings settings)
    {
        await _gate.WaitAsync();
        try
        {
            _current = Normalize(settings);
            _loaded = true;
            await _store.SaveAsync(_current);
            PublishShellList();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void PublishShellList()
    {
        _shellList.Publish(_current.KnownBoards);
    }

    private static AppSettings Normalize(AppSettings settings)
    {
        settings.KnownBoards ??= [];
        settings.BoardLastAccessUtc ??= new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);

        settings.KnownBoards = settings.KnownBoards
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(NormalizePath)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList()!;

        var access = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in settings.BoardLastAccessUtc)
        {
            var key = NormalizePath(pair.Key);
            if (string.IsNullOrWhiteSpace(key) || !ContainsPath(settings.KnownBoards, key))
            {
                continue;
            }

            access[FindCanonicalPath(settings.KnownBoards, key) ?? key] = pair.Value;
        }

        settings.BoardLastAccessUtc = access;
        var sortBy = BoardSortModes.FromSettings(settings.BoardAutoSort, settings.BoardSortBy);
        settings.BoardAutoSort = BoardSortModes.IsAutoSort(sortBy);
        settings.BoardSortBy = BoardSortModes.ToStorage(sortBy);
        settings.ThemeMode = ProjectThemeModes.Normalize(settings.ThemeMode);
        UiZoomLevels.ConfigureRange(settings.UiZoomMin, settings.UiZoomMax);
        settings.UiZoomMin = UiZoomLevels.Min;
        settings.UiZoomMax = UiZoomLevels.Max;
        settings.UiZoom = UiZoomLevels.Normalize(settings.UiZoom);
        if (string.IsNullOrWhiteSpace(settings.ExternalMarkdownEditorCommand))
        {
            settings.ExternalMarkdownEditorCommand = "code";
        }

        if (string.IsNullOrWhiteSpace(settings.UpdateChannel))
        {
            // Null/empty → Velopack uses the packaged channel (see VelopackUpdateService).
            settings.UpdateChannel = null;
        }

        if (double.IsNaN(settings.ExternalUndoCoalesceSeconds)
            || settings.ExternalUndoCoalesceSeconds < 0)
        {
            settings.ExternalUndoCoalesceSeconds = 0;
        }
        else if (settings.ExternalUndoCoalesceSeconds > 120)
        {
            settings.ExternalUndoCoalesceSeconds = 120;
        }

        if (string.IsNullOrWhiteSpace(settings.UpdateFeedUrl))
        {
            settings.UpdateFeedUrl = null;
        }

        settings.WhenUpdateAvailable = WhenUpdateAvailableModes.Normalize(
            settings.WhenUpdateAvailable,
            settings.AutoCheckUpdatesOnStart);
        settings.AutoCheckUpdatesOnStart =
            !WhenUpdateAvailableModes.IsDontBother(settings.WhenUpdateAvailable);

        settings.HelpPane ??= new HelpPaneLayout();
        settings.BoardEditPane ??= new HelpPaneLayout();
        if (string.IsNullOrWhiteSpace(settings.DefaultProjectPath))
        {
            settings.DefaultProjectPath = null;
        }
        else
        {
            settings.DefaultProjectPath = NormalizePath(settings.DefaultProjectPath);
            if (string.IsNullOrWhiteSpace(settings.DefaultProjectPath))
            {
                settings.DefaultProjectPath = null;
            }
        }

        return settings;
    }

    private static AppSettings Clone(AppSettings settings)
    {
        return new AppSettings
        {
            KnownBoards = settings.KnownBoards.ToList(),
            BoardLastAccessUtc = new Dictionary<string, DateTimeOffset>(
                settings.BoardLastAccessUtc,
                StringComparer.OrdinalIgnoreCase),
            BoardAutoSort = settings.BoardAutoSort,
            BoardSortBy = settings.BoardSortBy,
            BoardSortDescending = settings.BoardSortDescending,
            ThemeMode = ProjectThemeModes.Normalize(settings.ThemeMode),
            UiZoom = UiZoomLevels.Normalize(settings.UiZoom),
            UiZoomMin = UiZoomLevels.Min,
            UiZoomMax = UiZoomLevels.Max,
            ExternalMarkdownEditorCommand = settings.ExternalMarkdownEditorCommand,
            MainWindowPlacement = CloneWindowPlacement(settings.MainWindowPlacement),
            LastMcpSetupDismissedVersion = settings.LastMcpSetupDismissedVersion,
            DialogPlacement = settings.DialogPlacement,
            UpdateChannel = settings.UpdateChannel,
            UpdateChannelUserSet = settings.UpdateChannelUserSet,
            UpdateFeedUrl = settings.UpdateFeedUrl,
            WhenUpdateAvailable = WhenUpdateAvailableModes.Normalize(
                settings.WhenUpdateAvailable,
                settings.AutoCheckUpdatesOnStart),
            AutoCheckUpdatesOnStart = !WhenUpdateAvailableModes.IsDontBother(
                settings.WhenUpdateAvailable,
                settings.AutoCheckUpdatesOnStart),
            LastUpdateCheckUtc = settings.LastUpdateCheckUtc,
            DeferUpdateUntilExit = settings.DeferUpdateUntilExit,
            ExternalUndoCoalesceSeconds = settings.ExternalUndoCoalesceSeconds,
            HelpPane = CloneHelpPane(settings.HelpPane),
            BoardEditPane = CloneHelpPane(settings.BoardEditPane),
            DefaultProjectPath = string.IsNullOrWhiteSpace(settings.DefaultProjectPath)
                ? null
                : NormalizePath(settings.DefaultProjectPath)
        };
    }

    private static HelpPaneLayout CloneHelpPane(HelpPaneLayout? layout)
    {
        layout ??= new HelpPaneLayout();
        return new HelpPaneLayout
        {
            Placement = layout.Placement,
            LeftWidth = layout.LeftWidth,
            RightWidth = layout.RightWidth,
            FloatingX = layout.FloatingX,
            FloatingY = layout.FloatingY,
            FloatingWidth = layout.FloatingWidth,
            FloatingHeight = layout.FloatingHeight
        };
    }

    private static bool HelpLayoutsEqual(HelpPaneLayout? left, HelpPaneLayout? right)
    {
        var a = CloneHelpPane(left);
        var b = CloneHelpPane(right);
        return string.Equals(a.Placement, b.Placement, StringComparison.Ordinal)
            && a.LeftWidth == b.LeftWidth
            && a.RightWidth == b.RightWidth
            && a.FloatingX == b.FloatingX
            && a.FloatingY == b.FloatingY
            && a.FloatingWidth == b.FloatingWidth
            && a.FloatingHeight == b.FloatingHeight;
    }

    private static MetalOculusWindowPlacementState? CloneWindowPlacement(MetalOculusWindowPlacementState? placement)
    {
        if (placement is null)
        {
            return null;
        }

        return new MetalOculusWindowPlacementState
        {
            X = placement.X,
            Y = placement.Y,
            Width = placement.Width,
            Height = placement.Height,
            IsMaximized = placement.IsMaximized
        };
    }

    private static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }

        try
        {
            return Path.GetFullPath(path.Trim());
        }
        catch
        {
            return path.Trim();
        }
    }

    private static bool ContainsPath(IEnumerable<string> paths, string path) =>
        paths.Any(candidate => string.Equals(candidate, path, StringComparison.OrdinalIgnoreCase));

    private static string? FindCanonicalPath(IEnumerable<string> paths, string path) =>
        paths.FirstOrDefault(candidate => string.Equals(candidate, path, StringComparison.OrdinalIgnoreCase));

    private static void RemovePath(List<string> paths, string folder)
    {
        var path = NormalizePath(folder);
        paths.RemoveAll(candidate => string.Equals(candidate, path, StringComparison.OrdinalIgnoreCase));
    }

    private static void RemoveAccessEntry(Dictionary<string, DateTimeOffset> access, string folder)
    {
        var path = NormalizePath(folder);
        var keys = access.Keys
            .Where(key => string.Equals(key, path, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var key in keys)
        {
            access.Remove(key);
        }
    }
}
