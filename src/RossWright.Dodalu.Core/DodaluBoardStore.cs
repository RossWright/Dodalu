using System.Text.Json;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

/// <summary>
/// Loads/saves a board as project-root <c>dodalu.json</c> (content) +
/// <c>dodalu.ui.json</c> (look), composing them into one <see cref="DodaluState"/>.
/// </summary>
public sealed class DodaluBoardStore
{
    public const string ContentFileName = "dodalu.json";

    /// <summary>
    /// Reserved project-relative folder name. Dodalu does not create or manage this
    /// directory; backing docs and other project files must not live under it.
    /// </summary>
    public const string ReservedWorkspaceDirectoryName = ".dodalu";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _json = DodaluJsonOptions.Create(indented: true);
    private readonly DodaluLookStore _lookStore;
    private readonly DodaluLookSeedService _lookSeeds;

    /// <summary>The AppData look shadow store this board store composes with content. Exposed so
    /// callers (theme mode, look seed adoption/publish) can load/save look directly by project id.</summary>
    public DodaluLookStore LookStore => _lookStore;

    public DodaluBoardStore()
        : this(new DodaluLookStore())
    {
    }

    public DodaluBoardStore(DodaluLookStore lookStore)
        : this(lookStore, new DodaluLookSeedService(lookStore))
    {
    }

    public DodaluBoardStore(DodaluLookStore lookStore, DodaluLookSeedService lookSeeds)
    {
        ArgumentNullException.ThrowIfNull(lookStore);
        ArgumentNullException.ThrowIfNull(lookSeeds);
        _lookStore = lookStore;
        _lookSeeds = lookSeeds;
    }

    /// <summary>
    /// Invoked immediately before a mutating <see cref="UpdateStateAsync{T}"/> save
    /// with the pre-change JSON of whichever layers actually differ. Not called for
    /// <see cref="SaveStateAsync"/> (undo apply and bulk saves).
    /// </summary>
    public Action<BoardPersistSnapshot>? BeforePersist { get; set; }

    /// <summary>
    /// Coalesce key consumed by the next <see cref="UpdateStateAsync{T}"/> (appearance drags).
    /// </summary>
    public void SetNextUndoCoalesceKey(string? key) => _nextUndoCoalesceKey = key;

    private string? _nextUndoCoalesceKey;

    /// <summary>Absolute path to the project-root content file (<c>dodalu.json</c>).</summary>
    public string GetContentPath(string projectRoot)
    {
        return Path.Combine(projectRoot, ContentFileName);
    }

