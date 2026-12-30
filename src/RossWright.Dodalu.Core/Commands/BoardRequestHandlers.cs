using RossWright.MetalChain;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core.Commands;

public sealed class GetBoardHandler(DodaluBoardStore store)
    : IRequestHandler<GetBoardRequest, GetBoardResult>
{
    public async Task<GetBoardResult> Handle(GetBoardRequest request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        var board = await store.LoadStateAsync(request.ProjectRoot, cancellationToken);
        return new GetBoardResult(
            Path.GetFullPath(request.ProjectRoot),
            store.GetContentPath(request.ProjectRoot),
            board);
    }
}

public sealed class ListCardsHandler(DodaluBoardStore store)
    : IRequestHandler<ListCardsRequest, ListCardsResult>
{
    public async Task<ListCardsResult> Handle(ListCardsRequest request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        if (request.Parent is not null && !string.IsNullOrWhiteSpace(request.Stage))
        {
            throw new InvalidOperationException(
                "list_cards accepts stage or parent, not both.");
        }

        var board = await store.LoadStateAsync(request.ProjectRoot, cancellationToken);
        IEnumerable<CardRecord> query = board.Cards.Where(card => !card.IsArchived);
        if (request.Parent is not null)
        {
            var parent = NormalizeListParent(request.Parent);
            query = query.Where(card => card.Parent?.EqualsParent(parent) == true);
        }
        else if (!string.IsNullOrWhiteSpace(request.Stage))
        {
            var stageId = request.Stage.Trim();
            if (request.IncludeContained)
            {
                query = query.Where(card =>
                    DodaluBoardRules.IsTopLevelInStage(card, stageId)
                    || (card.Parent?.Type is not null
                        && string.Equals(
                            card.Parent.Type,
                            CardParentTypes.Bucket,
                            StringComparison.OrdinalIgnoreCase)
                        && string.Equals(
                            DodaluBoardRules.GetParentStageId(board, card),
                            stageId,
                            StringComparison.OrdinalIgnoreCase)));
            }
            else
            {
                query = query.Where(card => DodaluBoardRules.IsTopLevelInStage(card, stageId));
            }
        }

        var cards = query
            .OrderBy(card => card.Index)
            .ThenBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(card => card.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ListCardsResult(cards.Count, cards);
    }

    private static CardParent NormalizeListParent(CardParent parent)
    {
        var type = parent.Type?.Trim() ?? "";
        var id = parent.Id?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new InvalidOperationException("parent.id is required.");
        }

        if (string.Equals(type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase))
        {
            return CardParent.ForStage(id);
        }

        if (string.Equals(type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            return CardParent.ForBucket(id);
        }

        throw new InvalidOperationException("parent.type must be 'stage' or 'bucket'.");
    }
}

public sealed class CreateCardHandler(DodaluBoardStore store)
    : IRequestHandler<CreateCardRequest, CreateCardResult>
{
    public async Task<CreateCardResult> Handle(CreateCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.Card);
        if (string.IsNullOrWhiteSpace(request.Card.Title))
        {
            throw new InvalidOperationException("create_card requires title.");
        }

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                var defaultStage = board.Stages.OrderBy(stage => stage.Index).Select(stage => stage.Id).FirstOrDefault()
                    ?? "to-do";
                var card = request.Card.ToCard();
                card.Id = CardIds.AllocateNextId(board);
                if (DodaluBoardRules.IsBucket(card))
                {
                    var stageId = card.Parent is { } bucketParent
                        && string.Equals(bucketParent.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(bucketParent.Id)
                        ? bucketParent.Id
                        : request.Card.Stage ?? defaultStage;
                    DodaluBoardRules.EnsureStageExists(board, stageId);
                    DodaluBoardRules.SetParentStage(card, stageId);
                    card.Summary = null;
                    card.BackingDoc = null;
                }
                else if (card.Parent is { } cardParent
                    && string.Equals(cardParent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(cardParent.Id))
                {
                    var bucket = DodaluBoardRules.FindCard(board, cardParent.Id);
                    if (!DodaluBoardRules.IsBucket(bucket))
                    {
                        throw new InvalidOperationException($"Card '{cardParent.Id}' is not a bucket.");
                    }

                    DodaluBoardRules.SetParentBucket(card, bucket.Id);
                }
                else if (card.Parent is { } stageParent
                    && string.Equals(stageParent.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(stageParent.Id))
                {
                    DodaluBoardRules.EnsureStageExists(board, stageParent.Id);
                    DodaluBoardRules.SetParentStage(card, stageParent.Id);
                }
                else
                {
                    var stageId = request.Card.Stage ?? defaultStage;
                    DodaluBoardRules.EnsureStageExists(board, stageId);
                    DodaluBoardRules.SetParentStage(card, stageId);
                }

                if (card.Index <= 0)
                {
                    card.Index = DodaluBoardRules.NextOrder(board, card.Parent ?? CardParent.ForStage(defaultStage));
                }

                TagAssignment.ApplyToCard(
                    board,
                    card,
                    request.Card.Tags ?? request.Card.AddTags,
                    addTags: null,
                    removeTags: null);

                board.Cards.Add(card);
                return DodaluBoardUpdate<CreateCardResult>.Save(new CreateCardResult(true, card));
            },
            cancellationToken);

        return result.Result;
    }
}

public sealed class UpdateCardHandler(DodaluBoardStore store)
    : IRequestHandler<UpdateCardRequest, UpdateCardResult>
{
    public async Task<UpdateCardResult> Handle(UpdateCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.Card);
        if (string.IsNullOrWhiteSpace(request.Card.Id))
        {
            throw new InvalidOperationException("update_card requires id.");
        }

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                var card = DodaluBoardRules.FindCard(board, request.Card.Id);
                BoardCardInputApplier.ApplyCardInput(card, request.Card, allowStage: false);
                TagAssignment.ApplyToCard(
                    board,
                    card,
                    request.Card.Tags,
                    request.Card.AddTags,
                    request.Card.RemoveTags);
                return DodaluBoardUpdate<UpdateCardResult>.Save(new UpdateCardResult(true, card));
            },
            cancellationToken);

        return result.Result;
    }
}

