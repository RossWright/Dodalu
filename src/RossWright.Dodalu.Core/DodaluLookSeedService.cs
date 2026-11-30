using System.Security.Cryptography;
using System.Text.Json;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

/// <summary>
/// Publish/adopt helpers for project-root <c>dodalu.ui.json</c> (also the runtime look
/// file). Publishing copies a user wallpaper into <c>dodalu.wp.*</c> when sharing;
/// the built-in default tile is never copied.
/// </summary>
public sealed class DodaluLookSeedService
{
    public const string SeedFileName = DodaluLookStore.LookFileName;

    public const string SeedWallpaperFileStem = "dodalu.wp";

    private readonly DodaluLookStore _lookStore;
    private readonly JsonSerializerOptions _json = DodaluJsonOptions.Create(indented: true);

    public DodaluLookSeedService()
        : this(new DodaluLookStore())
    {
    }

    public DodaluLookSeedService(DodaluLookStore lookStore)
    {
        ArgumentNullException.ThrowIfNull(lookStore);
        _lookStore = lookStore;
    }

    public string GetSeedPath(string projectRoot) => Path.Combine(projectRoot, SeedFileName);

    public async Task<DodaluLookSeed?> LoadSeedAsync(string projectRoot, CancellationToken cancellationToken = default)
    {
        var path = GetSeedPath(projectRoot);
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = AtomicFile.OpenReadWithRetry(path);
        var seed = await JsonSerializer.DeserializeAsync<DodaluLookSeed>(stream, _json, cancellationToken);
        if (seed is null)
        {
            return null;
        }

        seed.Appearance ??= BoardAppearance.CreateDefault();
        seed.Features ??= LookFeatures.CreateDefault();
        seed.Stages ??= [];
        seed.Tags ??= [];
        return seed;
    }

    public Task<DodaluLook> EnsureInitialLookAsync(
        string projectRoot,
        string? projectId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        return _lookStore.LoadAsync(projectRoot, projectId, cancellationToken);
    }

    public async Task<bool> HasUpdateAsync(
        string projectRoot,
        string? projectId = null,
        CancellationToken cancellationToken = default)
    {
        var look = await _lookStore.LoadAsync(projectRoot, projectId, cancellationToken);
        if (!look.UseSharedLook)
        {
            return false;
        }

        var seed = await LoadSeedAsync(projectRoot, cancellationToken);
        if (seed is null || string.IsNullOrWhiteSpace(seed.SeedHash))
        {
            return false;
        }

        return !string.Equals(seed.SeedHash, look.SeedHash, StringComparison.Ordinal);
    }

    public async Task<DodaluLookSeed> PublishAsync(
        string projectRoot,
        string? projectId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);

        var look = await _lookStore.LoadAsync(projectRoot, projectId, cancellationToken);
        look.Appearance.WallpaperFile = ResolveWallpaperReferenceForPublish(
            projectRoot,
            look.Appearance.WallpaperFile);

        var seed = ToSeed(look);
        seed.PublishedUtc = DateTimeOffset.UtcNow;
        seed.SeedHash = ComputeHash(seed);

        look.SeedHash = seed.SeedHash;
        look.SeedUpdatedUtc = seed.PublishedUtc;
        look.UseSharedLook = true;
        await _lookStore.SaveAsync(projectRoot, look, cancellationToken);

