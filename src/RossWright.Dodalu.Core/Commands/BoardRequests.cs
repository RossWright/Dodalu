using RossWright.MetalChain;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core.Commands;

public sealed record GetBoardRequest(string ProjectRoot) : IRequest<GetBoardResult>;

public sealed record GetBoardResult(string ProjectRoot, string BoardPath, DodaluState Board);

public sealed record ListCardsRequest(
    string ProjectRoot,
    string? Stage = null,
    CardParent? Parent = null,
    bool IncludeContained = false) : IRequest<ListCardsResult>;

public sealed record ListCardsResult(int Count, IReadOnlyList<CardRecord> Cards);

public sealed record CreateCardRequest(string ProjectRoot, BoardCardInput Card) : IRequest<CreateCardResult>;

public sealed record CreateCardResult(bool Created, CardRecord Card);

public sealed record UpdateCardRequest(string ProjectRoot, BoardCardInput Card) : IRequest<UpdateCardResult>;

public sealed record UpdateCardResult(bool Updated, CardRecord Card);

public sealed record ReplaceStagesRequest(string ProjectRoot, IReadOnlyList<StageDefinition> Stages)
    : IRequest<ReplaceStagesResult>;

public sealed record ReplaceStagesResult(bool Updated, IReadOnlyList<StageDefinition> Stages);

public sealed record ReplaceTagsRequest(string ProjectRoot, IReadOnlyList<TagDefinition> Tags)
    : IRequest<ReplaceTagsResult>;

public sealed record ReplaceTagsResult(bool Updated, IReadOnlyList<TagDefinition> Tags);

public sealed record UpdateBoardAppearanceRequest(string ProjectRoot, BoardAppearance Appearance)
    : IRequest<UpdateBoardAppearanceResult>;

public sealed record UpdateBoardAppearanceResult(bool Updated, BoardAppearance Appearance);

public sealed record UpdateBoardFeaturesRequest(string ProjectRoot, BoardFeatures Features)
    : IRequest<UpdateBoardFeaturesResult>;

public sealed record UpdateBoardFeaturesResult(bool Updated, BoardFeatures Features);

public sealed record UpdateBoardPreferencesRequest(
    string ProjectRoot,
    string SpecDocumentsDirectory,
    int SummaryDisplayLength,
    string? EffortSuffix = null) : IRequest<UpdateBoardPreferencesResult>;

public sealed record UpdateBoardPreferencesResult(
    bool Updated,
    string SpecDocumentsDirectory,
    int SummaryDisplayLength,
    string EffortSuffix);

public sealed record ValidateBoardRequest(string ProjectRoot) : IRequest<ValidateBoardResult>;

public sealed record ValidateBoardResult(bool Ok, int FindingCount, IReadOnlyList<string> Findings);

public sealed record ArchiveCardsRequest(string ProjectRoot, IReadOnlyList<string> CardIds)
    : IRequest<ArchiveCardsResult>;

public sealed record ArchiveCardsResult(int ArchivedCount, IReadOnlyList<string> ArchivedCardIds);

public sealed record DeleteCardsRequest(string ProjectRoot, IReadOnlyList<string> CardIds)
    : IRequest<DeleteCardsResult>;

public sealed record DeleteCardsResult(int DeletedCount, IReadOnlyList<string> DeletedCardIds);

public sealed record MoveCardsToStageRequest(
    string ProjectRoot,
    IReadOnlyList<string> CardIds,
    string TargetStage,
    string? BeforeCardId = null,
    bool InsertAtPosition = false) : IRequest<MoveCardsToStageResult>;

public sealed record MoveCardsToStageResult(int MovedCount, IReadOnlyList<string> MovedCardIds);

public sealed record AdjustCardsTagsRequest(
    string ProjectRoot,
    IReadOnlyList<string> CardIds,
    string? AddTagId = null,
    string? RemoveTagId = null) : IRequest<AdjustCardsTagsResult>;

public sealed record AdjustCardsTagsResult(int UpdatedCount, IReadOnlyList<string> UpdatedCardIds);

public sealed record PutCardsInBucketRequest(
    string ProjectRoot,
    IReadOnlyList<string> CardIds,
    string Title,
    IReadOnlyList<string>? Tags = null) : IRequest<PutCardsInBucketResult>;

public sealed record PutCardsInBucketResult(bool Created, CardRecord Bucket, IReadOnlyList<string> ChildIds);

public sealed record MoveCardsToParentRequest(
    string ProjectRoot,
    IReadOnlyList<string> CardIds,
    CardParent Parent,
    string? BeforeCardId = null) : IRequest<MoveCardsToStageResult>;

public sealed record DeleteBucketRequest(
    string ProjectRoot,
    string BucketId,
    BucketChildDisposition Disposition,
    string? TargetStageId = null) : IRequest<DeleteBucketResult>;

public sealed record DeleteBucketResult(bool Deleted, string BucketId);

public sealed class BoardCardInput
{
    public string? Id { get; init; }
    public string? Title { get; init; }
    public string? Stage { get; init; }
    public string? Kind { get; init; }
    public CardParent? Parent { get; init; }
    public int? Order { get; init; }
    public string? Summary { get; init; }
    /// <summary>Replace the card's tags. Values may be tag ids or titles; unknown titles create tags.</summary>
    public List<string>? Tags { get; init; }

    /// <summary>Add tags without replacing. Values may be tag ids or titles; unknown titles create tags.</summary>
    public List<string>? AddTags { get; init; }

    /// <summary>Remove tags by id or title. Does not create tags.</summary>
    public List<string>? RemoveTags { get; init; }

    public string? BackingDoc { get; init; }

    public CardRecord ToCard()
    {
        return new CardRecord
        {
            Id = Id?.Trim() ?? "",
            Title = DodaluBoardRules.Truncate(Title!.Trim(), DodaluState.MaxTitleLength),
            Kind = string.Equals(Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase)
                ? CardKinds.Bucket
                : CardKinds.Card,
            Parent = Parent?.Clone()
                ?? CardParent.ForStage(string.IsNullOrWhiteSpace(Stage) ? "to-do" : Stage),
            Index = Order ?? 0,
            Summary = string.IsNullOrWhiteSpace(Summary)
                ? null
                : Summary.Trim(),
            Tags = [],
            BackingDoc = BackingDoc
        };
    }
}