public sealed class ReplaceStagesHandler(DodaluBoardStore store)
    : IRequestHandler<ReplaceStagesRequest, ReplaceStagesResult>
{
    public async Task<ReplaceStagesResult> Handle(ReplaceStagesRequest request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.Stages);
        if (request.Stages.Count == 0)
        {
            throw new InvalidOperationException("At least one stage is required.");
        }

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                var stages = request.Stages
                    .Select((stage, index) => new StageDefinition
                    {
                        Id = DodaluBoardRules.NormalizeStageId(stage.Id, stage.Title),
                        Title = stage.Title?.Trim() ?? "",
                        Index = stage.Index > 0 ? stage.Index : (index + 1) * 10,
                        BackgroundColor = DodaluBoardRules.NormalizeColor(stage.BackgroundColor, "#2b3340"),
                        Width = DodaluBoardRules.NormalizeStageWidth(stage.Width)
                    })
                    .ToList();

                var stageIds = stages.Select(stage => stage.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var orphaned = board.Cards
                    .Where(card =>
                        !card.IsArchived
                        && card.Parent is { } parent
                        && string.Equals(parent.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase)
                        && !stageIds.Contains(parent.Id))
                    .Select(card => card.Id)
                    .ToList();
                if (orphaned.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"Cannot remove stages that still contain cards: {string.Join(", ", orphaned)}.");
                }

                board.Stages = stages;
                return DodaluBoardUpdate<ReplaceStagesResult>.Save(new ReplaceStagesResult(true, stages));
            },
            cancellationToken);

        return result.Result;
    }
}

