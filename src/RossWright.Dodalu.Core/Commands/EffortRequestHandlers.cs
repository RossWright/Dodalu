using RossWright.MetalChain;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core.Commands;

public sealed class GetCardEffortHandler(DodaluBoardStore boardStore, DodaluWorkStore workStore)
    : IRequestHandler<GetCardEffortRequest, GetCardEffortResult>
{
    public async Task<GetCardEffortResult> Handle(GetCardEffortRequest request, CancellationToken cancellationToken)
    {
        var cardId = EffortHandlerSupport.RequireCardId(request.CardId);
        await EffortHandlerSupport.RequireCardExistsAsync(boardStore, request.ProjectRoot, cardId, cancellationToken);
        var work = await workStore.LoadAsync(request.ProjectRoot, cancellationToken);
        work.Cards.TryGetValue(cardId, out var log);
        var entries = CardWorkRules.OrderChronologically(log?.Entries ?? []).Select(e => e.Clone()).ToList();
        return new GetCardEffortResult(CardWorkRules.Snapshot(cardId, log), entries);
    }
}

public sealed class SetCardInitialEstimateHandler(DodaluBoardStore boardStore, DodaluWorkStore workStore)
    : IRequestHandler<SetCardInitialEstimateRequest, SetCardInitialEstimateResult>
{
    public async Task<SetCardInitialEstimateResult> Handle(
        SetCardInitialEstimateRequest request,
        CancellationToken cancellationToken)
    {
        var cardId = EffortHandlerSupport.RequireCardId(request.CardId);
        await EffortHandlerSupport.RequireActiveCardAsync(boardStore, request.ProjectRoot, cardId, cancellationToken);

        decimal? estimate = null;
        if (request.InitialEstimate is { } raw)
        {
            estimate = EffortFormat.Normalize(raw);
        }

        var snapshot = await workStore.UpdateAsync(
            request.ProjectRoot,
            file =>
            {
                file.Cards.TryGetValue(cardId, out var log);
                log ??= new CardWorkLog();
                if (CardWorkRules.HasWorkEntries(log))
                {
                    throw new InvalidOperationException(
                        "Initial estimate cannot be changed after work has been logged.");
                }

                log.InitialEstimate = estimate;
                if (estimate is null && log.Entries.Count == 0)
                {
                    file.Cards.Remove(cardId);
                }
                else
                {
                    file.Cards[cardId] = log;
                }

                file.Cards.TryGetValue(cardId, out var saved);
                return CardWorkRules.Snapshot(cardId, saved);
            },
            cancellationToken);

        return new SetCardInitialEstimateResult(true, snapshot);
    }
}

public sealed class AddWorkEntryHandler(DodaluBoardStore boardStore, DodaluWorkStore workStore)
    : IRequestHandler<AddWorkEntryRequest, AddWorkEntryResult>
{
    public async Task<AddWorkEntryResult> Handle(AddWorkEntryRequest request, CancellationToken cancellationToken)
    {
        var cardId = EffortHandlerSupport.RequireCardId(request.CardId);
        await EffortHandlerSupport.RequireActiveCardAsync(boardStore, request.ProjectRoot, cardId, cancellationToken);
        if (!CardWorkRules.TryParseDate(request.Date, out _))
        {
            throw new ArgumentException("Work entry date must be YYYY-MM-DD.", nameof(request.Date));
        }

        string? time = null;
        if (!string.IsNullOrWhiteSpace(request.Time))
        {
            if (!CardWorkRules.TryParseTime(request.Time, out var parsed))
            {
                throw new ArgumentException("Work entry time must be HH:mm or omitted.", nameof(request.Time));
            }

            time = CardWorkRules.FormatTime(parsed);
        }

        var spent = EffortFormat.Normalize(request.Spent);
        var remaining = EffortFormat.Normalize(request.Remaining);
        var entry = new WorkEntry
        {
            Id = CardWorkRules.NewEntryId(),
            Date = request.Date.Trim(),
            Time = time,
            Spent = spent,
            Remaining = remaining
        };

        var snapshot = await workStore.UpdateAsync(
            request.ProjectRoot,
            file =>
            {
                if (!file.Cards.TryGetValue(cardId, out var log))
                {
                    log = new CardWorkLog();
                    file.Cards[cardId] = log;
                }

                log.Entries.Add(entry.Clone());
                return CardWorkRules.Snapshot(cardId, log);
            },
            cancellationToken);

        return new AddWorkEntryResult(true, entry, snapshot);
    }
}

