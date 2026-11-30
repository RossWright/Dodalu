using System.Text.Json;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Services;

public enum BoardUndoOrigin
{
    Local,
    External
}

/// <summary>
/// Surfaces captured before a gesture. Only the fields that gesture changed are set.
/// Restore writes those back and leaves every other surface alone.
/// </summary>
public sealed class UndoSurfaces
{
    public string? ProjectRoot { get; init; }

    public byte[]? ContentJson { get; init; }

    public byte[]? LookJson { get; init; }

    public byte[]? WorkJson { get; init; }

    public byte[]? ShellJson { get; init; }

    public byte[]? AppChromeJson { get; init; }

    public IReadOnlyList<BackingFileSnapshot>? Files { get; init; }

    public bool HasContent => ContentJson is { Length: > 0 };

    public bool HasLook => LookJson is { Length: > 0 };

    public bool HasWork => WorkJson is { Length: > 0 };

    public bool HasShell => ShellJson is { Length: > 0 };

    public bool HasAppChrome => AppChromeJson is { Length: > 0 };

    public bool IsEmpty => !HasContent && !HasLook && !HasWork && !HasShell && !HasAppChrome;
}

public readonly record struct UndoPeek(
    string? ProjectRoot,
    BoardUndoOrigin Origin,
    bool HasContent,
    bool HasLook,
    bool HasWork,
    bool HasShell,
    bool HasAppChrome);

/// <summary>
/// One window history (max 100) of gestures that changed board content, look, work,
/// shell, or app chrome. Continuous gestures share a coalesce key so a drag is one step.
/// Foreign file reloads within the external window share one step. Spec editor text is
/// not recorded here.
/// </summary>
public sealed class BoardUndoService
{
    public const int MaxDepth = 100;
    public static readonly TimeSpan DefaultExternalCoalesceWindow = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan DefaultGestureCoalesceWindow = TimeSpan.FromMilliseconds(750);

    private readonly object _gate = new();
    private readonly List<UndoEntry> _undo = [];
    private readonly List<UndoEntry> _redo = [];
    private readonly Dictionary<string, List<BackingFileSnapshot>> _pendingFiles =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly JsonSerializerOptions _json = DodaluJsonOptions.Create(indented: false);
    private Func<TimeSpan>? _externalCoalesceWindow;

    public BoardUndoService()
    {
    }

    public BoardUndoService(Func<TimeSpan> externalCoalesceWindow)
    {
        _externalCoalesceWindow = externalCoalesceWindow;
    }

    public event EventHandler? Changed;

    /// <summary>Set while applying an undo/redo so the writes it causes are not recorded again.</summary>
    public bool SuppressRecording { get; set; }

    public bool CanUndo(string? projectRoot = null)
    {
        _ = projectRoot;
        lock (_gate)
        {
            return _undo.Count > 0;
        }
    }

    public bool CanRedo(string? projectRoot = null)
    {
        _ = projectRoot;
        lock (_gate)
        {
            return _redo.Count > 0;
        }
    }

    public void StageBackingFileForNextRecord(string projectRoot, BackingFileSnapshot snapshot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Utf8Bytes.Length == 0 || snapshot.Utf8Bytes.Length > BackingFileSnapshot.MaxBytes)
        {
            return;
        }