public sealed class ReplaceTagsHandler(DodaluBoardStore store)
    : IRequestHandler<ReplaceTagsRequest, ReplaceTagsResult>
{
    public async Task<ReplaceTagsResult> Handle(ReplaceTagsRequest request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.Tags);

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                var tags = request.Tags
                    .Select(tag => new TagDefinition
                    {
                        Id = DodaluBoardRules.NormalizeTagId(tag.Id, tag.Title),
                        Title = DodaluBoardRules.Truncate(tag.Title?.Trim() ?? "", DodaluState.MaxTagTitleLength),
                        Color = DodaluBoardRules.NormalizeColor(tag.Color, TagColorPalette.Default),
                        ShowOnCards = tag.ShowOnCards == false ? false : null
                    })
                    .Where(tag => !string.IsNullOrWhiteSpace(tag.Title))
                    .ToList();

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var unique = new List<TagDefinition>();
                foreach (var tag in tags)
                {
                    var baseId = tag.Id;
                    var candidate = baseId;
                    var suffix = 2;
                    while (!seen.Add(candidate))
                    {
                        candidate = $"{baseId}-{suffix}";
                        suffix++;
                    }

                    tag.Id = candidate;
                    unique.Add(tag);
                }

                var tagIds = unique.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var canonical = unique.ToDictionary(
                    tag => tag.Id,
                    tag => tag.Id,
                    StringComparer.OrdinalIgnoreCase);
                foreach (var card in board.Cards)
                {
                    card.Tags = DodaluBoardRules.NormalizeCardTagIds(card.Tags, tagIds, canonical);
                }

                board.Tags = unique;
                return DodaluBoardUpdate<ReplaceTagsResult>.Save(new ReplaceTagsResult(true, unique));
            },
            cancellationToken);

        return result.Result;
    }
}

public sealed class UpdateBoardAppearanceHandler(DodaluBoardStore store)
    : IRequestHandler<UpdateBoardAppearanceRequest, UpdateBoardAppearanceResult>
{
    public async Task<UpdateBoardAppearanceResult> Handle(
        UpdateBoardAppearanceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.Appearance);

        store.SetNextUndoCoalesceKey("look:appearance");
        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                board.Appearance = new BoardAppearance
                {
                    BackgroundColor = DodaluBoardRules.NormalizeOptionalColor(
                        request.Appearance.BackgroundColor),
                    CardBackgroundColor = DodaluBoardRules.NormalizeOptionalColor(
                        request.Appearance.CardBackgroundColor),
                    CardForegroundColor = DodaluBoardRules.NormalizeOptionalColor(
                        request.Appearance.CardForegroundColor),
                    SelectionColor = DodaluBoardRules.NormalizeOptionalColor(
                        request.Appearance.SelectionColor),
                    SelectionForegroundColor = DodaluBoardRules.NormalizeOptionalColor(
                        request.Appearance.SelectionForegroundColor),
                    ChangeSelectedCardColors = request.Appearance.ChangeSelectedCardColors,
                    BucketColor = DodaluBoardRules.NormalizeOptionalColor(request.Appearance.BucketColor),
                    BucketForegroundColor = DodaluBoardRules.NormalizeOptionalColor(
                        request.Appearance.BucketForegroundColor),
                    BucketCardColor = DodaluBoardRules.NormalizeOptionalColor(
                        request.Appearance.BucketCardColor),
                    BucketCardForegroundColor = DodaluBoardRules.NormalizeOptionalColor(
                        request.Appearance.BucketCardForegroundColor),
                    WallpaperFile = string.IsNullOrWhiteSpace(request.Appearance.WallpaperFile)
                        ? null
                        : request.Appearance.WallpaperFile.Trim().Replace('\\', '/'),
                    WallpaperMode = WallpaperModes.Normalize(request.Appearance.WallpaperMode),
                    ColumnOpacity = BoardAppearance.NormalizeColumnOpacity(request.Appearance.ColumnOpacity)
                };
                return DodaluBoardUpdate<UpdateBoardAppearanceResult>.Save(
                    new UpdateBoardAppearanceResult(true, board.Appearance));
            },
            cancellationToken);

        return result.Result;
    }
}