    public async Task<DodaluState> LoadStateAsync(string projectRoot, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var (state, _, _) = await LoadUnlockedAsync(projectRoot, cancellationToken);
            return state;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveStateAsync(
        string projectRoot,
        DodaluState state,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await SaveStateUnlockedAsync(projectRoot, state, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Writes content and/or look only when their normalized JSON differs from disk.
    /// Avoids bumping mtime on open/repair when nothing changed.
    /// </summary>
    /// <returns>True when either file was written.</returns>
    public async Task<bool> SaveStateIfChangedAsync(
        string projectRoot,
        DodaluState state,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            state = DodaluBoardRules.Normalize(state);
            Validate(state);

            var (content, look) = DodaluBoardComposition.Split(state);
            EnsureProjectId(projectRoot, content, look);
            var contentChanged = await SaveContentIfChangedUnlockedAsync(projectRoot, content, cancellationToken);
            var lookChanged = await _lookStore.SaveIfChangedAsync(projectRoot, look, cancellationToken);
            return contentChanged || lookChanged;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<DodaluBoardUpdateResult<T>> UpdateStateAsync<T>(
        string projectRoot,
        Func<DodaluState, DodaluBoardUpdate<T>> update,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var (state, beforeContent, beforeLook) = await LoadUnlockedAsync(projectRoot, cancellationToken);
            var beforeContentBytes = JsonSerializer.SerializeToUtf8Bytes(beforeContent, _json);
            var beforeLookBytes = JsonSerializer.SerializeToUtf8Bytes(beforeLook, _json);

            var updateResult = update(state);
            var coalesceKey = _nextUndoCoalesceKey;
            _nextUndoCoalesceKey = null;
            if (updateResult.ShouldSave)
            {
                state = DodaluBoardRules.Normalize(state);
                Validate(state);
                var (afterContent, afterLook) = DodaluBoardComposition.Split(state);
                EnsureProjectId(projectRoot, afterContent, afterLook);
                var afterContentBytes = JsonSerializer.SerializeToUtf8Bytes(afterContent, _json);
                var afterLookBytes = JsonSerializer.SerializeToUtf8Bytes(afterLook, _json);

                var contentChanged = !beforeContentBytes.AsSpan().SequenceEqual(afterContentBytes);
                var lookChanged = !beforeLookBytes.AsSpan().SequenceEqual(afterLookBytes);
                if (contentChanged || lookChanged)
                {
                    BeforePersist?.Invoke(new BoardPersistSnapshot
                    {
                        ProjectRoot = projectRoot,
                        ContentJson = contentChanged ? beforeContentBytes : null,
                        LookJson = lookChanged ? beforeLookBytes : null,
                        CoalesceKey = coalesceKey
                    });
                }

                if (contentChanged)
                {
                    await AtomicFile.WriteBytesAsync(GetContentPath(projectRoot), afterContentBytes, cancellationToken);
                }

                if (lookChanged)
                {
                    _lookStore.SuppressBeforeSave = true;
                    try
                    {
                        await _lookStore.SaveAsync(projectRoot, afterLook, cancellationToken);
                    }
                    finally
                    {
                        _lookStore.SuppressBeforeSave = false;
                    }
                }
            }

            return new DodaluBoardUpdateResult<T>(updateResult.Result, state);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<(DodaluState State, DodaluContent Content, DodaluLook Look)> LoadUnlockedAsync(
        string projectRoot,
        CancellationToken cancellationToken)
    {
        var content = await LoadOrCreateContentUnlockedAsync(projectRoot, cancellationToken);
        var look = await _lookSeeds.EnsureInitialLookAsync(projectRoot, content.ProjectId, cancellationToken);
        look.ProjectId = content.ProjectId;
        var state = DodaluBoardComposition.Compose(content, look);
        return (state, content, look);
    }

    private async Task<DodaluContent> LoadOrCreateContentUnlockedAsync(
        string projectRoot,
        CancellationToken cancellationToken)
    {
        var contentPath = GetContentPath(projectRoot);
        if (File.Exists(contentPath))
        {
            await using var stream = AtomicFile.OpenReadWithRetry(contentPath);
            var content = await JsonSerializer.DeserializeAsync<DodaluContent>(stream, _json, cancellationToken);
            content ??= DodaluContent.CreateDefault(DodaluBoardRules.CreateProjectId(projectRoot));
            content.Stages ??= [];
            content.Tags ??= [];
            content.Cards ??= [];
            if (string.IsNullOrWhiteSpace(content.ProjectId))
            {
                content.ProjectId = DodaluBoardRules.CreateProjectId(projectRoot);
            }

            return content;
        }

        // Brand-new project: mint content. AppData look is created by
        // EnsureInitialLookAsync (adopt seed when present, else defaults).
        var fresh = DodaluContent.CreateDefault(DodaluBoardRules.CreateProjectId(projectRoot));
        await AtomicFile.WriteBytesAsync(
            contentPath,
            JsonSerializer.SerializeToUtf8Bytes(fresh, _json),
            cancellationToken);
        return fresh;
    }

    private async Task SaveStateUnlockedAsync(
        string projectRoot,
        DodaluState state,
        CancellationToken cancellationToken)
    {
        state = DodaluBoardRules.Normalize(state);
        Validate(state);

        var (content, look) = DodaluBoardComposition.Split(state);
        EnsureProjectId(projectRoot, content, look);
        await SaveContentIfChangedUnlockedAsync(projectRoot, content, cancellationToken);
        _lookStore.SuppressBeforeSave = true;
        try
        {
            await _lookStore.SaveAsync(projectRoot, look, cancellationToken);
        }
        finally
        {
            _lookStore.SuppressBeforeSave = false;
        }
    }

    /// <summary>
    /// Content/look are keyed by project id for AppData lookups. Callers that build a
    /// <see cref="DodaluState"/> from scratch (tests, fresh imports) may leave
    /// <see cref="DodaluContent.ProjectId"/> blank; fall back to the id derived from
    /// <paramref name="projectRoot"/> so saves never collide under a shared "unknown" key.
    /// </summary>
    private static void EnsureProjectId(string projectRoot, DodaluContent content, DodaluLook look)
    {
        if (!string.IsNullOrWhiteSpace(content.ProjectId))
        {
            look.ProjectId = content.ProjectId;
            return;
        }

        var projectId = DodaluBoardRules.CreateProjectId(projectRoot);
        content.ProjectId = projectId;
        look.ProjectId = projectId;
    }

    private async Task<bool> SaveContentIfChangedUnlockedAsync(
        string projectRoot,
        DodaluContent content,
        CancellationToken cancellationToken)
    {
        var contentPath = GetContentPath(projectRoot);
        var nextBytes = JsonSerializer.SerializeToUtf8Bytes(content, _json);
        if (File.Exists(contentPath))
        {
            var existing = await File.ReadAllBytesAsync(contentPath, cancellationToken);
            if (existing.AsSpan().SequenceEqual(nextBytes))
            {
                return false;
            }
        }

        await AtomicFile.WriteBytesAsync(contentPath, nextBytes, cancellationToken);
        return true;
    }

    private static void Validate(DodaluState state)
    {
        var findings = DodaluBoardRules.Validate(state);
        if (findings.Count > 0)
        {
            throw new InvalidOperationException($"Board validation failed: {string.Join("; ", findings)}");
        }
    }
}

public sealed record DodaluBoardUpdate<T>(T Result, bool ShouldSave)
{
    public static DodaluBoardUpdate<T> Save(T result)
    {
        return new DodaluBoardUpdate<T>(result, ShouldSave: true);
    }

    public static DodaluBoardUpdate<T> NoChange(T result)
    {
        return new DodaluBoardUpdate<T>(result, ShouldSave: false);
    }
}

public sealed record DodaluBoardUpdateResult<T>(T Result, DodaluState State);

/// <summary>Pre-change bytes for the layers a board save is about to overwrite.</summary>
public sealed class BoardPersistSnapshot
{
    public string ProjectRoot { get; init; } = "";

    public byte[]? ContentJson { get; init; }

    public byte[]? LookJson { get; init; }

    public string? CoalesceKey { get; init; }
}