        return seed;
    }

    /// <summary>
    /// Moves runtime look back to AppData and removes project-root <c>dodalu.ui.json</c>
    /// plus <c>dodalu.wp.*</c> sidecars. Project-relative wallpapers (e.g. <c>art/…</c>) stay.
    /// </summary>
    public async Task UnshareAsync(
        string projectRoot,
        string? projectId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);

        var look = await _lookStore.LoadAsync(projectRoot, projectId, cancellationToken);
        look.Appearance.WallpaperFile = await RelocateSharedWallpaperToAppDataAsync(
            projectRoot,
            look.Appearance.WallpaperFile,
            cancellationToken);
        look.UseSharedLook = false;
        await _lookStore.SaveAsync(projectRoot, look, cancellationToken);

        var seedPath = GetSeedPath(projectRoot);
        if (File.Exists(seedPath))
        {
            try
            {
                File.Delete(seedPath);
            }
            catch
            {
                // Shadow look is already the runtime file.
            }
        }

        ClearSeedWallpaperSidecars(projectRoot);
    }

    private async Task<string?> RelocateSharedWallpaperToAppDataAsync(
        string projectRoot,
        string? wallpaperFile,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(wallpaperFile))
        {
            return null;
        }

        var relative = wallpaperFile.Trim().Replace('\\', '/');
        if (string.Equals(relative, BoardAppearance.DefaultWallpaperFile, StringComparison.OrdinalIgnoreCase))
        {
            return BoardAppearance.DefaultWallpaperFile;
        }

        if (relative.StartsWith($"{SeedWallpaperFileStem}.", StringComparison.OrdinalIgnoreCase)
            && !relative.Contains('/', StringComparison.Ordinal)
            && !relative.Contains("..", StringComparison.Ordinal))
        {
            var sourcePath = Path.Combine(projectRoot, relative);
            if (!File.Exists(sourcePath))
            {
                return relative;
            }

            return await _lookStore.ImportWallpaperAsync(sourcePath, cancellationToken);
        }

        return relative;
    }

    public async Task<bool> AdoptSeedAsync(
        string projectRoot,
        string? projectId = null,
        CancellationToken cancellationToken = default)
    {
        var seed = await LoadSeedAsync(projectRoot, cancellationToken);
        if (seed is null)
        {
            return false;
        }

        var look = await _lookStore.LoadAsync(projectRoot, projectId, cancellationToken);
        look.Appearance = CloneAppearance(seed.Appearance);
        look.SummaryDisplayLength = seed.SummaryDisplayLength;
        look.Features = CloneFeatures(seed.Features);
        look.ThemeMode = string.IsNullOrWhiteSpace(seed.ThemeMode) ? look.ThemeMode : seed.ThemeMode;
        look.Stages = seed.Stages.Select(CloneStageLook).ToList();
        look.Tags = seed.Tags.Select(CloneTagLook).ToList();

        look.Appearance.WallpaperFile = await AdoptWallpaperReferenceAsync(
            projectRoot,
            seed.Appearance.WallpaperFile,
            cancellationToken);

        look.SeedHash = seed.SeedHash;
        look.SeedUpdatedUtc = DateTimeOffset.UtcNow;
        look.UseSharedLook = true;
        await _lookStore.SaveAsync(projectRoot, look, cancellationToken);
        return true;
    }

    public static string ComputeHash(DodaluLookSeed seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        var normalized = new DodaluLookSeed
        {
            SchemaVersion = seed.SchemaVersion,
            Appearance = CloneAppearance(seed.Appearance),
            SummaryDisplayLength = seed.SummaryDisplayLength,
            Features = CloneFeatures(seed.Features),
            ThemeMode = seed.ThemeMode,
            Stages = seed.Stages.Select(CloneStageLook).OrderBy(s => s.Id, StringComparer.OrdinalIgnoreCase).ToList(),
            Tags = seed.Tags.Select(CloneTagLook).OrderBy(t => t.Id, StringComparer.OrdinalIgnoreCase).ToList()
        };

        var bytes = JsonSerializer.SerializeToUtf8Bytes(normalized, HashJsonOptions);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private static readonly JsonSerializerOptions HashJsonOptions = DodaluJsonOptions.Create(indented: false);

    private static DodaluLookSeed ToSeed(DodaluLook look) => new()
    {
        SchemaVersion = DodaluLookSeed.CurrentSchemaVersion,
        Appearance = CloneAppearance(look.Appearance),
        SummaryDisplayLength = look.SummaryDisplayLength,
        Features = CloneFeatures(look.Features),
        ThemeMode = look.ThemeMode,
        Stages = look.Stages.Select(CloneStageLook).ToList(),
        Tags = look.Tags.Select(CloneTagLook).ToList()
    };

    private string? ResolveWallpaperReferenceForPublish(
        string projectRoot,
        string? wallpaperFile)
    {
        ClearSeedWallpaperSidecars(projectRoot);

        if (string.IsNullOrWhiteSpace(wallpaperFile))
        {
            return null;
        }

        var normalized = wallpaperFile.Trim().Replace('\\', '/');

        if (string.Equals(normalized, BoardAppearance.DefaultWallpaperFile, StringComparison.OrdinalIgnoreCase))
        {
            return BoardAppearance.DefaultWallpaperFile;
        }

        if (TryGetExistingProjectRelativePath(projectRoot, normalized, out var existingRelative))
        {
            return existingRelative;
        }

        var storedPath = _lookStore.ResolveWallpaperAbsolutePath(projectRoot, normalized);
        if (storedPath is not null)
        {
            var identicalInProject = FindIdenticalProjectRelativePath(projectRoot, storedPath);
            if (identicalInProject is not null)
            {
                return identicalInProject;
            }

            var extension = Path.GetExtension(storedPath);
            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = ".png";
            }

            var seedWallpaperName = $"{SeedWallpaperFileStem}{extension.ToLowerInvariant()}";
            var destination = Path.Combine(projectRoot, seedWallpaperName);
            File.Copy(storedPath, destination, overwrite: true);
            return seedWallpaperName;
        }

        return null;
    }

    private async Task<string?> AdoptWallpaperReferenceAsync(
        string projectRoot,
        string? wallpaperFile,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(wallpaperFile))
        {
            return null;
        }

        var relative = wallpaperFile.Trim().Replace('\\', '/');

        if (string.Equals(relative, BoardAppearance.DefaultWallpaperFile, StringComparison.OrdinalIgnoreCase))
        {
            return BoardAppearance.DefaultWallpaperFile;
        }

        if (relative.StartsWith($"{SeedWallpaperFileStem}.", StringComparison.OrdinalIgnoreCase)
            && !relative.Contains('/', StringComparison.Ordinal)
            && !relative.Contains("..", StringComparison.Ordinal))
        {
            var sourcePath = Path.Combine(projectRoot, relative);
            if (!File.Exists(sourcePath))
            {
                return null;
            }

            await _lookStore.ImportWallpaperAsync(sourcePath, cancellationToken);
            return relative;
        }

        if (TryGetExistingProjectRelativePath(projectRoot, relative, out var projectRelative))
        {
            return projectRelative;
        }

        var fromWallpapers = _lookStore.ResolveWallpaperAbsolutePath(projectRoot, relative);
        return fromWallpapers is null ? null : Path.GetFileName(fromWallpapers);
    }

    private static bool TryGetExistingProjectRelativePath(
        string projectRoot,
        string relativeOrName,
        out string projectRelative)
    {
        projectRelative = "";
        if (string.IsNullOrWhiteSpace(relativeOrName)
            || relativeOrName.Contains("..", StringComparison.Ordinal)
            || Path.IsPathRooted(relativeOrName))
        {
            return false;
        }

        var candidate = Path.GetFullPath(Path.Combine(projectRoot, relativeOrName));
        var rootFull = Path.GetFullPath(projectRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(
                Path.GetFullPath(projectRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                candidate,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!File.Exists(candidate))
        {
            return false;
        }

        projectRelative = Path.GetRelativePath(projectRoot, candidate).Replace('\\', '/');
        return true;
    }

    private static string? FindIdenticalProjectRelativePath(string projectRoot, string absoluteSource)
    {
        if (!File.Exists(absoluteSource))
        {
            return null;
        }

        byte[] sourceHash;
        try
        {
            sourceHash = SHA256.HashData(File.ReadAllBytes(absoluteSource));
        }
        catch
        {
            return null;
        }

        if (!Directory.Exists(projectRoot))
        {
            return null;
        }

        foreach (var candidate in Directory.EnumerateFiles(projectRoot, $"{SeedWallpaperFileStem}.*"))
        {
            try
            {
                if (!SHA256.HashData(File.ReadAllBytes(candidate)).AsSpan().SequenceEqual(sourceHash))
                {
                    continue;
                }

                return Path.GetRelativePath(projectRoot, candidate).Replace('\\', '/');
            }
            catch
            {
                // skip unreadable candidate
            }
        }

        return null;
    }

    private static void ClearSeedWallpaperSidecars(string projectRoot)
    {
        if (!Directory.Exists(projectRoot))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(projectRoot, $"{SeedWallpaperFileStem}.*"))
        {
            try
            {
                File.Delete(path);
            }
            catch
            {
                // Best effort — publish still writes the new sidecar when needed.
            }
        }
    }

    private static BoardAppearance CloneAppearance(BoardAppearance appearance) =>
        appearance.Clone();

    private static LookFeatures CloneFeatures(LookFeatures features) => new()
    {
        UseNumbers = features.UseNumbers,
        ShowTagsOnCards = features.ShowTagsOnCards,
        ShowAttachmentCount = features.ShowAttachmentCount,
        ConfirmAttachmentCopies = features.ConfirmAttachmentCopies,
        ConfirmAttachmentCopyOverMb = features.ConfirmAttachmentCopyOverMb,
        ShowTagFilters = features.ShowTagFilters,
        ShowBoardTagFilter = features.ShowBoardTagFilter,
        UseSpecs = features.UseSpecs,
        ShowStageBucketCardCounts = features.ShowStageBucketCardCounts,
        ShowStageCardCounts = features.ShowStageCardCounts,
        ShowBucketCardCounts = features.ShowBucketCardCounts,
        UseColumnHeaderCardOps = features.UseColumnHeaderCardOps,
        StageTitleOnOwnRow = features.StageTitleOnOwnRow,
        CenterStageTitles = features.CenterStageTitles,
        HideEmptyEffortBubbles = features.HideEmptyEffortBubbles,
        ShowRemainingEffort = features.ShowRemainingEffort,
        ShowSpentEffort = features.ShowSpentEffort,
        ShowProjectPath = features.ShowProjectPath,
        ShowUndoRedo = features.ShowUndoRedo,
        SearchChrome = features.SearchChrome,
        SearchIncludeSpecs = features.SearchIncludeSpecs,
        ArchiveChrome = features.ArchiveChrome,
        CoverImagePosition = features.CoverImagePosition
    };

    private static StageLook CloneStageLook(StageLook stage) => new()
    {
        Id = stage.Id,
        BackgroundColor = stage.BackgroundColor,
        Width = stage.Width
    };

    private static TagLook CloneTagLook(TagLook tag) => new()
    {
        Id = tag.Id,
        Color = tag.Color
    };
}

/// <summary>Shareable fields of project-root <c>dodalu.ui.json</c>.</summary>
public sealed class DodaluLookSeed
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public BoardAppearance Appearance { get; set; } = BoardAppearance.CreateDefault();
    public int SummaryDisplayLength { get; set; } = DodaluState.DefaultSummaryDisplayLength;
    public LookFeatures Features { get; set; } = LookFeatures.CreateDefault();
    public string ThemeMode { get; set; } = "system";
    public List<StageLook> Stages { get; set; } = [];
    public List<TagLook> Tags { get; set; } = [];

    public string? SeedHash { get; set; }

    public DateTimeOffset? PublishedUtc { get; set; }
}