public sealed class UpdateBoardPreferencesHandler(DodaluBoardStore store)
    : IRequestHandler<UpdateBoardPreferencesRequest, UpdateBoardPreferencesResult>
{
    public async Task<UpdateBoardPreferencesResult> Handle(
        UpdateBoardPreferencesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                board.SpecDocumentsDirectory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(
                    request.SpecDocumentsDirectory);
                board.SummaryDisplayLength = DodaluBoardRules.NormalizeSummaryDisplayLength(
                    request.SummaryDisplayLength);
                if (request.EffortSuffix is not null)
                {
                    board.EffortSuffix = request.EffortSuffix.Trim();
                }

                return DodaluBoardUpdate<UpdateBoardPreferencesResult>.Save(
                    new UpdateBoardPreferencesResult(
                        true,
                        board.SpecDocumentsDirectory,
                        board.SummaryDisplayLength,
                        board.EffortSuffix));
            },
            cancellationToken);

        return result.Result;
    }
}

public sealed class UpdateBoardFeaturesHandler(DodaluBoardStore store)
    : IRequestHandler<UpdateBoardFeaturesRequest, UpdateBoardFeaturesResult>
{
    public async Task<UpdateBoardFeaturesResult> Handle(
        UpdateBoardFeaturesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.Features);

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                board.Features = new BoardFeatures
                {
                    UseCardArchive = request.Features.UseCardArchive ?? true,
                    UseNumbers = request.Features.UseNumbers ?? true,
                    ShowTagsOnCards = request.Features.ShowTagsOnCards ?? true,
                    ShowAttachmentCount = request.Features.ShowAttachmentCount ?? true,
                    ConfirmAttachmentCopies = request.Features.ConfirmAttachmentCopies ?? true,
                    ConfirmAttachmentCopyOverMb = request.Features.ConfirmAttachmentCopyOverMb
                        ?? (request.Features.ConfirmAttachmentCopies == false ? 1_000_000 : 25),
                    ShowTagFilters = request.Features.ShowTagFilters ?? true,
                    ShowBoardTagFilter = request.Features.ShowBoardTagFilter
                        ?? request.Features.ShowTagFilters
                        ?? true,
                    UseSpecs = request.Features.UseSpecs ?? true,
                    ShowStageCardCounts = request.Features.ShowStageCardCounts
                        ?? request.Features.ShowStageBucketCardCounts
                        ?? true,
                    ShowBucketCardCounts = request.Features.ShowBucketCardCounts
                        ?? request.Features.ShowStageBucketCardCounts
                        ?? true,
                    ShowStageBucketCardCounts =
                        (request.Features.ShowStageCardCounts
                            ?? request.Features.ShowStageBucketCardCounts
                            ?? true)
                        && (request.Features.ShowBucketCardCounts
                            ?? request.Features.ShowStageBucketCardCounts
                            ?? true),
                    UseColumnHeaderCardOps = request.Features.UseColumnHeaderCardOps ?? true,
                    StageTitleOnOwnRow = request.Features.StageTitleOnOwnRow ?? true,
                    CenterStageTitles = request.Features.CenterStageTitles == true,
                    UseEffort = request.Features.UseEffort == true,
                    AllowMcpEffortWrites = request.Features.AllowMcpEffortWrites == true,
                    HideEmptyEffortBubbles = request.Features.HideEmptyEffortBubbles == true,
                    ShowRemainingEffort = request.Features.ShowRemainingEffort != false,
                    ShowSpentEffort = request.Features.ShowSpentEffort == true,
                    ShowProjectPath = request.Features.ShowProjectPath != false,
                    ShowUndoRedo = request.Features.ShowUndoRedo != false,
                    SearchChrome = BoardSearchChrome.Normalize(request.Features.SearchChrome),
                    SearchIncludeSpecs = request.Features.SearchIncludeSpecs == true,
                    ArchiveChrome = BoardArchiveChrome.Normalize(request.Features.ArchiveChrome),
                    CoverImagePosition = BoardCoverImagePosition.Normalize(request.Features.CoverImagePosition)
                };
                return DodaluBoardUpdate<UpdateBoardFeaturesResult>.Save(
                    new UpdateBoardFeaturesResult(true, board.Features));
            },
            cancellationToken);

        return result.Result;
    }
}

