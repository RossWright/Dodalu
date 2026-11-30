using System.Security.Cryptography;
using System.Text.Json;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

/// <summary>
/// Look store: <c>dodalu.ui.json</c>. In-app boards keep it beside <c>dodalu.json</c>
/// under AppData <c>boards/</c>. Folder projects keep a machine-local copy under
/// <c>boards/{projectId}/</c> unless shared look is on, in which case the project-root
/// file is used. User wallpapers live once under AppData <c>wallpapers/</c>.
/// </summary>
public sealed class DodaluLookStore
{
    public const string LookFileName = "dodalu.ui.json";

    private readonly string _wallpapersRoot;
    private readonly string _boardsRoot;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _json = DodaluJsonOptions.Create(indented: true);

    /// <summary>Pre-change look JSON, when a save would overwrite an existing file.</summary>
    public Action<string, byte[]>? BeforeSave { get; set; }

    /// <summary>Board-store saves report look themselves; skip the direct hook.</summary>
    public bool SuppressBeforeSave { get; set; }

    public DodaluLookStore()
        : this(DodaluLocalState.WallpapersDirectory, DodaluLocalState.BoardsDirectory)
    {
    }

    public DodaluLookStore(string wallpapersRoot)
        : this(wallpapersRoot, DodaluLocalState.BoardsDirectory)
    {
    }

    public DodaluLookStore(string wallpapersRoot, string boardsRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wallpapersRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(boardsRoot);
        _wallpapersRoot = wallpapersRoot;
        _boardsRoot = boardsRoot;
    }

    public string WallpapersDirectory => _wallpapersRoot;

    public string GetShadowDirectory(string projectId) =>
        Path.Combine(_boardsRoot, DodaluLocalState.SanitizeProjectId(projectId));

    public string GetLookPath(string projectRoot, string? projectId = null, bool? useSharedLook = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        var id = string.IsNullOrWhiteSpace(projectId)
            ? new DirectoryInfo(projectRoot).Name
            : projectId;
        if (DodaluLocalState.IsUnderDirectory(projectRoot, _boardsRoot))
        {
            return Path.Combine(projectRoot, LookFileName);
        }

        if (useSharedLook == true)
        {
            return Path.Combine(projectRoot, LookFileName);
        }

        if (useSharedLook == false)
        {
            return Path.Combine(GetShadowDirectory(id), LookFileName);
        }

        var localPath = Path.Combine(GetShadowDirectory(id), LookFileName);
        var sharedPath = Path.Combine(projectRoot, LookFileName);
        if (File.Exists(localPath) && TryReadUseSharedLook(localPath) && File.Exists(sharedPath))
        {
            return sharedPath;
        }

        if (File.Exists(localPath))
        {
            return localPath;
        }

        // Committed shared look only — never treat a leftover non-shared file in the
        // project tree as the runtime look.
        if (File.Exists(sharedPath) && TryReadUseSharedLook(sharedPath))
        {
            return sharedPath;
        }

        return localPath;
    }

    private static bool TryReadUseSharedLook(string lookPath)
    {
        try
        {
            using var stream = AtomicFile.OpenReadWithRetry(lookPath);
            using var doc = JsonDocument.Parse(stream);
            return doc.RootElement.TryGetProperty("useSharedLook", out var flag)
                && flag.ValueKind == JsonValueKind.True;
        }
        catch
        {
            return false;
        }
    }

    public bool Exists(string projectRoot, string? projectId = null) =>
        File.Exists(GetLookPath(projectRoot, projectId));

    public Task<DodaluLook> LoadAsync(string projectRoot, CancellationToken cancellationToken) =>
        LoadAsync(projectRoot, projectId: null, cancellationToken);

