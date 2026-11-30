using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

/// <summary>Stage/bucket remaining and spent sums from board + work file.</summary>
public static class EffortAggregates
{
    public static decimal StageRemaining(DodaluState state, DodaluWorkFile work, string stageId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentException.ThrowIfNullOrWhiteSpace(stageId);

        return EffortFormat.Normalize(
            EnumerateActiveCardsInStage(state, stageId)
                .Sum(card => CardRemaining(work, card.Id)));
    }

    public static decimal StageSpent(DodaluState state, DodaluWorkFile work, string stageId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentException.ThrowIfNullOrWhiteSpace(stageId);

        return EffortFormat.Normalize(
            EnumerateActiveCardsInStage(state, stageId)
                .Sum(card => CardSpent(work, card.Id)));
    }

    public static decimal BucketRemaining(DodaluState state, DodaluWorkFile work, string bucketId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketId);

        return EffortFormat.Normalize(
            DodaluBoardRules.ActiveChildren(state, bucketId)
                .Where(card => !string.Equals(card.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase))
                .Sum(card => CardRemaining(work, card.Id)));
    }

    public static decimal BucketSpent(DodaluState state, DodaluWorkFile work, string bucketId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketId);

        return EffortFormat.Normalize(
            DodaluBoardRules.ActiveChildren(state, bucketId)
                .Where(card => !string.Equals(card.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase))
                .Sum(card => CardSpent(work, card.Id)));
    }

    public static bool StageHasAnyEffortSet(DodaluState state, DodaluWorkFile work, string stageId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentException.ThrowIfNullOrWhiteSpace(stageId);

        return EnumerateActiveCardsInStage(state, stageId)
            .Any(card => CardHasEffortSet(work, card.Id));
    }

    public static bool BucketHasAnyEffortSet(DodaluState state, DodaluWorkFile work, string bucketId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketId);

        return DodaluBoardRules.ActiveChildren(state, bucketId)
            .Where(card => !string.Equals(card.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase))
            .Any(card => CardHasEffortSet(work, card.Id));
    }

    public static decimal CardRemaining(DodaluWorkFile work, string cardId)
    {
        work.Cards.TryGetValue(cardId, out var log);
        return CardWorkRules.RemainingOf(log);
    }

    public static decimal CardSpent(DodaluWorkFile work, string cardId)
    {
        work.Cards.TryGetValue(cardId, out var log);
        return CardWorkRules.SpentTotalOf(log);
    }

    public static bool CardHasEffortSet(DodaluWorkFile work, string cardId)
    {
        work.Cards.TryGetValue(cardId, out var log);
        return CardWorkRules.HasEffortSet(log);
    }

    public static IEnumerable<CardRecord> EnumerateActiveCardsInStage(DodaluState state, string stageId)
    {
        foreach (var card in DodaluBoardRules.ActiveCards(state))
        {
            if (string.Equals(card.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(
                    DodaluBoardRules.GetParentStageId(state, card),
                    stageId,
                    StringComparison.OrdinalIgnoreCase))
            {
                yield return card;
            }
        }
    }
}
