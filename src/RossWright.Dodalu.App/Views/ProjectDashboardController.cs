using Avalonia.Controls;
using RossWright.MetalChain;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed class ProjectDashboardController
{
    private readonly DodaluProjectService _projects;
    private readonly IMediator _mediator;
    private readonly CardDocumentService _cardDocuments;

    public ProjectDashboardController(
        DodaluProjectService projects,
        IMediator mediator,
        CardDocumentService cardDocuments)
    {
        _projects = projects;
        _mediator = mediator;
        _cardDocuments = cardDocuments;
    }

    public DashboardView CreateDashboard(string projectRoot, DodaluState state, DashboardActions actions)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(actions);

        var dashboard = new DashboardView();
        dashboard.SetBoard(projectRoot, state);
        dashboard.CardRequested += async (_, card) => await actions.OpenCardDocumentAsync(card);
        dashboard.EditCardRequested += async (_, request) =>
            await actions.EditCardAsync(request.Card, request.Launcher);
        dashboard.RemoveCardRequested += async (_, card) => await actions.RemoveCardAsync(card);
        dashboard.DeleteArchivedCardRequested += async (_, card) =>
            await actions.DeleteArchivedCardAsync(card);
        dashboard.DeleteAllArchivedCardsRequested += async (_, launcher) =>
            await actions.DeleteAllArchivedCardsAsync(launcher);
        dashboard.CreateCardRequested += async (_, request) =>
            await actions.CreateCardAsync(request.StageId, request.Launcher);
        dashboard.CreateBucketRequested += async (_, request) =>
            await actions.CreateBucketAsync(request.StageId, request.Launcher);
        dashboard.PutCardsInBucketRequested += async (_, request) =>
            await actions.PutCardsInBucketAsync(request.CardIds, request.Launcher);
        dashboard.CreateCardInBucketRequested += async (_, request) =>
            await actions.CreateCardInBucketAsync(request.BucketId, request.Launcher);
        dashboard.MoveCardStageRequested += async (_, request) =>
        {
            if (!string.IsNullOrWhiteSpace(request.TargetBucketId))
            {
                await actions.MoveCardsIntoBucketAsync(
                    request.OrderedCardIds is { Count: > 0 } ids ? ids : [request.Card.Id],
                    request.TargetBucketId,
                    request.BeforeCardId);
                return;
            }

            if (request.OrderedCardIds is { Count: > 1 })
            {
                await actions.MoveVisibleCardsAsync(
                    request.OrderedCardIds,
                    request.TargetStage,
                    request.BeforeCardId,
                    request.InsertAtPosition);
                return;
            }

            await actions.MoveCardStageAsync(
                request.Card,
                request.TargetStage,
                request.BeforeCardId,
                request.InsertAtPosition);
        };
        dashboard.MoveVisibleCardsRequested += async (_, request) =>
            await actions.MoveVisibleCardsAsync(
                request.CardIds,
                request.TargetStageId,
                null,
                false);
        dashboard.DeleteVisibleCardsRequested += async (_, request) =>
            await actions.DeleteVisibleCardsAsync(request.StageTitle, request.CardIds, request.Launcher);
        dashboard.AdjustSelectedCardTagsRequested += async (_, request) =>
            await actions.AdjustSelectedCardTagsAsync(
                request.CardIds,
                request.AddTagId,
                request.RemoveTagId);
        dashboard.AddColumnRequested += async (_, launcher) => await actions.AddColumnAsync(launcher);
        dashboard.UpdateColumnRequested += async (_, request) =>
            await actions.UpdateColumnAsync(request.Stage, request.Launcher);
        dashboard.ColumnTitleChangedRequested += async (_, request) =>
            await actions.UpdateColumnTitleAsync(request.StageId, request.Title);
        dashboard.ColumnWidthChangedRequested += async (_, request) =>
            await actions.UpdateColumnWidthAsync(request.StageId, request.Width);
        dashboard.ReorderColumnsRequested += async (_, stages) => await actions.ReorderColumnsAsync(stages);
        dashboard.MoveColumnLeftRequested += async (_, stageId) => await actions.MoveColumnLeftAsync(stageId);
        dashboard.MoveColumnRightRequested += async (_, stageId) => await actions.MoveColumnRightAsync(stageId);
        dashboard.CollapsedStagesChanged += async (_, stageIds) =>
            await actions.SaveCollapsedStagesAsync(stageIds);
        dashboard.ArchivedColumnCollapsedChanged += async (_, collapsed) =>
            await actions.SaveArchivedColumnCollapsedAsync(collapsed);
        dashboard.AddWorkRequested += async (_, request) =>
            await actions.AddWorkAsync(request.Card, request.Launcher);
        return dashboard;
    }

    public async Task<DashboardCardCommandResult> RefreshAsync(string projectRoot)
    {
        try
        {
            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not refresh board",
                $"Dodalu could not reload the board.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> CreateCardAsync(
        string projectRoot,
        string stageId,
        string title,
        string? summary,
        string? backingDoc = null,
        IReadOnlyList<string>? tagIds = null,
        IReadOnlyList<TagDefinition>? newTags = null)
    {
        try
        {
            await EnsureTagsMergedAsync(projectRoot, newTags);
            var created = await _mediator.Send(new CreateCardRequest(projectRoot, new BoardCardInput
            {
                Title = title,
                Stage = stageId,
                Summary = summary,
                BackingDoc = backingDoc,
                Tags = tagIds?.ToList() ?? []
            }));

            // Spec docs are opt-in: create/link only when the caller supplied a path.
            if (BackingDocumentConventions.IsVersionedMarkdownPath(created.Card.BackingDoc))
            {
                await _cardDocuments.EnsureDocumentAsync(projectRoot, created.Card);
            }

            var refreshed = await _projects.LoadStateAsync(projectRoot);
            var card = refreshed.Cards.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, created.Card.Id, StringComparison.OrdinalIgnoreCase))
                ?? created.Card;
            return DashboardCardCommandResult.Refreshed(refreshed, card);
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not create card",
                $"Dodalu could not create '{title}'.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> CreateBucketAsync(
        string projectRoot,
        string stageId,
        string title,
        IReadOnlyList<string>? tags = null,
        IReadOnlyList<TagDefinition>? newTags = null)
    {
        try
        {
            await EnsureTagsMergedAsync(projectRoot, newTags);
            var created = await _mediator.Send(new CreateCardRequest(projectRoot, new BoardCardInput
            {
                Title = title,
                Stage = stageId,
                Kind = CardKinds.Bucket,
                Tags = tags?.ToList() ?? []
            }));
            return DashboardCardCommandResult.Refreshed(
                await _projects.LoadStateAsync(projectRoot),
                created.Card);
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not create bucket",
                $"Dodalu could not create '{title}'.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> PutCardsInBucketAsync(
        string projectRoot,
        IReadOnlyList<string> cardIds,
        string title,
        IReadOnlyList<string>? tags = null,
        IReadOnlyList<TagDefinition>? newTags = null)
    {
        try
        {
            await EnsureTagsMergedAsync(projectRoot, newTags);
            var created = await _mediator.Send(new PutCardsInBucketRequest(
                projectRoot,
                cardIds,
                title,
                tags));
            return DashboardCardCommandResult.Refreshed(
                await _projects.LoadStateAsync(projectRoot),
                created.Bucket);
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not put cards in bucket",
                $"Dodalu could not create '{title}'.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> CreateCardInBucketAsync(
        string projectRoot,
        string bucketId,
        string title)
    {
        try
        {
            var created = await _mediator.Send(new CreateCardRequest(projectRoot, new BoardCardInput
            {
                Title = title,
                Parent = CardParent.ForBucket(bucketId)
            }));
            if (BackingDocumentConventions.IsVersionedMarkdownPath(created.Card.BackingDoc))
            {
                await _cardDocuments.EnsureDocumentAsync(projectRoot, created.Card);
            }

            var refreshed = await _projects.LoadStateAsync(projectRoot);
            var card = refreshed.Cards.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, created.Card.Id, StringComparison.OrdinalIgnoreCase))
                ?? created.Card;
            return DashboardCardCommandResult.Refreshed(refreshed, card);
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not create card",
                $"Dodalu could not create '{title}'.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> MoveCardsIntoBucketAsync(
        string projectRoot,
        IReadOnlyList<string> cardIds,
        string bucketId,
        string? beforeCardId)
    {
        try
        {
            await _mediator.Send(new MoveCardsToParentRequest(
                projectRoot,
                cardIds,
                CardParent.ForBucket(bucketId),
                beforeCardId));
            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not move cards",
                $"Dodalu could not move cards into the bucket.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> UpdateCardAsync(
        string projectRoot,
        CardRecord card,
        string title,
        string? summary,
        string? backingDoc = null,
        IReadOnlyList<string>? tagIds = null,
        IReadOnlyList<TagDefinition>? newTags = null,
        bool ensureDocument = true)
    {
        try
        {
            await EnsureTagsMergedAsync(projectRoot, newTags);
            var updated = await _mediator.Send(new UpdateCardRequest(projectRoot, new BoardCardInput
            {
                Id = card.Id,
                Title = title,
                Summary = summary ?? "",
                BackingDoc = backingDoc ?? "",
                Tags = tagIds?.ToList() ?? []
            }));
            if (ensureDocument
                && BackingDocumentConventions.IsVersionedMarkdownPath(updated.Card.BackingDoc))
            {
                await _cardDocuments.EnsureDocumentAsync(projectRoot, updated.Card);
            }

            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot), updated.Card);
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not update card",
                $"Dodalu could not update '{card.Title}'.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> DeleteBucketAsync(
        string projectRoot,
        string bucketId,
        BucketChildDisposition disposition,
        string? targetStageId = null)
    {
        try
        {
            await _mediator.Send(new DeleteBucketRequest(
                projectRoot,
                bucketId,
                disposition,
                targetStageId));
            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not delete bucket",
                $"Dodalu could not delete the bucket.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> ReplaceTagsAsync(
        string projectRoot,
        IReadOnlyList<TagDefinition> tags)
    {
        try
        {
            await _mediator.Send(new ReplaceTagsRequest(projectRoot, tags));
            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not update tags",
                $"Dodalu could not update project tags.\n\n{ex.Message}");
        }
    }

    private async Task EnsureTagsMergedAsync(string projectRoot, IReadOnlyList<TagDefinition>? newTags)
    {
        if (newTags is null || newTags.Count == 0)
        {
            return;
        }

        var state = await _projects.LoadStateAsync(projectRoot);
        var merged = state.Tags.Select(tag => new TagDefinition
        {
            Id = tag.Id,
            Title = tag.Title,
            Color = tag.Color,
            ShowOnCards = tag.ShowOnCards
        }).ToList();

        foreach (var tag in newTags)
        {
            if (merged.Any(item => string.Equals(item.Id, tag.Id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Title, tag.Title, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            merged.Add(new TagDefinition
            {
                Id = tag.Id,
                Title = tag.Title,
                Color = tag.Color,
                ShowOnCards = tag.ShowOnCards
            });
        }

        if (merged.Count != state.Tags.Count)
        {
            await _mediator.Send(new ReplaceTagsRequest(projectRoot, merged));
        }
    }

    public async Task<DashboardCardCommandResult> MoveCardStageAsync(
        string projectRoot,
        CardRecord card,
        string targetStage,
        string? beforeCardId = null,
        bool insertAtPosition = false)
    {
        try
        {
            var result = await _mediator.Send(new MoveCardStageRequest(
                projectRoot,
                card.Id,
                targetStage,
                BeforeCardId: beforeCardId,
                InsertAtPosition: insertAtPosition));
            if (!result.Moved)
            {
                return DashboardCardCommandResult.NoChange();
            }

            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not move card",
                $"Dodalu could not move '{card.Title}' to {targetStage}.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> MoveVisibleCardsAsync(
        string projectRoot,
        IReadOnlyList<string> cardIds,
        string targetStage,
        string? beforeCardId = null,
        bool insertAtPosition = false)
    {
        try
        {
            var result = await _mediator.Send(new MoveCardsToStageRequest(
                projectRoot,
                cardIds,
                targetStage,
                beforeCardId,
                insertAtPosition));
            if (result.MovedCount <= 0)
            {
                return DashboardCardCommandResult.NoChange();
            }

            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not move cards",
                $"Dodalu could not move the selected cards to {targetStage}.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> RemoveCardAsync(string projectRoot, CardRecord card)
    {
        try
        {
            var board = await _projects.LoadStateAsync(projectRoot);
            if (board.Features.UsesCardArchive)
            {
                var archived = await _mediator.Send(new ArchiveCardsRequest(projectRoot, [card.Id]));
                if (archived.ArchivedCount <= 0)
                {
                    return DashboardCardCommandResult.NoChange();
                }
            }
            else
            {
                var deleted = await _mediator.Send(new DeleteCardsRequest(projectRoot, [card.Id]));
                if (deleted.DeletedCount <= 0)
                {
                    return DashboardCardCommandResult.NoChange();
                }
            }

            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not remove card",
                $"Dodalu could not remove '{card.Title}'.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> DeleteCardsAsync(
        string projectRoot,
        IReadOnlyList<string> cardIds)
    {
        try
        {
            var result = await _mediator.Send(new DeleteCardsRequest(projectRoot, cardIds));
            if (result.DeletedCount <= 0)
            {
                return DashboardCardCommandResult.NoChange();
            }

            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not delete cards",
                $"Dodalu could not delete the selected cards.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> DeleteVisibleCardsAsync(
        string projectRoot,
        IReadOnlyList<string> cardIds)
    {
        try
        {
            var board = await _projects.LoadStateAsync(projectRoot);
            if (board.Features.UsesCardArchive)
            {
                var archived = await _mediator.Send(new ArchiveCardsRequest(projectRoot, cardIds));
                if (archived.ArchivedCount <= 0)
                {
                    return DashboardCardCommandResult.NoChange();
                }
            }
            else
            {
                var deleted = await _mediator.Send(new DeleteCardsRequest(projectRoot, cardIds));
                if (deleted.DeletedCount <= 0)
                {
                    return DashboardCardCommandResult.NoChange();
                }
            }

            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not remove cards",
                $"Dodalu could not remove the selected cards.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> AdjustSelectedCardTagsAsync(
        string projectRoot,
        IReadOnlyList<string> cardIds,
        string? addTagId,
        string? removeTagId)
    {
        try
        {
            var result = await _mediator.Send(new AdjustCardsTagsRequest(
                projectRoot,
                cardIds,
                addTagId,
                removeTagId));
            if (result.UpdatedCount <= 0)
            {
                return DashboardCardCommandResult.NoChange();
            }

            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not update tags",
                $"Dodalu could not update tags on the selected cards.\n\n{ex.Message}");
        }
    }

    public async Task<DashboardCardCommandResult> ReplaceStagesAsync(
        string projectRoot,
        IReadOnlyList<StageDefinition> stages)
    {
        try
        {
            await _mediator.Send(new ReplaceStagesRequest(projectRoot, stages));
            return DashboardCardCommandResult.Refreshed(await _projects.LoadStateAsync(projectRoot));
        }
        catch (Exception ex)
        {
            return DashboardCardCommandResult.Failed(
                "Could not update stages",
                $"Dodalu could not update board stages.\n\n{ex.Message}");
        }
    }

    public static ProjectDashboardPresentation CreatePresentation(string displayName)
    {
        var projectName = string.IsNullOrWhiteSpace(displayName)
            ? "(Untitled project)"
            : displayName.Trim();
        return new ProjectDashboardPresentation(projectName, $"Dodalu: {projectName}");
    }
}

public sealed record ProjectDashboardPresentation(string ProjectName, string WindowTitle);

public sealed record DashboardCardCommandResult(
    DashboardCardCommandOutcome Outcome,
    DodaluState? State,
    string? FailureTitle,
    string? FailureMessage,
    CardRecord? Card = null)
{
    public static DashboardCardCommandResult Refreshed(DodaluState state, CardRecord? card = null)
    {
        return new DashboardCardCommandResult(
            DashboardCardCommandOutcome.Refreshed,
            state,
            FailureTitle: null,
            FailureMessage: null,
            card);
    }

    public static DashboardCardCommandResult NoChange()
    {
        return new DashboardCardCommandResult(
            DashboardCardCommandOutcome.NoChange,
            State: null,
            FailureTitle: null,
            FailureMessage: null);
    }

    public static DashboardCardCommandResult Failed(string title, string message)
    {
        return new DashboardCardCommandResult(
            DashboardCardCommandOutcome.Failed,
            State: null,
            title,
            message);
    }
}

public enum DashboardCardCommandOutcome
{
    Refreshed,
    NoChange,
    Failed
}

public sealed record DashboardActions(
    Func<CardRecord, Task> OpenCardDocumentAsync,
    Func<CardRecord, Control?, Task> EditCardAsync,
    Func<CardRecord, Task> RemoveCardAsync,
    Func<CardRecord, Task> DeleteArchivedCardAsync,
    Func<Control?, Task> DeleteAllArchivedCardsAsync,
    Func<string?, IReadOnlyList<string>, Control?, Task> DeleteVisibleCardsAsync,
    Func<string, Control?, Task> CreateCardAsync,
    Func<string, Control?, Task> CreateBucketAsync,
    Func<IReadOnlyList<string>, Control?, Task> PutCardsInBucketAsync,
    Func<string, Control?, Task> CreateCardInBucketAsync,
    Func<IReadOnlyList<string>, string, string?, Task> MoveCardsIntoBucketAsync,
    Func<CardRecord, string, string?, bool, Task> MoveCardStageAsync,
    Func<IReadOnlyList<string>, string, string?, bool, Task> MoveVisibleCardsAsync,
    Func<IReadOnlyList<string>, string?, string?, Task> AdjustSelectedCardTagsAsync,
    Func<Control?, Task> AddColumnAsync,
    Func<StageDefinition, Control?, Task> UpdateColumnAsync,
    Func<string, string, Task> UpdateColumnTitleAsync,
    Func<string, int, Task> UpdateColumnWidthAsync,
    Func<IReadOnlyList<StageDefinition>, Task> ReorderColumnsAsync,
    Func<string, Task> MoveColumnLeftAsync,
    Func<string, Task> MoveColumnRightAsync,
    Func<IReadOnlyList<string>, Task> SaveCollapsedStagesAsync,
    Func<bool, Task> SaveArchivedColumnCollapsedAsync,
    Func<CardRecord, Control?, Task> AddWorkAsync);