    public async Task<DodaluLook> LoadAsync(
        string projectRoot,
        string? projectId = null,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await LoadUnlockedAsync(projectRoot, projectId, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(
        string projectRoot,
        DodaluLook look,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await SaveUnlockedAsync(projectRoot, look, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Writes <c>dodalu.ui.json</c> only when the normalized JSON differs from disk.</summary>
    public async Task<bool> SaveIfChangedAsync(
        string projectRoot,
        DodaluLook look,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var path = GetLookPath(projectRoot, look.ProjectId, look.UseSharedLook);
            var nextBytes = JsonSerializer.SerializeToUtf8Bytes(look, _json);
            if (File.Exists(path))
            {
                var existing = await File.ReadAllBytesAsync(path, cancellationToken);
                if (existing.AsSpan().SequenceEqual(nextBytes))
                {
                    return false;
                }
            }

            await SaveUnlockedAsync(projectRoot, look, cancellationToken);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Copies a user wallpaper into AppData <c>wallpapers/</c>, deduped by content hash.
    /// Returns the file name to store on <see cref="BoardAppearance.WallpaperFile"/>.
    /// Never copies the built-in default tile.
    /// </summary>
    public async Task<string> ImportWallpaperAsync(
        string sourceAbsolutePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceAbsolutePath);
        if (!File.Exists(sourceAbsolutePath))
        {
            throw new FileNotFoundException("Wallpaper source file was not found.", sourceAbsolutePath);
        }

        var extension = Path.GetExtension(sourceAbsolutePath).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".png";
        }

        string id;
        await using (var hashStream = File.OpenRead(sourceAbsolutePath))
        {
            var hash = SHA256.HashData(hashStream);
            id = Convert.ToHexString(hash.AsSpan(0, 8)).ToLowerInvariant();
        }

        var fileName = id + extension;
        Directory.CreateDirectory(_wallpapersRoot);
        var destination = Path.Combine(_wallpapersRoot, fileName);
        if (!File.Exists(destination))
        {
            await using var source = File.OpenRead(sourceAbsolutePath);
            await using var target = File.Create(destination);
            await source.CopyToAsync(target, cancellationToken);
        }

        return fileName;
    }

    public string? ResolveWallpaperAbsolutePath(string projectRoot, string? wallpaperFile)
    {
        if (string.IsNullOrWhiteSpace(wallpaperFile))
        {
            return null;
        }

        var relative = wallpaperFile.Trim().Replace('\\', '/');
        if (string.Equals(relative, BoardAppearance.DefaultWallpaperFile, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (relative.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(projectRoot))
        {
            var fromProject = TryResolveUnderRoot(projectRoot, relative);
            if (fromProject is not null)
            {
                return fromProject;
            }
        }

        if (relative.Contains('/', StringComparison.Ordinal))
        {
            return null;
        }

        return TryResolveUnderRoot(_wallpapersRoot, Path.GetFileName(relative));
    }

    private static string? TryResolveUnderRoot(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(relative))
        {
            return null;
        }

        try
        {
            var absolute = Path.GetFullPath(Path.Combine(root, relative));
            var rootFull = Path.GetFullPath(root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!absolute.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(absolute))
            {
                return null;
            }

            return absolute;
        }
        catch
        {
            return null;
        }
    }

    private async Task<DodaluLook> LoadUnlockedAsync(
        string projectRoot,
        string? projectId,
        CancellationToken cancellationToken)
    {
        var id = string.IsNullOrWhiteSpace(projectId)
            ? new DirectoryInfo(projectRoot).Name
            : projectId.Trim();
        TryAdoptLeftoverUnsharedLook(projectRoot, id);
        var path = GetLookPath(projectRoot, id);
        if (!File.Exists(path))
        {
            var defaultLook = DodaluLook.CreateDefault(id);
            await SaveUnlockedAsync(projectRoot, defaultLook, cancellationToken);
            return defaultLook;
        }

        await using var stream = AtomicFile.OpenReadWithRetry(path);
        var look = await JsonSerializer.DeserializeAsync<DodaluLook>(stream, _json, cancellationToken)
            ?? DodaluLook.CreateDefault(id);
        look.ProjectId = string.IsNullOrWhiteSpace(look.ProjectId) ? id : look.ProjectId;
        look.Stages ??= [];
        look.Tags ??= [];
        look.Appearance ??= BoardAppearance.CreateDefault();
        look.Features ??= LookFeatures.CreateDefault();
        return look;
    }

    private async Task SaveUnlockedAsync(string projectRoot, DodaluLook look, CancellationToken cancellationToken)
    {
        var path = GetLookPath(projectRoot, look.ProjectId, look.UseSharedLook);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(look, _json);
        if (File.Exists(path))
        {
            var existing = await File.ReadAllBytesAsync(path, cancellationToken);
            if (existing.AsSpan().SequenceEqual(bytes))
            {
                return;
            }

            if (!SuppressBeforeSave && BeforeSave is not null)
            {
                BeforeSave(projectRoot, existing);
            }
        }

        await AtomicFile.WriteBytesAsync(path, bytes, cancellationToken);

        if (look.UseSharedLook
            && !DodaluLocalState.IsUnderDirectory(projectRoot, _boardsRoot))
        {
            var localPath = Path.Combine(GetShadowDirectory(look.ProjectId), LookFileName);
            if (!string.Equals(
                    Path.GetFullPath(path),
                    Path.GetFullPath(localPath),
                    StringComparison.OrdinalIgnoreCase)
                && File.Exists(localPath))
            {
                try
                {
                    File.Delete(localPath);
                }
                catch
                {
                    // Runtime look is the project file; leftover shadow is ignored on next load.
                }
            }
        }
    }

    private void TryAdoptLeftoverUnsharedLook(string projectRoot, string projectId)
    {
        if (DodaluLocalState.IsUnderDirectory(projectRoot, _boardsRoot))
        {
            return;
        }

        var localPath = Path.Combine(GetShadowDirectory(projectId), LookFileName);
        var leftover = Path.Combine(projectRoot, LookFileName);
        if (!File.Exists(leftover) || TryReadUseSharedLook(leftover))
        {
            return;
        }

        try
        {
            if (!File.Exists(localPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
                File.Copy(leftover, localPath, overwrite: false);
            }

            File.Delete(leftover);
        }
        catch
        {
            // Load will mint or use an AppData look.
        }
    }
}