        var key = NormalizeProjectRoot(projectRoot);
        lock (_gate)
        {
            if (!_pendingFiles.TryGetValue(key, out var pending))
            {
                pending = [];
                _pendingFiles[key] = pending;
            }

            var normalized = BackingDocumentConventions.NormalizePath(snapshot.RelativePath);
            pending.RemoveAll(file =>
                string.Equals(file.RelativePath, normalized, StringComparison.OrdinalIgnoreCase));
            pending.Add(snapshot with { RelativePath = normalized });
        }
    }

    public bool TryGetTop(bool redo, out UndoSurfaces surfaces)
    {
        lock (_gate)
        {
            var stack = redo ? _redo : _undo;
            if (stack.Count == 0)
            {
                surfaces = new UndoSurfaces();
                return false;
            }

            surfaces = ToSurfaces(stack[^1]);
            return true;
        }
    }

    public bool TryPeek(out UndoPeek peek)
    {
        lock (_gate)
        {
            if (_undo.Count == 0)
            {
                peek = default;
                return false;
            }

            peek = ToPeek(_undo[^1]);
            return true;
        }
    }

    public bool TryPeekRedo(out UndoPeek peek)
    {
        lock (_gate)
        {
            if (_redo.Count == 0)
            {
                peek = default;
                return false;
            }

            peek = ToPeek(_redo[^1]);
            return true;
        }
    }

    public bool TryPeekUndoOrigin(string projectRoot, out BoardUndoOrigin origin)
    {
        _ = projectRoot;
        if (!TryPeek(out var peek))
        {
            origin = default;
            return false;
        }

        origin = peek.Origin;
        return true;
    }

    public bool TryPeekRedoOrigin(string projectRoot, out BoardUndoOrigin origin)
    {
        _ = projectRoot;
        if (!TryPeekRedo(out var peek))
        {
            origin = default;
            return false;
        }

        origin = peek.Origin;
        return true;
    }

    public void Record(
        UndoSurfaces before,
        BoardUndoOrigin origin = BoardUndoOrigin.Local,
        string? coalesceKey = null,
        TimeSpan? coalesceWindow = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        if (SuppressRecording || before.IsEmpty)
        {
            return;
        }

        var projectRoot = string.IsNullOrWhiteSpace(before.ProjectRoot)
            ? null
            : NormalizeProjectRoot(before.ProjectRoot);
        var window = coalesceWindow ?? (coalesceKey is null
            ? TimeSpan.Zero
            : origin == BoardUndoOrigin.External
                ? ResolveExternalWindow()
                : DefaultGestureCoalesceWindow);

        lock (_gate)
        {
            var pending = projectRoot is null ? [] : TakePendingFilesUnlocked(projectRoot);
            var files = BackingFileSnapshots.Merge(before.Files ?? [], pending);
            var now = DateTimeOffset.UtcNow;

            if (coalesceKey is not null
                && window > TimeSpan.Zero
                && _undo.Count > 0)
            {
                var top = _undo[^1];
                if (string.Equals(top.CoalesceKey, coalesceKey, StringComparison.Ordinal)
                    && top.Origin == origin
                    && SameProject(top.ProjectRoot, projectRoot)
                    && now - top.RecordedUtc <= window)
                {
                    _undo[^1] = top with
                    {
                        RecordedUtc = now,
                        ContentJson = top.ContentJson ?? before.ContentJson,
                        LookJson = top.LookJson ?? before.LookJson,
                        WorkJson = top.WorkJson ?? before.WorkJson,
                        ShellJson = top.ShellJson ?? before.ShellJson,
                        AppChromeJson = top.AppChromeJson ?? before.AppChromeJson,
                        RestorableFiles = BackingFileSnapshots.Merge(top.RestorableFiles, files)
                    };
                    return;
                }
            }

            _undo.Add(new UndoEntry(
                projectRoot,
                before.ContentJson,
                before.LookJson,
                before.WorkJson,
                before.ShellJson,
                before.AppChromeJson,
                origin,
                now,
                coalesceKey,
                files));
            Trim(_undo);
            _redo.Clear();
        }

        RaiseChanged();
    }

    public void RecordLocal(string projectRoot, DodaluState beforeState) =>
        Record(FromState(projectRoot, beforeState, content: true, look: false), BoardUndoOrigin.Local);

    public void RecordLocal(string projectRoot, ReadOnlyMemory<byte> beforeContentJson) =>
        Record(
            new UndoSurfaces
            {
                ProjectRoot = projectRoot,
                ContentJson = beforeContentJson.ToArray()
            },
            BoardUndoOrigin.Local);

    public void RecordLookLocal(string projectRoot, DodaluState beforeState) =>
        Record(FromState(projectRoot, beforeState, content: false, look: true), BoardUndoOrigin.Local);

    public void RecordExternal(string projectRoot, DodaluState beforeState) =>
        RecordExternal(projectRoot, beforeState, ResolveExternalWindow());

    public void RecordExternal(string projectRoot, DodaluState beforeState, TimeSpan coalesceWindow) =>
        Record(
            FromState(projectRoot, beforeState, content: true, look: true),
            BoardUndoOrigin.External,
            coalesceKey: ExternalKey(projectRoot),
            coalesceWindow: coalesceWindow);

    public bool TryUndo(UndoSurfaces current, out UndoSurfaces restored) =>
        TryUndo(current, out restored, out _);

    public bool TryUndo(
        UndoSurfaces current,
        out UndoSurfaces restored,
        out IReadOnlyList<BackingFileSnapshot> filesToRestore)
    {
        ArgumentNullException.ThrowIfNull(current);
        lock (_gate)
        {
            if (_undo.Count == 0)
            {
                restored = current;
                filesToRestore = [];
                return false;
            }

            var entry = _undo[^1];
            _undo.RemoveAt(_undo.Count - 1);
            _redo.Add(CreateOpposite(current, entry));
            Trim(_redo);
            restored = ToSurfaces(entry);
            filesToRestore = entry.RestorableFiles;
        }

        RaiseChanged();
        return true;
    }

    public bool TryRedo(UndoSurfaces current, out UndoSurfaces restored) =>
        TryRedo(current, out restored, out _);

    public bool TryRedo(
        UndoSurfaces current,
        out UndoSurfaces restored,
        out IReadOnlyList<BackingFileSnapshot> filesToRestore)
    {
        ArgumentNullException.ThrowIfNull(current);
        lock (_gate)
        {
            if (_redo.Count == 0)
            {
                restored = current;
                filesToRestore = [];
                return false;
            }

            var entry = _redo[^1];
            _redo.RemoveAt(_redo.Count - 1);
            _undo.Add(CreateOpposite(current, entry));
            Trim(_undo);
            restored = ToSurfaces(entry);
            filesToRestore = entry.RestorableFiles;
        }

        RaiseChanged();
        return true;
    }

    public bool TryUndo(
        string projectRoot,
        DodaluState currentState,
        out DodaluState restored) =>
        TryUndo(projectRoot, currentState, out restored, out _);

    public bool TryUndo(
        string projectRoot,
        DodaluState currentState,
        out DodaluState restored,
        out IReadOnlyList<BackingFileSnapshot> filesToRestore)
    {
        if (!TryPopState(undo: true, projectRoot, currentState, out restored, out filesToRestore))
        {
            restored = currentState;
            return false;
        }

        return true;
    }

    public bool TryRedo(
        string projectRoot,
        DodaluState currentState,
        out DodaluState restored) =>
        TryRedo(projectRoot, currentState, out restored, out _);

    public bool TryRedo(
        string projectRoot,
        DodaluState currentState,
        out DodaluState restored,
        out IReadOnlyList<BackingFileSnapshot> filesToRestore)
    {
        if (!TryPopState(undo: false, projectRoot, currentState, out restored, out filesToRestore))
        {
            restored = currentState;
            return false;
        }

        return true;
    }

    public void Clear(string projectRoot)
    {
        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            return;
        }

        var key = NormalizeProjectRoot(projectRoot);
        lock (_gate)
        {
            _undo.RemoveAll(entry => SameProject(entry.ProjectRoot, key));
            _redo.RemoveAll(entry => SameProject(entry.ProjectRoot, key));
            _pendingFiles.Remove(key);
        }

        RaiseChanged();
    }

    public void ClearAll()
    {
        lock (_gate)
        {
            _undo.Clear();
            _redo.Clear();
            _pendingFiles.Clear();
        }

        RaiseChanged();
    }

    public int GetUndoCount(string? projectRoot = null)
    {
        _ = projectRoot;
        lock (_gate)
        {
            return _undo.Count;
        }
    }

    public IReadOnlyList<BackingFileSnapshot> PeekUndoRestorableFiles(string projectRoot)
    {
        _ = projectRoot;
        lock (_gate)
        {
            return _undo.Count == 0 ? [] : _undo[^1].RestorableFiles;
        }
    }

    public byte[] SerializeContent(DodaluState state) =>
        JsonSerializer.SerializeToUtf8Bytes(DodaluBoardComposition.Split(state).Content, _json);

    public byte[] SerializeLook(DodaluState state) =>
        JsonSerializer.SerializeToUtf8Bytes(DodaluBoardComposition.Split(state).Look, _json);

    public byte[] SerializeAppChrome(AppChromeSnapshot snapshot) =>
        JsonSerializer.SerializeToUtf8Bytes(snapshot, _json);

    public AppChromeSnapshot DeserializeAppChrome(byte[] json) =>
        JsonSerializer.Deserialize<AppChromeSnapshot>(json, _json) ?? new AppChromeSnapshot();

    public DodaluWorkFile DeserializeWork(byte[] json) =>
        JsonSerializer.Deserialize<DodaluWorkFile>(json, _json) ?? DodaluWorkFile.CreateEmpty();

    public ProjectShellSession DeserializeShell(byte[] json) =>
        JsonSerializer.Deserialize<ProjectShellSession>(json, _json) ?? new ProjectShellSession();

    private bool TryPopState(
        bool undo,
        string projectRoot,
        DodaluState currentState,
        out DodaluState restored,
        out IReadOnlyList<BackingFileSnapshot> filesToRestore)
    {
        UndoEntry? entry;
        lock (_gate)
        {
            var stack = undo ? _undo : _redo;
            entry = stack.Count == 0 ? null : stack[^1];
        }

        if (entry is null)
        {
            restored = currentState;
            filesToRestore = [];
            return false;
        }

        var current = new UndoSurfaces
        {
            ProjectRoot = entry.ProjectRoot ?? projectRoot,
            ContentJson = entry.ContentJson is null ? null : SerializeContent(currentState),
            LookJson = entry.LookJson is null ? null : SerializeLook(currentState)
        };
        var popped = undo
            ? TryUndo(current, out var before, out filesToRestore)
            : TryRedo(current, out before, out filesToRestore);
        restored = popped ? ComposeState(before, currentState) : currentState;
        return popped;
    }

    private UndoSurfaces FromState(string projectRoot, DodaluState state, bool content, bool look) =>
        new()
        {
            ProjectRoot = projectRoot,
            ContentJson = content ? SerializeContent(state) : null,
            LookJson = look ? SerializeLook(state) : null
        };

    private UndoEntry CreateOpposite(UndoSurfaces current, UndoEntry entry)
    {
        var projectRoot = entry.ProjectRoot;
        IReadOnlyList<BackingFileSnapshot> oppositeFiles = [];
        if (!string.IsNullOrWhiteSpace(projectRoot)
            && (entry.ContentJson is not null || entry.LookJson is not null)
            && (current.HasContent || current.HasLook))
        {
            oppositeFiles = BackingFileSnapshots.CaptureForState(projectRoot, StateFromSurfaces(current));
        }

        return new UndoEntry(
            projectRoot,
            entry.ContentJson is null ? null : current.ContentJson,
            entry.LookJson is null ? null : current.LookJson,
            entry.WorkJson is null ? null : current.WorkJson,
            entry.ShellJson is null ? null : current.ShellJson,
            entry.AppChromeJson is null ? null : current.AppChromeJson,
            entry.Origin,
            DateTimeOffset.UtcNow,
            CoalesceKey: null,
            RestorableFiles: oppositeFiles);
    }

    private DodaluState StateFromSurfaces(UndoSurfaces surfaces)
    {
        var content = surfaces.HasContent
            ? DeserializeContent(surfaces.ContentJson!)
            : DodaluContent.CreateDefault("undo");
        var look = surfaces.HasLook
            ? DeserializeLook(surfaces.LookJson!)
            : DodaluLook.CreateDefault(content.ProjectId);
        return DodaluBoardComposition.Compose(content, look);
    }

    private DodaluState ComposeState(UndoSurfaces before, DodaluState currentState)
    {
        var (currentContent, currentLook) = DodaluBoardComposition.Split(currentState);
        var content = before.HasContent ? DeserializeContent(before.ContentJson!) : currentContent;
        var look = before.HasLook ? DeserializeLook(before.LookJson!) : currentLook;
        if (!before.HasLook)
        {
            look.ProjectId = currentLook.ProjectId;
        }

        return DodaluBoardComposition.Compose(content, look);
    }

    private static UndoSurfaces ToSurfaces(UndoEntry entry) =>
        new()
        {
            ProjectRoot = entry.ProjectRoot,
            ContentJson = entry.ContentJson,
            LookJson = entry.LookJson,
            WorkJson = entry.WorkJson,
            ShellJson = entry.ShellJson,
            AppChromeJson = entry.AppChromeJson,
            Files = entry.RestorableFiles
        };

    private static UndoPeek ToPeek(UndoEntry entry) =>
        new(
            entry.ProjectRoot,
            entry.Origin,
            entry.ContentJson is { Length: > 0 },
            entry.LookJson is { Length: > 0 },
            entry.WorkJson is { Length: > 0 },
            entry.ShellJson is { Length: > 0 },
            entry.AppChromeJson is { Length: > 0 });

    private IReadOnlyList<BackingFileSnapshot> TakePendingFilesUnlocked(string projectRoot)
    {
        if (!_pendingFiles.TryGetValue(projectRoot, out var pending) || pending.Count == 0)
        {
            return [];
        }

        var taken = pending.ToList();
        pending.Clear();
        return taken;
    }

    private TimeSpan ResolveExternalWindow()
    {
        if (_externalCoalesceWindow is null)
        {
            return DefaultExternalCoalesceWindow;
        }

        try
        {
            var window = _externalCoalesceWindow();
            return window < TimeSpan.Zero ? TimeSpan.Zero : window;
        }
        catch
        {
            return DefaultExternalCoalesceWindow;
        }
    }

    private static string ExternalKey(string projectRoot) =>
        "external:" + NormalizeProjectRoot(projectRoot);

    private static bool SameProject(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeProjectRoot(string projectRoot) =>
        Path.GetFullPath(projectRoot.Trim())
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static void Trim(List<UndoEntry> stack)
    {
        while (stack.Count > MaxDepth)
        {
            stack.RemoveAt(0);
        }
    }

    private DodaluContent DeserializeContent(byte[] json) =>
        JsonSerializer.Deserialize<DodaluContent>(json, _json)
        ?? throw new InvalidOperationException("Could not deserialize board undo snapshot.");

    private DodaluLook DeserializeLook(byte[] json) =>
        JsonSerializer.Deserialize<DodaluLook>(json, _json)
        ?? throw new InvalidOperationException("Could not deserialize look undo snapshot.");

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private sealed record UndoEntry(
        string? ProjectRoot,
        byte[]? ContentJson,
        byte[]? LookJson,
        byte[]? WorkJson,
        byte[]? ShellJson,
        byte[]? AppChromeJson,
        BoardUndoOrigin Origin,
        DateTimeOffset RecordedUtc,
        string? CoalesceKey,
        IReadOnlyList<BackingFileSnapshot> RestorableFiles);
}
