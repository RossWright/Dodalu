using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

public sealed record CardAttachmentAddResult(
    IReadOnlyList<CardAttachment> Added,
    int SkippedCount);

/// <summary>
/// Attaches files/folders to a card: link when already under the project root,
/// otherwise copy into the per-card attachments folder.
/// </summary>
public sealed class CardAttachmentService
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp"
    };

    public const int MaxVisibleThumbnails = 4;

    private readonly DodaluBoardStore _store;
    private readonly CardBackingDocumentService _backingDocuments;

    public CardAttachmentService(DodaluBoardStore store)
        : this(store, new CardBackingDocumentService(store))
    {
    }

    public CardAttachmentService(DodaluBoardStore store, CardBackingDocumentService backingDocuments)
    {
        _store = store;
        _backingDocuments = backingDocuments;
    }

    public static bool IsImagePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        return ImageExtensions.Contains(Path.GetExtension(path));
    }

    public static string GetAttachmentsFolderRelative(string? specDocumentsDirectory, string cardId)
    {
        var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(specDocumentsDirectory);
        var id = cardId.Trim();
        return BackingDocumentConventions.NormalizePath(Path.Combine(directory, id));
    }

    public static string GetAttachmentsFolderAbsolute(
        string projectRoot,
        string? specDocumentsDirectory,
        string cardId)
    {
        var relative = GetAttachmentsFolderRelative(specDocumentsDirectory, cardId);
        return Path.GetFullPath(Path.Combine(projectRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
    }

    /// <summary>
    /// True when the attachment path lives under the card's attachments folder
    /// (owned by the card — copied and deleted with the card).
    /// </summary>
    public static bool IsDodaluManagedPath(
        string? specDocumentsDirectory,
        string cardId,
        string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || string.IsNullOrWhiteSpace(cardId))
        {
            return false;
        }

        var folder = GetAttachmentsFolderRelative(specDocumentsDirectory, cardId);
        var path = BackingDocumentConventions.NormalizePath(relativePath);
        return string.Equals(path, folder, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Deletes Spec Markdown and the card attachments folder under the Spec documents
    /// directory. Safe no-op when paths are missing. Does not touch in-project links
    /// outside the card folder.
    /// </summary>
    public static void DeleteCardOwnedFiles(
        string projectRoot,
        string? specDocumentsDirectory,
        string cardId,
        string? backingDocRelativePath = null)
    {
        if (string.IsNullOrWhiteSpace(projectRoot) || string.IsNullOrWhiteSpace(cardId))
        {
            return;
        }

        try
        {
            var folderAbs = GetAttachmentsFolderAbsolute(projectRoot, specDocumentsDirectory, cardId);
            if (Directory.Exists(folderAbs))
            {
                Directory.Delete(folderAbs, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }

        try
        {
            var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(specDocumentsDirectory);
            var relative = string.IsNullOrWhiteSpace(backingDocRelativePath)
                ? $"{directory}/{cardId.Trim()}.md"
                : BackingDocumentConventions.NormalizePath(backingDocRelativePath);
            var absolute = Path.GetFullPath(
                Path.Combine(projectRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(absolute))
            {
                File.Delete(absolute);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    public static bool TryGetProjectRelativePath(string projectRoot, string absolutePath, out string relative)
    {
        relative = "";
        if (string.IsNullOrWhiteSpace(projectRoot) || string.IsNullOrWhiteSpace(absolutePath))
        {
            return false;
        }

        var rootFull = Path.GetFullPath(projectRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(absolutePath);
        if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(
                full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                rootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        relative = BackingDocumentConventions.NormalizePath(
            Path.GetRelativePath(projectRoot, full));
        return !relative.StartsWith("..", StringComparison.Ordinal)
            && !Path.IsPathRooted(relative);
    }

    public static bool PathExistsOnDisk(string projectRoot, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return false;
        }

        var absolute = Path.GetFullPath(
            Path.Combine(projectRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        return File.Exists(absolute) || Directory.Exists(absolute);
    }

    public async Task<IReadOnlyList<CardAttachment>> AddFilesAsync(
        string projectRoot,
        string cardId,
        IEnumerable<string> sourceAbsolutePaths,
        string source,
        CancellationToken cancellationToken = default)
    {
        var result = await AddFilesDetailedAsync(
            projectRoot,
            cardId,
            sourceAbsolutePaths,
            source,
            cancellationToken);
        return result.Added;
    }

    public async Task<CardAttachmentAddResult> AddFilesDetailedAsync(
        string projectRoot,
        string cardId,
        IEnumerable<string> sourceAbsolutePaths,
        string source,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);

        await EnsureBackingDocumentAsync(projectRoot, cardId, cancellationToken);

        var candidates = sourceAbsolutePaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(Path.GetFullPath)
            .Where(path => File.Exists(path) || Directory.Exists(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (candidates.Count == 0)
        {
            return new CardAttachmentAddResult([], 0);
        }

        var writtenFiles = new List<string>();
        var writtenDirs = new List<string>();
        var added = new List<CardAttachment>();
        try
        {
            await _store.UpdateStateAsync(
                projectRoot,
                board =>
                {
                    var card = FindCard(board, cardId);
                    if (DodaluBoardRules.IsBucket(card))
                    {
                        throw new InvalidOperationException("Buckets cannot have attachments.");
                    }

                    var folderRelative = GetAttachmentsFolderRelative(board.SpecDocumentsDirectory, card.Id);
                    var folderAbsolute = GetAttachmentsFolderAbsolute(
                        projectRoot,
                        board.SpecDocumentsDirectory,
                        card.Id);

                    card.Attachments ??= [];
                    foreach (var sourcePath in candidates)
                    {
                        CardAttachment? attachment;
                        if (TryGetProjectRelativePath(projectRoot, sourcePath, out var inProjectRelative))
                        {
                            // Already in the project — link, don't copy.
                            if (card.Attachments.Any(existing =>
                                    string.Equals(
                                        BackingDocumentConventions.NormalizePath(existing.Path),
                                        inProjectRelative,
                                        StringComparison.OrdinalIgnoreCase)))
                            {
                                continue;
                            }

                            attachment = new CardAttachment
                            {
                                Path = inProjectRelative,
                                Source = CardAttachmentSources.Link,
                                AddedUtc = DateTimeOffset.UtcNow
                            };
                        }
                        else
                        {
                            Directory.CreateDirectory(folderAbsolute);
                            var name = Path.GetFileName(sourcePath.TrimEnd(
                                Path.DirectorySeparatorChar,
                                Path.AltDirectorySeparatorChar));
                            if (string.IsNullOrWhiteSpace(name))
                            {
                                name = "attachment";
                            }

                            var uniqueName = MakeUniqueFileName(folderAbsolute, name);
                            var destinationAbsolute = Path.Combine(folderAbsolute, uniqueName);

                            if (Directory.Exists(sourcePath))
                            {
                                CopyDirectory(sourcePath, destinationAbsolute);
                                writtenDirs.Add(destinationAbsolute);
                            }
                            else
                            {
                                File.Copy(sourcePath, destinationAbsolute, overwrite: false);
                                writtenFiles.Add(destinationAbsolute);
                            }

                            var relative = BackingDocumentConventions.NormalizePath(
                                Path.Combine(folderRelative, uniqueName));
                            attachment = new CardAttachment
                            {
                                Path = relative,
                                Source = NormalizeSource(source),
                                AddedUtc = DateTimeOffset.UtcNow
                            };
                        }

                        card.Attachments.Add(attachment);
                        added.Add(attachment.Clone());
                    }

                    card.Attachments = DodaluBoardRules.NormalizeAttachments(card.Attachments);
                    return DodaluBoardUpdate<object?>.Save(null);
                },
                cancellationToken);
        }
        catch
        {
            DeleteWrittenFiles(writtenFiles);
            DeleteWrittenDirectories(writtenDirs);
            throw;
        }

        return new CardAttachmentAddResult(added, 0);
    }

    public async Task<CardAttachment?> AddImageBytesAsync(
        string projectRoot,
        string cardId,
        byte[] imageBytes,
        string extension,
        string source = CardAttachmentSources.Paste,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);
        ArgumentNullException.ThrowIfNull(imageBytes);
        if (imageBytes.Length == 0)
        {
            return null;
        }

        await EnsureBackingDocumentAsync(projectRoot, cardId, cancellationToken);

        var ext = string.IsNullOrWhiteSpace(extension) ? ".png" : extension.Trim();
        if (!ext.StartsWith('.'))
        {
            ext = "." + ext;
        }

        var writtenFiles = new List<string>();
        CardAttachment? added = null;
        try
        {
            await _store.UpdateStateAsync(
                projectRoot,
                board =>
                {
                    var card = FindCard(board, cardId);
                    if (DodaluBoardRules.IsBucket(card))
                    {
                        throw new InvalidOperationException("Buckets cannot have attachments.");
                    }

                    var folderRelative = GetAttachmentsFolderRelative(board.SpecDocumentsDirectory, card.Id);
                    var folderAbsolute = GetAttachmentsFolderAbsolute(
                        projectRoot,
                        board.SpecDocumentsDirectory,
                        card.Id);
                    Directory.CreateDirectory(folderAbsolute);

                    var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    var fileName = MakeUniqueFileName(folderAbsolute, $"paste-{stamp}{ext}");
                    var destinationAbsolute = Path.Combine(folderAbsolute, fileName);
                    File.WriteAllBytes(destinationAbsolute, imageBytes);
                    writtenFiles.Add(destinationAbsolute);

                    var relative = BackingDocumentConventions.NormalizePath(
                        Path.Combine(folderRelative, fileName));
                    added = new CardAttachment
                    {
                        Path = relative,
                        Source = NormalizeSource(source),
                        AddedUtc = DateTimeOffset.UtcNow
                    };
                    card.Attachments ??= [];
                    card.Attachments.Add(added);
                    card.Attachments = DodaluBoardRules.NormalizeAttachments(card.Attachments);
                    return DodaluBoardUpdate<object?>.Save(null);
                },
                cancellationToken);
        }
        catch
        {
            DeleteWrittenFiles(writtenFiles);
            throw;
        }

        return added?.Clone();
    }

    /// <summary>
    /// Links an existing project file or folder on the card manifest (MCP / link-only flows).
    /// Does not copy bytes. Path must exist and lie under <paramref name="projectRoot"/>.
    /// </summary>
    public async Task<CardAttachmentLinkResult> LinkAsync(
        string projectRoot,
        string cardId,
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!TryResolveExistingProjectPath(projectRoot, path, out var relative, out _))
        {
            throw new InvalidOperationException(
                "Path does not exist in the project or is outside the project root.");
        }

        await EnsureBackingDocumentAsync(projectRoot, cardId, cancellationToken);

        CardAttachment? linked = null;
        var alreadyLinked = false;
        await _store.UpdateStateAsync(
            projectRoot,
            board =>
            {
                var card = FindCard(board, cardId);
                if (DodaluBoardRules.IsBucket(card))
                {
                    throw new InvalidOperationException("Buckets cannot have attachments.");
                }

                card.Attachments ??= [];
                var normalized = BackingDocumentConventions.NormalizePath(relative);
                foreach (var existing in card.Attachments)
                {
                    if (string.Equals(
                            BackingDocumentConventions.NormalizePath(existing.Path),
                            normalized,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        alreadyLinked = true;
                        linked = existing.Clone();
                        return DodaluBoardUpdate<object?>.NoChange(null);
                    }
                }

                linked = new CardAttachment
                {
                    Path = normalized,
                    Source = CardAttachmentSources.Link,
                    AddedUtc = DateTimeOffset.UtcNow
                };
                card.Attachments.Add(linked);
                card.Attachments = DodaluBoardRules.NormalizeAttachments(card.Attachments);
                return DodaluBoardUpdate<object?>.Save(null);
            },
            cancellationToken);

        return new CardAttachmentLinkResult(
            !alreadyLinked,
            alreadyLinked,
            linked?.Clone());
    }

    /// <summary>
    /// Removes an attachment link from the card manifest without deleting files on disk.
    /// </summary>
    public async Task<bool> UnlinkAsync(
        string projectRoot,
        string cardId,
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var relative = ResolveAttachmentManifestPath(projectRoot, path);
        var removed = false;
        await _store.UpdateStateAsync(
            projectRoot,
            board =>
            {
                var card = FindCard(board, cardId);
                if (card.Attachments is null || card.Attachments.Count == 0)
                {
                    return DodaluBoardUpdate<object?>.NoChange(null);
                }

                var before = card.Attachments.Count;
                card.Attachments.RemoveAll(attachment =>
                    string.Equals(
                        BackingDocumentConventions.NormalizePath(attachment.Path),
                        relative,
                        StringComparison.OrdinalIgnoreCase));
                if (card.Attachments.Count == before)
                {
                    return DodaluBoardUpdate<object?>.NoChange(null);
                }

                removed = true;
                card.Attachments = DodaluBoardRules.NormalizeAttachments(card.Attachments);
                return DodaluBoardUpdate<object?>.Save(null);
            },
            cancellationToken);

        return removed;
    }

    /// <summary>
    /// Resolves an existing file or folder to a project-relative path.
    /// Returns false when the path is missing or outside the project.
    /// </summary>
    public static bool TryResolveExistingProjectPath(
        string projectRoot,
        string path,
        out string relativePath,
        out string absolutePath)
    {
        relativePath = "";
        absolutePath = "";
        if (string.IsNullOrWhiteSpace(projectRoot) || string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        foreach (var candidate in EnumeratePathCandidates(projectRoot, path))
        {
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                continue;
            }

            if (TryGetProjectRelativePath(projectRoot, candidate, out var relative))
            {
                relativePath = relative;
                absolutePath = candidate;
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> EnumeratePathCandidates(string projectRoot, string path)
    {
        var trimmed = path.Trim();
        if (Path.IsPathRooted(trimmed) || trimmed.StartsWith('/'))
        {
            yield return Path.GetFullPath(trimmed);
            yield break;
        }

        var normalized = BackingDocumentConventions.NormalizePath(trimmed);
        yield return Path.GetFullPath(
            Path.Combine(
                projectRoot,
                normalized.Replace('/', Path.DirectorySeparatorChar)));

        if (AttachmentPathText.TryResolveExistingPath(trimmed, out var resolved))
        {
            yield return resolved;
        }
    }

    private static string ResolveAttachmentManifestPath(string projectRoot, string path)
    {
        if (TryResolveExistingProjectPath(projectRoot, path, out var relative, out _))
        {
            return relative;
        }

        return BackingDocumentConventions.NormalizePath(path);
    }

    public async Task RemoveAsync(
        string projectRoot,
        string cardId,
        string relativePath,
        bool deleteFile,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        var normalized = BackingDocumentConventions.NormalizePath(relativePath);
        await _store.UpdateStateAsync(
            projectRoot,
            board =>
            {
                var card = FindCard(board, cardId);
                if (card.Attachments is null)
                {
                    return DodaluBoardUpdate<object?>.NoChange(null);
                }

                card.Attachments.RemoveAll(attachment =>
                    string.Equals(
                        BackingDocumentConventions.NormalizePath(attachment.Path),
                        normalized,
                        StringComparison.OrdinalIgnoreCase));
                card.Attachments = DodaluBoardRules.NormalizeAttachments(card.Attachments);

                if (deleteFile
                    && IsDodaluManagedPath(board.SpecDocumentsDirectory, card.Id, normalized))
                {
                    var absolute = Path.GetFullPath(
                        Path.Combine(projectRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));
                    var rootFull = Path.GetFullPath(projectRoot)
                        .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (absolute.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                    {
                        if (File.Exists(absolute))
                        {
                            File.Delete(absolute);
                        }
                        else if (Directory.Exists(absolute))
                        {
                            Directory.Delete(absolute, recursive: true);
                        }
                    }
                }

                return DodaluBoardUpdate<object?>.Save(null);
            },
            cancellationToken);
    }

    public async Task ReorderAsync(
        string projectRoot,
        string cardId,
        IReadOnlyList<string> orderedPaths,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);
        ArgumentNullException.ThrowIfNull(orderedPaths);

        await _store.UpdateStateAsync(
            projectRoot,
            board =>
            {
                var card = FindCard(board, cardId);
                if (card.Attachments is null || card.Attachments.Count == 0)
                {
                    return DodaluBoardUpdate<object?>.NoChange(null);
                }

                if (orderedPaths.Count != card.Attachments.Count)
                {
                    return DodaluBoardUpdate<object?>.NoChange(null);
                }

                var byPath = card.Attachments.ToDictionary(
                    attachment => BackingDocumentConventions.NormalizePath(attachment.Path),
                    StringComparer.OrdinalIgnoreCase);
                var reordered = new List<CardAttachment>();
                foreach (var path in orderedPaths)
                {
                    if (string.IsNullOrWhiteSpace(path))
                    {
                        return DodaluBoardUpdate<object?>.NoChange(null);
                    }

                    var normalized = BackingDocumentConventions.NormalizePath(path);
                    if (!byPath.TryGetValue(normalized, out var attachment))
                    {
                        return DodaluBoardUpdate<object?>.NoChange(null);
                    }

                    reordered.Add(attachment);
                }

                if (reordered.Count != card.Attachments.Count)
                {
                    return DodaluBoardUpdate<object?>.NoChange(null);
                }

                card.Attachments = DodaluBoardRules.NormalizeAttachments(reordered);
                return DodaluBoardUpdate<object?>.Save(null);
            },
            cancellationToken);
    }

    public async Task SetShowOnFaceAsync(
        string projectRoot,
        string cardId,
        string relativePath,
        bool showOnFace,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        var normalized = BackingDocumentConventions.NormalizePath(relativePath);
        await _store.UpdateStateAsync(
            projectRoot,
            board =>
            {
                var card = FindCard(board, cardId);
                if (DodaluBoardRules.IsBucket(card))
                {
                    throw new InvalidOperationException("Buckets cannot have attachments.");
                }

                if (card.Attachments is null || card.Attachments.Count == 0)
                {
                    return DodaluBoardUpdate<object?>.NoChange(null);
                }

                var target = card.Attachments.FirstOrDefault(attachment =>
                    string.Equals(
                        BackingDocumentConventions.NormalizePath(attachment.Path),
                        normalized,
                        StringComparison.OrdinalIgnoreCase));
                if (target is null)
                {
                    return DodaluBoardUpdate<object?>.NoChange(null);
                }

                if (showOnFace && !IsImagePath(target.Path))
                {
                    throw new InvalidOperationException("Only image attachments can be shown on the card face.");
                }

                foreach (var attachment in card.Attachments)
                {
                    attachment.ShowOnFace = showOnFace
                        && string.Equals(
                            BackingDocumentConventions.NormalizePath(attachment.Path),
                            normalized,
                            StringComparison.OrdinalIgnoreCase);
                }

                card.Attachments = DodaluBoardRules.NormalizeAttachments(card.Attachments);
                return DodaluBoardUpdate<object?>.Save(null);
            },
            cancellationToken);
    }

    public static void CopyDirectoryPublic(string sourceDir, string destinationDir) =>
        CopyDirectory(sourceDir, destinationDir);

    /// <inheritdoc cref="MakeUniqueFileName"/>
    public static string MakeUniqueFileNamePublic(string folderAbsolute, string preferredFileName) =>
        MakeUniqueFileName(folderAbsolute, preferredFileName);

    public static string MakeUniqueFileName(string folderAbsolute, string preferredFileName)
    {
        var safe = string.Join("_", preferredFileName.Split(Path.GetInvalidFileNameChars()));
        if (string.IsNullOrWhiteSpace(safe))
        {
            safe = "attachment.bin";
        }

        var destination = Path.Combine(folderAbsolute, safe);
        if (!File.Exists(destination) && !Directory.Exists(destination))
        {
            return safe;
        }

        var stem = Path.GetFileNameWithoutExtension(safe);
        var ext = Path.GetExtension(safe);
        // Folders often have no extension — uniquify the whole name.
        if (string.IsNullOrEmpty(ext) && !safe.Contains('.', StringComparison.Ordinal))
        {
            stem = safe;
            ext = "";
        }

        for (var i = 2; i < 10_000; i++)
        {
            var candidate = $"{stem}-{i}{ext}";
            var candidatePath = Path.Combine(folderAbsolute, candidate);
            if (!File.Exists(candidatePath) && !Directory.Exists(candidatePath))
            {
                return candidate;
            }
        }

        return $"{stem}-{Guid.NewGuid():N}{ext}";
    }

    private async Task EnsureBackingDocumentAsync(
        string projectRoot,
        string cardId,
        CancellationToken cancellationToken)
    {
        await _backingDocuments.EnsureAndReadAsync(projectRoot, cardId, cancellationToken);
    }

    private static void CopyDirectory(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var dest = Path.Combine(destinationDir, Path.GetFileName(file));
            File.Copy(file, dest, overwrite: false);
        }

        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            CopyDirectory(dir, Path.Combine(destinationDir, Path.GetFileName(dir)));
        }
    }

    private static void DeleteWrittenFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Best-effort cleanup after a failed attach.
            }
        }
    }

    private static void DeleteWrittenDirectories(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup after a failed attach.
            }
        }
    }

    private static string NormalizeSource(string? source)
    {
        var value = string.IsNullOrWhiteSpace(source)
            ? CardAttachmentSources.Drop
            : source.Trim().ToLowerInvariant();
        return value is CardAttachmentSources.Paste
            or CardAttachmentSources.Drop
            or CardAttachmentSources.Browse
            or CardAttachmentSources.Link
            ? value
            : CardAttachmentSources.Drop;
    }

    private static CardRecord FindCard(DodaluState board, string cardId)
    {
        var card = board.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, cardId, StringComparison.OrdinalIgnoreCase));
        if (card is null)
        {
            throw new InvalidOperationException($"Card '{cardId}' was not found.");
        }

        return card;
    }
}

public sealed record CardAttachmentLinkResult(
    bool Linked,
    bool AlreadyLinked,
    CardAttachment? Attachment);
