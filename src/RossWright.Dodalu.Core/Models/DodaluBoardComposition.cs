namespace RossWright.Dodalu.Core.Models;

/// <summary>
/// Splits a runtime <see cref="DodaluState"/> board view into the persisted
/// content/look layers, and composes them back for rendering/editing. Handlers and UI
/// keep working against one <see cref="DodaluState"/>; <see cref="DodaluBoardStore"/>
/// uses this to decide which file(s) actually changed on save.
/// </summary>
public static class DodaluBoardComposition
{
    public static (DodaluContent Content, DodaluLook Look) Split(DodaluState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        state = DodaluBoardRules.Normalize(state);

        var content = new DodaluContent
        {
            Comment = CloneComment(state.Comment),
            SchemaVersion = DodaluContent.CurrentSchemaVersion,
            ProjectId = state.ProjectId,
            DisplayName = state.DisplayName?.Trim() ?? "",
            CreatedUtc = state.CreatedUtc,
            SpecDocumentsDirectory = state.SpecDocumentsDirectory,
            UseCardArchive = state.Features.UseCardArchive,
            UseEffort = state.Features.UseEffort,
            AllowMcpEffortWrites = state.Features.AllowMcpEffortWrites,
            EffortSuffix = state.EffortSuffix?.Trim() ?? "",
            NextCardNumber = state.NextCardNumber,
            Stages = state.Stages
                .Select(stage => new ContentStage { Id = stage.Id, Title = stage.Title, Index = stage.Index })
                .ToList(),
            Tags = state.Tags
                .Select(tag => new ContentTag { Id = tag.Id, Title = tag.Title })
                .ToList(),
            Cards = state.Cards.Select(CloneCard).ToList()
        };

        var look = new DodaluLook
        {
            SchemaVersion = DodaluLook.CurrentSchemaVersion,
            ProjectId = state.ProjectId,
            Appearance = CloneAppearance(state.Appearance),
            SummaryDisplayLength = state.SummaryDisplayLength,
            Features = new LookFeatures
            {
                UseNumbers = state.Features.UseNumbers,
                ShowTagsOnCards = state.Features.ShowTagsOnCards,
                ShowAttachmentCount = state.Features.ShowAttachmentCount,
                ConfirmAttachmentCopies = state.Features.ConfirmAttachmentCopies,
                ConfirmAttachmentCopyOverMb = state.Features.ConfirmAttachmentCopyOverMb,
                ShowTagFilters = state.Features.ShowTagFilters,
                ShowBoardTagFilter = state.Features.ShowBoardTagFilter,
                UseSpecs = state.Features.UseSpecs,
                ShowStageBucketCardCounts = state.Features.ShowStageBucketCardCounts,
                ShowStageCardCounts = state.Features.ShowStageCardCounts,
                ShowBucketCardCounts = state.Features.ShowBucketCardCounts,
                UseColumnHeaderCardOps = state.Features.UseColumnHeaderCardOps,
                StageTitleOnOwnRow = state.Features.StageTitleOnOwnRow,
                CenterStageTitles = state.Features.CenterStageTitles,
                HideEmptyEffortBubbles = state.Features.HideEmptyEffortBubbles,
                ShowRemainingEffort = state.Features.ShowRemainingEffort,
                ShowSpentEffort = state.Features.ShowSpentEffort,
                ShowProjectPath = state.Features.ShowProjectPath,
                ShowUndoRedo = state.Features.ShowUndoRedo,
                SearchChrome = state.Features.SearchChrome,
                SearchIncludeSpecs = state.Features.SearchIncludeSpecs,
                ArchiveChrome = state.Features.ArchiveChrome,
                CoverImagePosition = state.Features.CoverImagePosition
            },
            Stages = state.Stages
                .Select(stage => new StageLook { Id = stage.Id, BackgroundColor = stage.BackgroundColor, Width = stage.Width })
                .ToList(),
            Tags = state.Tags
                .Select(tag => new TagLook
                {
                    Id = tag.Id,
                    Color = tag.Color,
                    // Only persist the opt-out; omit means show (default).
                    ShowOnCards = tag.ShowOnCards == false ? false : null
                })
                .ToList(),
            ThemeMode = string.IsNullOrWhiteSpace(state.ThemeMode) ? "system" : state.ThemeMode,
            UseSharedLook = state.UseSharedLook,
            SeedHash = state.SeedHash,
            SeedUpdatedUtc = state.SeedUpdatedUtc
        };

        return (content, look);
    }

    public static DodaluState Compose(DodaluContent content, DodaluLook look)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(look);

