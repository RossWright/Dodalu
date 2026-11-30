using RossWright.MetalChain;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core.Commands;

public sealed record GetCardEffortRequest(string ProjectRoot, string CardId) : IRequest<GetCardEffortResult>;

public sealed record GetCardEffortResult(CardEffortSnapshot Snapshot, IReadOnlyList<WorkEntry> Entries);

public sealed record SetCardInitialEstimateRequest(
    string ProjectRoot,
    string CardId,
    decimal? InitialEstimate) : IRequest<SetCardInitialEstimateResult>;

public sealed record SetCardInitialEstimateResult(bool Updated, CardEffortSnapshot Snapshot);

public sealed record AddWorkEntryRequest(
    string ProjectRoot,
    string CardId,
    string Date,
    string? Time,
    decimal Spent,
    decimal Remaining) : IRequest<AddWorkEntryResult>;

public sealed record AddWorkEntryResult(bool Created, WorkEntry Entry, CardEffortSnapshot Snapshot);

public sealed record UpdateWorkEntryRequest(
    string ProjectRoot,
    string CardId,
    string EntryId,
    string? Date = null,
    string? Time = null,
    bool ClearTime = false,
    decimal? Spent = null,
    decimal? Remaining = null) : IRequest<UpdateWorkEntryResult>;

public sealed record UpdateWorkEntryResult(bool Updated, WorkEntry Entry, CardEffortSnapshot Snapshot);

public sealed record DeleteWorkEntryRequest(
    string ProjectRoot,
    string CardId,
    string EntryId) : IRequest<DeleteWorkEntryResult>;

public sealed record DeleteWorkEntryResult(bool Deleted, CardEffortSnapshot Snapshot);
