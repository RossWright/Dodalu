using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Services;

public sealed class BoardWallpaperService
{
    private static readonly Uri DefaultTileAssetUri = new("avares://Dodalu/Assets/bg_tile.png");

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".bmp",
        ".gif",
        ".webp"
    };

    private readonly DodaluLookStore _lookStore;
    private readonly WallpaperHistoryService _history;

    public BoardWallpaperService()
        : this(new DodaluLookStore(), new WallpaperHistoryService())
    {
    }

    public BoardWallpaperService(DodaluLookStore lookStore)
        : this(lookStore, new WallpaperHistoryService())
    {
    }

    public BoardWallpaperService(DodaluLookStore lookStore, WallpaperHistoryService history)
    {
        ArgumentNullException.ThrowIfNull(lookStore);
        ArgumentNullException.ThrowIfNull(history);
        _lookStore = lookStore;
        _history = history;
    }

    public static bool IsBuiltInDefault(string? wallpaperFile) =>
        !string.IsNullOrWhiteSpace(wallpaperFile)
        && string.Equals(
            wallpaperFile.Trim(),
            BoardAppearance.DefaultWallpaperFile,
            StringComparison.OrdinalIgnoreCase);

    public static Bitmap? LoadBuiltInDefaultBitmap()
    {
        try
        {
            return new Bitmap(AssetLoader.Open(DefaultTileAssetUri));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Resolves a wallpaper file to an absolute path. Built-in default returns null
    /// (load from the app asset). Order otherwise: project-relative, then AppData
    /// <c>wallpapers/</c>.
    /// </summary>
    public string? ResolveWallpaperAbsolutePath(string projectRoot, string? projectId, string? wallpaperFile) =>
        ResolveWallpaperAbsolutePath(projectRoot, wallpaperFile);

    public string? ResolveWallpaperAbsolutePath(string projectRoot, string? wallpaperFile)
    {
        if (string.IsNullOrWhiteSpace(wallpaperFile) || IsBuiltInDefault(wallpaperFile))
        {
            return null;
        }

        return _lookStore.ResolveWallpaperAbsolutePath(projectRoot, wallpaperFile);
    }

    public Task<string> CopyWallpaperAsync(string projectRoot, string sourcePath) =>
        CopyWallpaperAsync(projectRoot, projectId: null, sourcePath);

    public async Task<string> CopyWallpaperAsync(string projectRoot, string? projectId, string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("Wallpaper source file was not found.", sourcePath);
        }

        var extension = Path.GetExtension(sourcePath);
        if (!AllowedExtensions.Contains(extension))
        {
            throw new InvalidOperationException(
                $"Unsupported wallpaper type '{extension}'. Use png, jpg, jpeg, bmp, gif, or webp.");
        }

        var fullSource = Path.GetFullPath(sourcePath);
        var rootFull = Path.GetFullPath(projectRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (fullSource.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetRelativePath(projectRoot, fullSource).Replace('\\', '/');
        }

        var entry = await _history.RememberAsync(sourcePath, WallpaperModes.Fit);
        return entry.FileName;
    }

    public void ClearWallpaper(string projectRoot, string? wallpaperFile = null) =>
        ClearWallpaper(projectRoot, projectId: null, wallpaperFile);

    public void ClearWallpaper(string projectRoot, string? projectId, string? wallpaperFile = null)
    {
        // User wallpapers stay in AppData/wallpapers (shared). Shared-look sidecars
        // in the project tree are left alone until the next publish.
    }

    public Task<string> ApplyDefaultTileAsync(string projectId, Stream bundledTile) =>
        Task.FromResult(BoardAppearance.DefaultWallpaperFile);
}
