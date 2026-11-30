using System.Text;
using System.Text.RegularExpressions;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

/// <summary>
/// Builds and applies card clipboard payloads (cut/copy/paste, same-board and cross-board).
/// </summary>
public sealed class CardClipboardOperations
{
    private readonly DodaluBoardStore _store;
    private readonly DodaluWorkStore _workStore;
    private readonly CardAttachmentService _attachments;

    public CardClipboardOperations(DodaluBoardStore store)
        : this(store, new DodaluWorkStore(), new CardAttachmentService(store))
    {
    }

    public CardClipboardOperations(
        DodaluBoardStore store,
        DodaluWorkStore workStore,
        CardAttachmentService attachments)
    {
        _store = store;
        _workStore = workStore;
        _attachments = attachments;
    }

    public async Task<CardClipboardPayload> BuildPayloadAsync(
        string projectRoot,
        IReadOnlyList<string> selectedCardIds,
        string mode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentNullException.ThrowIfNull(selectedCardIds);

        var state = await _store.LoadStateAsync(projectRoot, cancellationToken);
        var work = await _workStore.LoadAsync(projectRoot, cancellationToken);
        var selected = selectedCardIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var byId = state.Cards.ToDictionary(card => card.Id, StringComparer.OrdinalIgnoreCase);
        var roots = new List<CardRecord>();
        foreach (var card in state.Cards.OrderBy(c => c.Index).ThenBy(c => c.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (!selected.Contains(card.Id))
            {
                continue;
            }

            // Skip children when their bucket is also selected — they nest under the bucket.
            if (card.Parent is { } parent
                && string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(parent.Id)
                && selected.Contains(parent.Id))
            {
                continue;
            }

            roots.Add(card);
        }

        var tagTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<CardClipboardItem>();
        foreach (var root in roots)
        {
            items.Add(await CaptureItemAsync(
                projectRoot,
                state,
                work,
                root,
                byId,
                selected,
                includeUnselectedChildren: true,
                tagTitles,
                cancellationToken));
        }

        var tags = state.Tags
            .Where(tag => tagTitles.Contains(tag.Title) || tagTitles.Contains(tag.Id))
            .Select(tag => new CardClipboardTag
            {
                Title = string.IsNullOrWhiteSpace(tag.Title) ? tag.Id : tag.Title,
                Color = string.IsNullOrWhiteSpace(tag.Color) ? TagColorPalette.Default : tag.Color
            })
            .GroupBy(tag => tag.Title, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        return new CardClipboardPayload
        {
            Mode = string.Equals(mode, "cut", StringComparison.OrdinalIgnoreCase) ? "cut" : "copy",
            SourceProjectRoot = Path.GetFullPath(projectRoot),
            SourceProjectId = state.ProjectId,
            Items = items,
            Tags = tags
        };
    }

    /// <summary>
    /// Bytes that would be deep-copied for a cross-board paste (for confirm threshold).
    /// </summary>
    public static long MeasureDeepCopyBytes(CardClipboardPayload payload)
    {
        long total = 0;
        foreach (var item in EnumerateItems(payload.Items))
        {
            foreach (var attachment in item.Attachments)
            {
                if (string.IsNullOrWhiteSpace(attachment.AbsolutePath))
                {
                    continue;
                }

                try
                {
                    total += AttachmentCopySizing.MeasureBytes(attachment.AbsolutePath);
                }
                catch
                {
                    // Skip unreadable — paste will skip silently.
                }
            }
        }

        return total;
    }

    public async Task<CardClipboardPasteResult> PasteAsync(
        string destinationProjectRoot,
        CardClipboardPayload payload,
        CardClipboardPasteTarget target,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationProjectRoot);
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(target);

        if (payload.Items.Count == 0)
        {
            return new CardClipboardPasteResult { Ok = false, Error = "Clipboard has no cards." };
        }

        var sameProject = payload.IsSameProject(destinationProjectRoot);
        if (sameProject && payload.IsCut)
        {
            return await MoveSameBoardAsync(destinationProjectRoot, payload, target, cancellationToken);
        }

        return await CopyIntoBoardAsync(
            destinationProjectRoot,
            payload,
            target,
            crossBoard: !sameProject,
            removeSourcesAfter: !sameProject && payload.IsCut,
            cancellationToken);
    }

    private async Task<CardClipboardPasteResult> MoveSameBoardAsync(
        string projectRoot,
        CardClipboardPayload payload,
        CardClipboardPasteTarget target,
        CancellationToken cancellationToken)
    {
        var rootIds = payload.Items.Select(item => item.SourceId).ToList();
        var result = await _store.UpdateStateAsync(
            projectRoot,
            board =>
            {
                // Unarchive if needed, then move.
                foreach (var id in EnumerateItems(payload.Items).Select(i => i.SourceId))
                {
                    var card = board.Cards.FirstOrDefault(c =>
                        string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (card is null)
                    {
                        continue;
                    }

                    card.IsArchived = false;
                    card.ArchivedAtUtc = null;
                }

                if (!DodaluBoardRules.MoveCardsBefore(board, rootIds, target.Parent, target.BeforeCardId))
                {
                    // Still treat as success when only unarchive happened, or no-op move.
                    return DodaluBoardUpdate<CardClipboardPasteResult>.Save(
                        new CardClipboardPasteResult
                        {
                            Ok = true,
                            WasSameBoardMove = true,
                            ConvertedCutToCopy = true,
                            MovedCardIds = rootIds
                        });
                }

                return DodaluBoardUpdate<CardClipboardPasteResult>.Save(
                    new CardClipboardPasteResult
                    {
                        Ok = true,
                        WasSameBoardMove = true,
                        ConvertedCutToCopy = true,
                        MovedCardIds = rootIds
                    });
            },
            cancellationToken);

        return result.Result;
    }

    private async Task<CardClipboardPasteResult> CopyIntoBoardAsync(
        string destinationProjectRoot,
        CardClipboardPayload payload,
        CardClipboardPasteTarget target,
        bool crossBoard,
        bool removeSourcesAfter,
        CancellationToken cancellationToken)
    {
        var failures = new List<string>();
        var createdIds = new List<string>();
        var idMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var pendingSpecs = new List<(string NewId, string? Markdown, string? OldId, bool RewriteAttachments)>();
        var pendingAttachments = new List<(string NewId, CardClipboardItem Item, bool CrossBoard)>();
        var pendingEstimates = new List<(string NewId, decimal Estimate)>();

        var update = await _store.UpdateStateAsync(
            destinationProjectRoot,
            board =>
            {
                EnsureTags(board, payload.Tags);

                if (string.Equals(target.Parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
                {
                    var bucket = DodaluBoardRules.FindCard(board, target.Parent.Id);
                    if (!DodaluBoardRules.IsBucket(bucket))
                    {
                        throw new InvalidOperationException($"Paste target bucket '{target.Parent.Id}' was not found.");
                    }

                    if (payload.Items.Any(item =>
                            string.Equals(item.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase)))
                    {
                        throw new InvalidOperationException("Buckets cannot be placed inside buckets.");
                    }
                }
                else
                {
                    DodaluBoardRules.EnsureStageExists(board, target.Parent.Id);
                }

                var createdRoots = new List<string>();
                foreach (var item in payload.Items)
                {
                    try
                    {
                        var newId = CreateItemTree(
                            board,
                            item,
                            target.Parent,
                            crossBoard,
                            idMap,
                            pendingSpecs,
                            pendingAttachments,
                            pendingEstimates);
                        createdRoots.Add(newId);
                        createdIds.Add(newId);
                        foreach (var child in item.Children)
                        {
                            // children already created under bucket; track ids
                            if (idMap.TryGetValue(child.SourceId, out var childId))
                            {
                                createdIds.Add(childId);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{item.Title}: {ex.Message}");
                    }
                }

                if (createdRoots.Count == 0)
                {
                    return DodaluBoardUpdate<bool>.NoChange(false);
                }

                DodaluBoardRules.MoveCardsBefore(board, createdRoots, target.Parent, target.BeforeCardId);
                return DodaluBoardUpdate<bool>.Save(true);
            },
            cancellationToken);

        if (!update.Result && createdIds.Count == 0)
        {
            return new CardClipboardPasteResult
            {
                Ok = false,
                Error = failures.Count > 0
                    ? string.Join("; ", failures)
                    : "Nothing was pasted.",
                Failures = failures
            };
        }

        // Spec files + attachment copies after state save (paths need card ids).
        var destState = await _store.LoadStateAsync(destinationProjectRoot, cancellationToken);
        foreach (var (newId, markdown, oldId, rewrite) in pendingSpecs)
        {
            try
            {
                await WriteSpecAsync(
                    destinationProjectRoot,
                    destState,
                    newId,
                    markdown,
                    oldId,
                    rewrite,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                failures.Add($"Spec {newId}: {ex.Message}");
            }
        }

        foreach (var (newId, item, itemCrossBoard) in pendingAttachments)
        {
            try
            {
                await ApplyAttachmentsForCopyAsync(
                    destinationProjectRoot,
                    destState,
                    newId,
                    item,
                    itemCrossBoard,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                failures.Add($"Attachments {newId}: {ex.Message}");
            }
        }

        if (destState.Features.UsesEffort)
        {
            foreach (var (newId, estimate) in pendingEstimates)
            {
                try
                {
                    await _workStore.UpdateAsync(
                        destinationProjectRoot,
                        file =>
                        {
                            if (!file.Cards.TryGetValue(newId, out var log))
                            {
                                log = new CardWorkLog();
                                file.Cards[newId] = log;
                            }

                            log.InitialEstimate = estimate;
                            return true;
                        },
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    failures.Add($"Effort {newId}: {ex.Message}");
                }
            }
        }

        var removed = new List<string>();
        if (removeSourcesAfter)
        {
            try
            {
                removed.AddRange(await RemoveSourcesAsync(payload, cancellationToken));
            }
            catch (Exception ex)
            {
                failures.Add($"Remove sources: {ex.Message}");
            }
        }

        return new CardClipboardPasteResult
        {
            Ok = createdIds.Count > 0,
            ConvertedCutToCopy = payload.IsCut,
            CreatedCardIds = createdIds,
            RemovedSourceIds = removed,
            Failures = failures,
            Error = failures.Count > 0 && createdIds.Count == 0
                ? string.Join("; ", failures)
                : null
        };
    }

    private async Task<IReadOnlyList<string>> RemoveSourcesAsync(
        CardClipboardPayload payload,
        CancellationToken cancellationToken)
    {
        var sourceRoot = payload.SourceProjectRoot;
        var ids = EnumerateItems(payload.Items).Select(i => i.SourceId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var state = await _store.LoadStateAsync(sourceRoot, cancellationToken);
        if (state.Features.UsesCardArchive)
        {
            var archived = await _store.UpdateStateAsync(
                sourceRoot,
                board =>
                {
                    var cascade = DodaluBoardRules.ExpandBucketCascadeIds(board, ids)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var list = new List<string>();
                    var at = DateTimeOffset.UtcNow;
                    foreach (var card in board.Cards.Where(c => cascade.Contains(c.Id)))
                    {
                        if (card.IsArchived)
                        {
                            continue;
                        }

                        card.IsArchived = true;
                        card.ArchivedAtUtc = at;
                        list.Add(card.Id);
                    }

                    return list.Count == 0
                        ? DodaluBoardUpdate<List<string>>.NoChange([])
                        : DodaluBoardUpdate<List<string>>.Save(list);
                },
                cancellationToken);
            return archived.Result;
        }

        var deleted = await _store.UpdateStateAsync(
            sourceRoot,
            board =>
            {
                var cascade = DodaluBoardRules.ExpandBucketCascadeIds(board, ids)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var list = board.Cards.Where(c => cascade.Contains(c.Id)).Select(c => c.Id).ToList();
                if (list.Count == 0)
                {
                    return DodaluBoardUpdate<List<(string Id, string? BackingDoc)>>.NoChange([]);
                }

                var snapshot = board.Cards
                    .Where(c => cascade.Contains(c.Id))
                    .Select(c => (c.Id, c.BackingDoc))
                    .ToList();
                board.Cards.RemoveAll(c => cascade.Contains(c.Id));
                return DodaluBoardUpdate<List<(string Id, string? BackingDoc)>>.Save(snapshot);
            },
            cancellationToken);

        if (deleted.Result.Count > 0)
        {
            var specDir = state.SpecDocumentsDirectory;
            foreach (var (id, backingDoc) in deleted.Result)
            {
                CardAttachmentService.DeleteCardOwnedFiles(sourceRoot, specDir, id, backingDoc);
            }

            await _workStore.UpdateAsync(
                sourceRoot,
                file =>
                {
                    foreach (var (id, _) in deleted.Result)
                    {
                        file.Cards.Remove(id);
                    }

                    return true;
                },
                cancellationToken);
        }

        return deleted.Result.Select(x => x.Id).ToList();
    }

    private string CreateItemTree(
        DodaluState board,
        CardClipboardItem item,
        CardParent parent,
        bool crossBoard,
        Dictionary<string, string> idMap,
        List<(string NewId, string? Markdown, string? OldId, bool RewriteAttachments)> pendingSpecs,
        List<(string NewId, CardClipboardItem Item, bool CrossBoard)> pendingAttachments,
        List<(string NewId, decimal Estimate)> pendingEstimates)
    {
        var newId = CardIds.AllocateNextId(board);
        idMap[item.SourceId] = newId;

        var isBucket = string.Equals(item.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase);
        var card = new CardRecord
        {
            Id = newId,
            Title = DodaluBoardRules.Truncate(
                string.IsNullOrWhiteSpace(item.Title) ? "Untitled card" : item.Title.Trim(),
                DodaluState.MaxTitleLength),
            Kind = isBucket ? CardKinds.Bucket : CardKinds.Card,
            Parent = parent.Clone(),
            Index = item.Index > 0 ? item.Index : 10,
            Summary = isBucket
                ? null
                : (string.IsNullOrWhiteSpace(item.Summary) ? null : item.Summary),
            Tags = [],
            IsArchived = false,
            ArchivedAtUtc = null,
            Attachments = null
        };

        if (isBucket)
        {
            if (!string.Equals(parent.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Buckets must paste into a stage.");
            }

            DodaluBoardRules.SetParentStage(card, parent.Id);
        }
        else if (string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            DodaluBoardRules.SetParentBucket(card, parent.Id);
        }
        else
        {
            DodaluBoardRules.SetParentStage(card, parent.Id);
        }

        TagAssignment.ApplyToCard(board, card, item.TagTitles, addTags: null, removeTags: null);

        if (!isBucket)
        {
            if (item.Attachments.Count > 0)
            {
                // Managed folder files always copy; out-of-folder links stay shallow
                // until a cross-board copy (then they land in the new card folder).
                pendingAttachments.Add((newId, item, crossBoard));
            }

            if (item.HadSpec || !string.IsNullOrWhiteSpace(item.SpecMarkdown))
            {
                var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(board.SpecDocumentsDirectory);
                card.BackingDoc = $"{directory}/{newId}.md";
                var rewritePaths = crossBoard
                    || item.Attachments.Any(a =>
                        CardAttachmentService.IsDodaluManagedPath(
                            board.SpecDocumentsDirectory,
                            item.SourceId,
                            a.RelativePath));
                pendingSpecs.Add((newId, item.SpecMarkdown, item.SourceId, rewritePaths));
            }

            if (item.InitialEstimate is { } estimate && estimate > 0)
            {
                pendingEstimates.Add((newId, estimate));
            }
        }

        board.Cards.Add(card);

        if (isBucket)
        {
            var childParent = CardParent.ForBucket(newId);
            foreach (var child in item.Children.OrderBy(c => c.Index).ThenBy(c => c.SourceId))
            {
                CreateItemTree(
                    board,
                    child,
                    childParent,
                    crossBoard,
                    idMap,
                    pendingSpecs,
                    pendingAttachments,
                    pendingEstimates);
            }
        }

        return newId;
    }

    private async Task WriteSpecAsync(
        string projectRoot,
        DodaluState state,
        string newId,
        string? markdown,
        string? oldId,
        bool rewriteAttachmentPaths,
        CancellationToken cancellationToken)
    {
        var card = DodaluBoardRules.FindCard(state, newId);
        var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(state.SpecDocumentsDirectory);
        var relative = string.IsNullOrWhiteSpace(card.BackingDoc)
            ? $"{directory}/{newId}.md"
            : BackingDocumentConventions.NormalizePath(card.BackingDoc);
        var absolute = Path.GetFullPath(Path.Combine(projectRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);

        var body = markdown ?? "";
        if (rewriteAttachmentPaths && !string.IsNullOrWhiteSpace(oldId))
        {
            body = RewriteSpecAttachmentPaths(body, state.SpecDocumentsDirectory, oldId!, newId);
        }

        await File.WriteAllTextAsync(absolute, body, Encoding.UTF8, cancellationToken);

        if (!string.Equals(card.BackingDoc, relative, StringComparison.Ordinal))
        {
            await _store.UpdateStateAsync(
                projectRoot,
                board =>
                {
                    var c = board.Cards.FirstOrDefault(x =>
                        string.Equals(x.Id, newId, StringComparison.OrdinalIgnoreCase));
                    if (c is null)
                    {
                        return DodaluBoardUpdate<bool>.NoChange(false);
                    }

                    c.BackingDoc = relative;
                    return DodaluBoardUpdate<bool>.Save(true);
                },
                cancellationToken);
        }
    }

    private async Task ApplyAttachmentsForCopyAsync(
        string projectRoot,
        DodaluState state,
        string newId,
        CardClipboardItem item,
        bool crossBoard,
        CancellationToken cancellationToken)
    {
        var mapped = new List<CardAttachment>();
        foreach (var source in item.Attachments)
        {
            if (string.IsNullOrWhiteSpace(source.RelativePath))
            {
                continue;
            }

            var relative = BackingDocumentConventions.NormalizePath(source.RelativePath);
            var managed = CardAttachmentService.IsDodaluManagedPath(
                state.SpecDocumentsDirectory,
                item.SourceId,
                relative);

            // Same-board: out-of-folder links stay shallow. Cross-board: copy into card folder.
            if (!crossBoard && !managed)
            {
                mapped.Add(new CardAttachment
                {
                    Path = relative,
                    Source = source.Source ?? CardAttachmentSources.Link,
                    ShowOnFace = source.ShowOnFace,
                    AddedUtc = DateTimeOffset.UtcNow
                });
                continue;
            }

            if (string.IsNullOrWhiteSpace(source.AbsolutePath))
            {
                continue;
            }

            string full;
            try
            {
                full = Path.GetFullPath(source.AbsolutePath);
            }
            catch
            {
                continue;
            }

            if (!File.Exists(full) && !Directory.Exists(full))
            {
                continue;
            }

            var folderAbs = CardAttachmentService.GetAttachmentsFolderAbsolute(
                projectRoot,
                state.SpecDocumentsDirectory,
                newId);
            Directory.CreateDirectory(folderAbs);

            var fileName = Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(fileName))
            {
                continue;
            }

            var destName = CardAttachmentService.MakeUniqueFileNamePublic(folderAbs, fileName);
            var destAbs = Path.Combine(folderAbs, destName);
            try
            {
                if (Directory.Exists(full))
                {
                    CardAttachmentService.CopyDirectoryPublic(full, destAbs);
                }
                else
                {
                    File.Copy(full, destAbs, overwrite: false);
                }
            }
            catch
            {
                continue;
            }

            var destRelative = CardAttachmentService.GetAttachmentsFolderRelative(
                state.SpecDocumentsDirectory,
                newId) + "/" + destName;
            mapped.Add(new CardAttachment
            {
                Path = BackingDocumentConventions.NormalizePath(destRelative),
                Source = source.Source ?? CardAttachmentSources.Drop,
                ShowOnFace = source.ShowOnFace,
                AddedUtc = DateTimeOffset.UtcNow
            });
        }

        if (mapped.Count == 0)
        {
            return;
        }

        // Only one showOnFace.
        var faceSet = false;
        foreach (var attachment in mapped)
        {
            if (attachment.ShowOnFace)
            {
                if (faceSet || !CardAttachmentService.IsImagePath(attachment.Path))
                {
                    attachment.ShowOnFace = false;
                }
                else
                {
                    faceSet = true;
                }
            }
        }

        await _store.UpdateStateAsync(
            projectRoot,
            board =>
            {
                var card = board.Cards.FirstOrDefault(c =>
                    string.Equals(c.Id, newId, StringComparison.OrdinalIgnoreCase));
                if (card is null)
                {
                    return DodaluBoardUpdate<bool>.NoChange(false);
                }

                card.Attachments = mapped;
                return DodaluBoardUpdate<bool>.Save(true);
            },
            cancellationToken);
    }

    private async Task<CardClipboardItem> CaptureItemAsync(
        string projectRoot,
        DodaluState state,
        DodaluWorkFile work,
        CardRecord card,
        IReadOnlyDictionary<string, CardRecord> byId,
        HashSet<string> selected,
        bool includeUnselectedChildren,
        HashSet<string> tagTitles,
        CancellationToken cancellationToken)
    {
        foreach (var tagId in card.Tags ?? [])
        {
            var tag = state.Tags.FirstOrDefault(t =>
                string.Equals(t.Id, tagId, StringComparison.OrdinalIgnoreCase));
            if (tag is not null)
            {
                tagTitles.Add(string.IsNullOrWhiteSpace(tag.Title) ? tag.Id : tag.Title);
            }
        }

        string? markdown = null;
        var hadSpec = false;
        if (!DodaluBoardRules.IsBucket(card))
        {
            var relative = card.BackingDoc;
            if (string.IsNullOrWhiteSpace(relative))
            {
                var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(state.SpecDocumentsDirectory);
                var candidate = Path.Combine(projectRoot, directory, $"{card.Id}.md");
                if (File.Exists(candidate))
                {
                    relative = $"{directory}/{card.Id}.md";
                }
            }

            if (!string.IsNullOrWhiteSpace(relative))
            {
                var abs = Path.GetFullPath(Path.Combine(
                    projectRoot,
                    relative.Replace('/', Path.DirectorySeparatorChar)));
                if (File.Exists(abs))
                {
                    hadSpec = true;
                    markdown = await File.ReadAllTextAsync(abs, Encoding.UTF8, cancellationToken);
                }
            }
        }

        var attachments = new List<CardClipboardAttachment>();
        foreach (var attachment in card.Attachments ?? [])
        {
            if (string.IsNullOrWhiteSpace(attachment.Path))
            {
                continue;
            }

            var relative = BackingDocumentConventions.NormalizePath(attachment.Path);
            var absolute = Path.GetFullPath(Path.Combine(
                projectRoot,
                relative.Replace('/', Path.DirectorySeparatorChar)));
            attachments.Add(new CardClipboardAttachment
            {
                RelativePath = relative,
                AbsolutePath = absolute,
                Source = attachment.Source,
                ShowOnFace = attachment.ShowOnFace,
                IsDirectory = Directory.Exists(absolute)
            });
        }

        decimal? estimate = null;
        if (work.Cards.TryGetValue(card.Id, out var log) && log.InitialEstimate is { } value)
        {
            estimate = value;
        }

        var item = new CardClipboardItem
        {
            SourceId = card.Id,
            Title = card.Title,
            Kind = DodaluBoardRules.IsBucket(card) ? CardKinds.Bucket : CardKinds.Card,
            Summary = card.Summary,
            TagTitles = (card.Tags ?? [])
                .Select(id =>
                {
                    var tag = state.Tags.FirstOrDefault(t =>
                        string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
                    return tag is null
                        ? id
                        : (string.IsNullOrWhiteSpace(tag.Title) ? tag.Id : tag.Title);
                })
                .ToList(),
            SpecMarkdown = markdown,
            HadSpec = hadSpec,
            Attachments = attachments,
            InitialEstimate = estimate,
            Index = card.Index
        };

        if (DodaluBoardRules.IsBucket(card))
        {
            var children = state.Cards
                .Where(c => c.Parent?.IsBucket(card.Id) == true)
                .Where(c => includeUnselectedChildren || selected.Contains(c.Id))
                .OrderBy(c => c.Index)
                .ThenBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
                .ToList();
            foreach (var child in children)
            {
                item.Children.Add(await CaptureItemAsync(
                    projectRoot,
                    state,
                    work,
                    child,
                    byId,
                    selected,
                    includeUnselectedChildren: true,
                    tagTitles,
                    cancellationToken));
            }
        }

        return item;
    }

    private static void EnsureTags(DodaluState board, IReadOnlyList<CardClipboardTag> tags)
    {
        foreach (var tag in tags)
        {
            if (string.IsNullOrWhiteSpace(tag.Title))
            {
                continue;
            }

            TagAssignment.EnsureTag(board, tag.Title, tag.Color);
        }
    }

    public static string RewriteSpecAttachmentPaths(
        string markdown,
        string? specDocumentsDirectory,
        string oldId,
        string newId)
    {
        if (string.IsNullOrEmpty(markdown)
            || string.IsNullOrWhiteSpace(oldId)
            || string.IsNullOrWhiteSpace(newId)
            || string.Equals(oldId, newId, StringComparison.OrdinalIgnoreCase))
        {
            return markdown;
        }

        var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(specDocumentsDirectory);
        var oldPrefix = $"{directory}/{oldId}";
        var newPrefix = $"{directory}/{newId}";
        // Rewrite path references; do not rewrite #00042 card refs.
        return Regex.Replace(
            markdown,
            Regex.Escape(oldPrefix),
            newPrefix.Replace("$", "$$"),
            RegexOptions.IgnoreCase);
    }

    private static IEnumerable<CardClipboardItem> EnumerateItems(IEnumerable<CardClipboardItem> roots)
    {
        foreach (var item in roots)
        {
            yield return item;
            foreach (var child in EnumerateItems(item.Children))
            {
                yield return child;
            }
        }
    }
}
