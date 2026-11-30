using RossWright.MetalChain;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core.Commands;

public sealed class MoveCardStageHandler(DodaluBoardStore store)
    : IRequestHandler<MoveCardStageRequest, MoveCardStageResult>
{
    public async Task<MoveCardStageResult> Handle(
        MoveCardStageRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.CardId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TargetStage);

        var result = await store.UpdateStateAsync(
            request.ProjectRoot,
            state => MoveCard(state, request),
            cancellationToken);

        return result.Result;
    }

    private static DodaluBoardUpdate<MoveCardStageResult> MoveCard(
        DodaluState state,
        MoveCardStageRequest request)
    {
        DodaluBoardRules.EnsureStageExists(state, request.TargetStage);
        var card = DodaluBoardRules.FindCard(state, request.CardId);

        if (!string.IsNullOrWhiteSpace(request.RequiredCurrentStage)
            && !string.Equals(
                DodaluBoardRules.GetParentStageId(state, card),
                request.RequiredCurrentStage,
                StringComparison.OrdinalIgnoreCase))
        {
            return DodaluBoardUpdate<MoveCardStageResult>.NoChange(
                MoveCardStageResult.NotMoved(
                    $"Card '{card.Id}' is in stage '{DodaluBoardRules.GetParentStageId(state, card)}', not '{request.RequiredCurrentStage}'."));
        }

        if (request.InsertAtPosition || !string.IsNullOrWhiteSpace(request.BeforeCardId))
        {
            if (!DodaluBoardRules.MoveCardBefore(state, card, request.TargetStage, request.BeforeCardId))
            {
                return DodaluBoardUpdate<MoveCardStageResult>.NoChange(
                    MoveCardStageResult.NotMoved("Card is already in that position."));
            }

            return DodaluBoardUpdate<MoveCardStageResult>.Save(MoveCardStageResult.Success(card));
        }

        var order = ResolveOrder(state, card, request);
        var stageChanged = card.Parent?.IsStage(request.TargetStage) != true;
        var orderChanged = card.Index != order;
        var wasArchived = card.IsArchived;
        if (!stageChanged && !orderChanged && !wasArchived)
        {
            return DodaluBoardUpdate<MoveCardStageResult>.NoChange(
                MoveCardStageResult.NotMoved("Card is already in that position."));
        }

        DodaluBoardRules.SetParentStage(card, request.TargetStage);
        card.Index = order;
        card.IsArchived = false;
        card.ArchivedAtUtc = null;

        return DodaluBoardUpdate<MoveCardStageResult>.Save(MoveCardStageResult.Success(card));
    }

    private static int ResolveOrder(DodaluState state, CardRecord card, MoveCardStageRequest request)
    {
        if (request.Order is > 0)
        {
            return request.Order.Value;
        }

        return request.Placement switch
        {
            MoveCardStagePlacement.Prepend => PreviousOrder(state, request.TargetStage),
            MoveCardStagePlacement.Preserve => card.Index,
            _ => DodaluBoardRules.NextOrder(state, request.TargetStage)
        };
    }

    private static int PreviousOrder(DodaluState state, string stage)
    {
        return DodaluBoardRules.Normalize(state).Cards
            .Where(card => DodaluBoardRules.IsTopLevelInStage(card, stage))
            .Select(card => card.Index)
            .DefaultIfEmpty(10)
            .Min() - 10;
    }
}
