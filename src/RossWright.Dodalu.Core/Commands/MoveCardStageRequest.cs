using RossWright.MetalChain;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core.Commands;

public sealed record MoveCardStageRequest(
    string ProjectRoot,
    string CardId,
    string TargetStage,
    int? Order = null,
    MoveCardStagePlacement Placement = MoveCardStagePlacement.Append,
    string? RequiredCurrentStage = null,
    string? BeforeCardId = null,
    bool InsertAtPosition = false) : IRequest<MoveCardStageResult>;

public enum MoveCardStagePlacement
{
    Append,
    Prepend,
    Preserve
}

public sealed record MoveCardStageResult(bool Moved, CardRecord? Card, string? Message)
{
    public static MoveCardStageResult Success(CardRecord card)
    {
        return new MoveCardStageResult(true, card, null);
    }

    public static MoveCardStageResult NotMoved(string message)
    {
        return new MoveCardStageResult(false, null, message);
    }
}