public sealed class ValidateBoardHandler(DodaluBoardStore store)
    : IRequestHandler<ValidateBoardRequest, ValidateBoardResult>
{
    public async Task<ValidateBoardResult> Handle(ValidateBoardRequest request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        var board = await store.LoadStateAsync(request.ProjectRoot, cancellationToken);
        var findings = DodaluBoardRules.Validate(board);
        return new ValidateBoardResult(findings.Count == 0, findings.Count, findings);
    }
}

public sealed class AdjustCardsTagsHandler(DodaluBoardStore store)
    : IRequestHandler<AdjustCardsTagsRequest, AdjustCardsTagsResult>
{
    public async Task<AdjustCardsTagsResult> Handle(
        AdjustCardsTagsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.CardIds);

        var cardIds = request.CardIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var addTags = string.IsNullOrWhiteSpace(request.AddTagId) ? null : new List<string> { request.AddTagId };
        var removeTags = string.IsNullOrWhiteSpace(request.RemoveTagId)
            ? null
            : new List<string> { request.RemoveTagId };
        if (cardIds.Count == 0 || (addTags is null && removeTags is null))
        {
            return new AdjustCardsTagsResult(0, []);
        }

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                var byId = board.Cards.ToDictionary(
                    card => card.Id,
                    StringComparer.OrdinalIgnoreCase);
                var updatedIds = new List<string>();
                foreach (var cardId in cardIds)
                {
                    if (!byId.TryGetValue(cardId, out var card))
                    {
                        continue;
                    }

                    var before = TagSnapshot(card);
                    TagAssignment.ApplyToCard(
                        board,
                        card,
                        tags: null,
                        addTags,
                        removeTags);
                    if (!string.Equals(before, TagSnapshot(card), StringComparison.Ordinal))
                    {
                        updatedIds.Add(card.Id);
                    }
                }

                if (updatedIds.Count == 0)
                {
                    return DodaluBoardUpdate<AdjustCardsTagsResult>.NoChange(
                        new AdjustCardsTagsResult(0, []));
                }

                return DodaluBoardUpdate<AdjustCardsTagsResult>.Save(
                    new AdjustCardsTagsResult(updatedIds.Count, updatedIds));
            },
            cancellationToken);

        return result.Result;
    }

    private static string TagSnapshot(CardRecord card) =>
        string.Join('\u001f', card.Tags ?? []);
}

public sealed class ArchiveCardsHandler(DodaluBoardStore store)
    : IRequestHandler<ArchiveCardsRequest, ArchiveCardsResult>
{
    public async Task<ArchiveCardsResult> Handle(ArchiveCardsRequest request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.CardIds);
        var ids = request.CardIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (ids.Count == 0)
        {
            return new ArchiveCardsResult(0, []);
        }

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                var cascadeIds = DodaluBoardRules.ExpandBucketCascadeIds(board, ids)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var archived = new List<string>();
                var archivedAt = DateTimeOffset.UtcNow;
                foreach (var card in board.Cards.Where(card => cascadeIds.Contains(card.Id)))
                {
                    if (card.IsArchived)
                    {
                        continue;
                    }

                    card.IsArchived = true;
                    card.ArchivedAtUtc = archivedAt;
                    archived.Add(card.Id);
                }

                if (archived.Count == 0)
                {
                    return DodaluBoardUpdate<ArchiveCardsResult>.NoChange(
                        new ArchiveCardsResult(0, []));
                }

                return DodaluBoardUpdate<ArchiveCardsResult>.Save(
                    new ArchiveCardsResult(archived.Count, archived));
            },
            cancellationToken);

        return result.Result;
    }
}