public sealed class UpdateWorkEntryHandler(DodaluBoardStore boardStore, DodaluWorkStore workStore)
    : IRequestHandler<UpdateWorkEntryRequest, UpdateWorkEntryResult>
{
    public async Task<UpdateWorkEntryResult> Handle(UpdateWorkEntryRequest request, CancellationToken cancellationToken)
    {
        var cardId = EffortHandlerSupport.RequireCardId(request.CardId);
        var entryId = EffortHandlerSupport.RequireEntryId(request.EntryId);
        await EffortHandlerSupport.RequireActiveCardAsync(boardStore, request.ProjectRoot, cardId, cancellationToken);

        WorkEntry? updated = null;
        var snapshot = await workStore.UpdateAsync(
            request.ProjectRoot,
            file =>
            {
                if (!file.Cards.TryGetValue(cardId, out var log))
                {
                    throw new InvalidOperationException($"No work log for card {cardId}.");
                }

                var entry = log.Entries.FirstOrDefault(e =>
                    string.Equals(e.Id, entryId, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException($"Work entry {entryId} was not found.");

                if (request.Date is not null)
                {
                    if (!CardWorkRules.TryParseDate(request.Date, out _))
                    {
                        throw new ArgumentException("Work entry date must be YYYY-MM-DD.");
                    }

                    entry.Date = request.Date.Trim();
                }

                if (request.ClearTime)
                {
                    entry.Time = null;
                }
                else if (request.Time is not null)
                {
                    if (string.IsNullOrWhiteSpace(request.Time))
                    {
                        entry.Time = null;
                    }
                    else if (!CardWorkRules.TryParseTime(request.Time, out var parsed))
                    {
                        throw new ArgumentException("Work entry time must be HH:mm or omitted.");
                    }
                    else
                    {
                        entry.Time = CardWorkRules.FormatTime(parsed);
                    }
                }

                if (request.Spent is { } spent)
                {
                    entry.Spent = EffortFormat.Normalize(spent);
                }

                if (request.Remaining is { } remaining)
                {
                    entry.Remaining = EffortFormat.Normalize(remaining);
                }

                updated = entry.Clone();
                return CardWorkRules.Snapshot(cardId, log);
            },
            cancellationToken);

        return new UpdateWorkEntryResult(true, updated!, snapshot);
    }
}

public sealed class DeleteWorkEntryHandler(DodaluBoardStore boardStore, DodaluWorkStore workStore)
    : IRequestHandler<DeleteWorkEntryRequest, DeleteWorkEntryResult>
{
    public async Task<DeleteWorkEntryResult> Handle(DeleteWorkEntryRequest request, CancellationToken cancellationToken)
    {
        var cardId = EffortHandlerSupport.RequireCardId(request.CardId);
        var entryId = EffortHandlerSupport.RequireEntryId(request.EntryId);
        await EffortHandlerSupport.RequireActiveCardAsync(boardStore, request.ProjectRoot, cardId, cancellationToken);

        var snapshot = await workStore.UpdateAsync(
            request.ProjectRoot,
            file =>
            {
                if (!file.Cards.TryGetValue(cardId, out var log))
                {
                    throw new InvalidOperationException($"No work log for card {cardId}.");
                }

                var removed = log.Entries.RemoveAll(e =>
                    string.Equals(e.Id, entryId, StringComparison.OrdinalIgnoreCase));
                if (removed == 0)
                {
                    throw new InvalidOperationException($"Work entry {entryId} was not found.");
                }

                if (log.InitialEstimate is null && log.Entries.Count == 0)
                {
                    file.Cards.Remove(cardId);
                    return CardWorkRules.Snapshot(cardId, null);
                }

                return CardWorkRules.Snapshot(cardId, log);
            },
            cancellationToken);

        return new DeleteWorkEntryResult(true, snapshot);
    }
}

internal static class EffortHandlerSupport
{
    public static string RequireCardId(string? cardId)
    {
        if (string.IsNullOrWhiteSpace(cardId))
        {
            throw new ArgumentException("Card id is required.");
        }

        return cardId.Trim();
    }

    public static string RequireEntryId(string? entryId)
    {
        if (string.IsNullOrWhiteSpace(entryId))
        {
            throw new ArgumentException("Work entry id is required.");
        }

        return entryId.Trim();
    }

    public static async Task RequireCardExistsAsync(
        DodaluBoardStore boardStore,
        string projectRoot,
        string cardId,
        CancellationToken cancellationToken)
    {
        var board = await boardStore.LoadStateAsync(projectRoot, cancellationToken);
        var card = board.Cards.FirstOrDefault(c =>
            string.Equals(c.Id, cardId, StringComparison.OrdinalIgnoreCase));
        if (card is null)
        {
            throw new InvalidOperationException($"Card {cardId} was not found.");
        }

        if (string.Equals(card.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Buckets do not have effort.");
        }
    }

    public static async Task RequireActiveCardAsync(
        DodaluBoardStore boardStore,
        string projectRoot,
        string cardId,
        CancellationToken cancellationToken)
    {
        await RequireCardExistsAsync(boardStore, projectRoot, cardId, cancellationToken);
    }
}