        var stageLookById = look.Stages
            .Where(stage => !string.IsNullOrWhiteSpace(stage.Id))
            .GroupBy(stage => stage.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var tagLookById = look.Tags
            .Where(tag => !string.IsNullOrWhiteSpace(tag.Id))
            .GroupBy(tag => tag.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        var projectId = string.IsNullOrWhiteSpace(content.ProjectId) ? look.ProjectId : content.ProjectId;

        var state = new DodaluState
        {
            Comment = CloneComment(content.Comment),
            SchemaVersion = DodaluState.CurrentSchemaVersion,
            ProjectId = projectId,
            DisplayName = content.DisplayName?.Trim() ?? "",
            CreatedUtc = content.CreatedUtc,
            SpecDocumentsDirectory = content.SpecDocumentsDirectory,
            EffortSuffix = content.EffortSuffix?.Trim() ?? "",
            SummaryDisplayLength = look.SummaryDisplayLength,
            NextCardNumber = content.NextCardNumber,
            Appearance = CloneAppearance(look.Appearance),
            Features = new BoardFeatures
            {
                UseCardArchive = content.UseCardArchive,
                UseEffort = content.UseEffort,
                AllowMcpEffortWrites = content.AllowMcpEffortWrites,
                // Prefer look; fall back to legacy content fields once when migrating.
                HideEmptyEffortBubbles = look.Features.HideEmptyEffortBubbles
                    ?? content.HideEmptyEffortBubbles,
                ShowRemainingEffort = look.Features.ShowRemainingEffort
                    ?? content.ShowRemainingEffort,
                ShowSpentEffort = look.Features.ShowSpentEffort
                    ?? content.ShowSpentEffort,
                UseNumbers = look.Features.UseNumbers,
                ShowTagsOnCards = look.Features.ShowTagsOnCards,
                ShowAttachmentCount = look.Features.ShowAttachmentCount,
                ConfirmAttachmentCopies = look.Features.ConfirmAttachmentCopies,
                ConfirmAttachmentCopyOverMb = look.Features.ConfirmAttachmentCopyOverMb,
                ShowTagFilters = look.Features.ShowTagFilters,
                ShowBoardTagFilter = look.Features.ShowBoardTagFilter,
                UseSpecs = look.Features.UseSpecs,
                ShowStageBucketCardCounts = look.Features.ShowStageBucketCardCounts,
                ShowStageCardCounts = look.Features.ShowStageCardCounts,
                ShowBucketCardCounts = look.Features.ShowBucketCardCounts,
                UseColumnHeaderCardOps = look.Features.UseColumnHeaderCardOps,
                StageTitleOnOwnRow = look.Features.StageTitleOnOwnRow,
                CenterStageTitles = look.Features.CenterStageTitles,
                ShowProjectPath = look.Features.ShowProjectPath,
                ShowUndoRedo = look.Features.ShowUndoRedo,
                SearchChrome = look.Features.SearchChrome,
                SearchIncludeSpecs = look.Features.SearchIncludeSpecs,
                ArchiveChrome = look.Features.ArchiveChrome,
                CoverImagePosition = look.Features.CoverImagePosition
            },
            Stages = content.Stages
                .Select(stage =>
                {
                    stageLookById.TryGetValue(stage.Id, out var stageLook);
                    return new StageDefinition
                    {
                        Id = stage.Id,
                        Title = stage.Title,
                        Index = stage.Index,
                        BackgroundColor = stageLook?.BackgroundColor ?? "#2b3340",
                        Width = stageLook?.Width ?? StageDefinition.MinWidth
                    };
                })
                .ToList(),
            Tags = content.Tags
                .Select(tag =>
                {
                    tagLookById.TryGetValue(tag.Id, out var tagLook);
                    return new TagDefinition
                    {
                        Id = tag.Id,
                        Title = tag.Title,
                        Color = tagLook?.Color ?? TagColorPalette.Default,
                        ShowOnCards = tagLook?.ShowOnCards
                    };
                })
                .ToList(),
            Cards = content.Cards.Select(CloneCard).ToList(),
            ThemeMode = string.IsNullOrWhiteSpace(look.ThemeMode) ? "system" : look.ThemeMode,
            UseSharedLook = look.UseSharedLook,
            SeedHash = look.SeedHash,
            SeedUpdatedUtc = look.SeedUpdatedUtc
        };

        return DodaluBoardRules.Normalize(state);
    }

    private static CardRecord CloneCard(CardRecord card)
    {
        return new CardRecord
        {
            Id = card.Id,
            Title = card.Title,
            Kind = card.Kind,
            Parent = card.Parent?.Clone(),
            Stage = card.Stage,
            Index = card.Index,
            Summary = card.Summary,
            Tags = card.Tags?.ToList() ?? [],
            BackingDoc = card.BackingDoc,
            IsArchived = card.IsArchived,
            ArchivedAtUtc = card.ArchivedAtUtc,
            Attachments = card.Attachments is { Count: > 0 }
                ? card.Attachments.Select(a => a.Clone()).ToList()
                : null
        };
    }

    private static BoardAppearance CloneAppearance(BoardAppearance appearance) =>
        appearance.Clone();

    private static StateComment CloneComment(StateComment comment)
    {
        return new StateComment
        {
            WhatThisIs = comment.WhatThisIs,
            HowDodaluUsesIt = comment.HowDodaluUsesIt,
            CardStorage = comment.CardStorage,
            CardRecordFields = new Dictionary<string, string>(comment.CardRecordFields)
        };
    }
}