public sealed class DeleteCardsHandler(DodaluBoardStore store, DodaluWorkStore workStore, CardNotesStore notesStore)
    : IRequestHandler<DeleteCardsRequest, DeleteCardsResult>
{
    public async Task<DeleteCardsResult> Handle(DeleteCardsRequest request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.CardIds);
        var ids = request.CardIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (ids.Count == 0)
        {
            return new DeleteCardsResult(0, []);
        }

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                var cascadeIds = DodaluBoardRules.ExpandBucketCascadeIds(board, ids)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var deleted = board.Cards
                    .Where(card => cascadeIds.Contains(card.Id))
                    .Select(card => (card.Id, card.BackingDoc, board.SpecDocumentsDirectory))
                    .ToList();
                if (deleted.Count == 0)
                {
                    return DodaluBoardUpdate<(IReadOnlyList<string> Ids, string? SpecDir, IReadOnlyList<(string Id, string? Doc)> Files)>.NoChange(
                        ([], null, []));
                }

                var specDir = board.SpecDocumentsDirectory;
                var idsDeleted = deleted.Select(d => d.Id).ToList();
                var files = deleted.Select(d => (d.Id, d.BackingDoc)).ToList();
                board.Cards.RemoveAll(card => cascadeIds.Contains(card.Id));
                return DodaluBoardUpdate<(IReadOnlyList<string> Ids, string? SpecDir, IReadOnlyList<(string Id, string? Doc)> Files)>.Save(
                    (idsDeleted, specDir, files));
            },
            cancellationToken);

        if (result.Result.Ids.Count > 0)
        {
            foreach (var (id, doc) in result.Result.Files)
            {
                CardAttachmentService.DeleteCardOwnedFiles(
                    request.ProjectRoot,
                    result.Result.SpecDir,
                    id,
                    doc);
                notesStore.DeleteCardNotes(request.ProjectRoot, result.Result.SpecDir, id);
            }

            await workStore.UpdateAsync(
                request.ProjectRoot,
                file =>
                {
                    foreach (var id in result.Result.Ids)
                    {
                        file.Cards.Remove(id);
                    }

                    return true;
                },
                cancellationToken);
        }

        return new DeleteCardsResult(result.Result.Ids.Count, result.Result.Ids);
    }
}

public sealed class MoveCardsToStageHandler(DodaluBoardStore store)
    : IRequestHandler<MoveCardsToStageRequest, MoveCardsToStageResult>
{
    public async Task<MoveCardsToStageResult> Handle(
        MoveCardsToStageRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TargetStage);
        ArgumentNullException.ThrowIfNull(request.CardIds);

        var requestedIds = request.CardIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (requestedIds.Count == 0)
        {
            return new MoveCardsToStageResult(0, []);
        }

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                DodaluBoardRules.EnsureStageExists(board, request.TargetStage);

                var byId = board.Cards.ToDictionary(
                    card => card.Id,
                    StringComparer.OrdinalIgnoreCase);

                if (request.InsertAtPosition || !string.IsNullOrWhiteSpace(request.BeforeCardId))
                {
                    var orderedExisting = requestedIds
                        .Where(byId.ContainsKey)
                        .ToList();
                    if (!DodaluBoardRules.MoveCardsBefore(
                            board,
                            orderedExisting,
                            request.TargetStage,
                            request.BeforeCardId))
                    {
                        return DodaluBoardUpdate<MoveCardsToStageResult>.NoChange(
                            new MoveCardsToStageResult(0, []));
                    }

                    return DodaluBoardUpdate<MoveCardsToStageResult>.Save(
                        new MoveCardsToStageResult(orderedExisting.Count, orderedExisting));
                }

                var movedIds = new List<string>();
                foreach (var cardId in requestedIds)
                {
                    if (!byId.TryGetValue(cardId, out var card))
                    {
                        continue;
                    }

                    if (!card.IsArchived && card.Parent?.IsStage(request.TargetStage) == true)
                    {
                        continue;
                    }

                    // Append in request order so relative order of moved cards is preserved.
                    // MoveCardBefore also clears IsArchived (restore path).
                    DodaluBoardRules.MoveCardBefore(board, card, request.TargetStage, beforeCardId: null);
                    movedIds.Add(card.Id);
                }

                if (movedIds.Count == 0)
                {
                    return DodaluBoardUpdate<MoveCardsToStageResult>.NoChange(
                        new MoveCardsToStageResult(0, []));
                }

                return DodaluBoardUpdate<MoveCardsToStageResult>.Save(
                    new MoveCardsToStageResult(movedIds.Count, movedIds));
            },
            cancellationToken);

        return result.Result;
    }
}

internal static class BoardCardInputApplier
{
    public static void ApplyCardInput(CardRecord card, BoardCardInput input, bool allowStage)
    {
        if (!string.IsNullOrWhiteSpace(input.Title))
        {
            card.Title = DodaluBoardRules.Truncate(input.Title.Trim(), DodaluState.MaxTitleLength);
        }

        if (allowStage && !string.IsNullOrWhiteSpace(input.Stage))
        {
            DodaluBoardRules.SetParentStage(card, input.Stage);
        }

        if (input.Order is > 0)
        {
            card.Index = input.Order.Value;
        }

        if (!string.IsNullOrWhiteSpace(input.Kind))
        {
            card.Kind = DodaluBoardRules.NormalizeKind(input.Kind);
        }

        if (input.Summary is not null && !DodaluBoardRules.IsBucket(card))
        {
            card.Summary = string.IsNullOrWhiteSpace(input.Summary)
                ? null
                : input.Summary.Trim();
        }

        if (input.BackingDoc is not null && !DodaluBoardRules.IsBucket(card))
        {
            card.BackingDoc = string.IsNullOrWhiteSpace(input.BackingDoc) ? null : input.BackingDoc.Trim();
        }

    }
}

public sealed class PutCardsInBucketHandler(DodaluBoardStore store)
    : IRequestHandler<PutCardsInBucketRequest, PutCardsInBucketResult>
{
    public async Task<PutCardsInBucketResult> Handle(
        PutCardsInBucketRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.CardIds);

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                var bucket = DodaluBoardRules.PutCardsInBucket(
                    board,
                    request.CardIds,
                    request.Title,
                    request.Tags);
                var childIds = DodaluBoardRules.ActiveChildren(board, bucket.Id)
                    .Select(card => card.Id)
                    .ToList();
                return DodaluBoardUpdate<PutCardsInBucketResult>.Save(
                    new PutCardsInBucketResult(true, bucket, childIds));
            },
            cancellationToken);

        return result.Result;
    }
}

public sealed class MoveCardsToParentHandler(DodaluBoardStore store)
    : IRequestHandler<MoveCardsToParentRequest, MoveCardsToStageResult>
{
    public async Task<MoveCardsToStageResult> Handle(
        MoveCardsToParentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentNullException.ThrowIfNull(request.CardIds);
        ArgumentNullException.ThrowIfNull(request.Parent);

        var requestedIds = request.CardIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (requestedIds.Count == 0)
        {
            return new MoveCardsToStageResult(0, []);
        }

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                if (!DodaluBoardRules.MoveCardsBefore(
                        board,
                        requestedIds,
                        request.Parent,
                        request.BeforeCardId))
                {
                    return DodaluBoardUpdate<MoveCardsToStageResult>.NoChange(
                        new MoveCardsToStageResult(0, []));
                }

                return DodaluBoardUpdate<MoveCardsToStageResult>.Save(
                    new MoveCardsToStageResult(requestedIds.Count, requestedIds));
            },
            cancellationToken);

        return result.Result;
    }
}

public sealed class DeleteBucketHandler(DodaluBoardStore store)
    : IRequestHandler<DeleteBucketRequest, DeleteBucketResult>
{
    public async Task<DeleteBucketResult> Handle(
        DeleteBucketRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.BucketId);

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            board =>
            {
                DodaluBoardRules.DeleteBucket(
                    board,
                    request.BucketId,
                    request.Disposition,
                    request.TargetStageId);
                return DodaluBoardUpdate<DeleteBucketResult>.Save(
                    new DeleteBucketResult(true, request.BucketId));
            },
            cancellationToken);

        return result.Result;
    }
}
