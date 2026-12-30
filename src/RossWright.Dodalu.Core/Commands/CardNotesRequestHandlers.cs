using RossWright.MetalChain;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core.Commands;

public sealed class ListCardNotesHandler(DodaluBoardStore boardStore, CardNotesStore notesStore)
    : IRequestHandler<ListCardNotesRequest, ListCardNotesResult>
{
    public async Task<ListCardNotesResult> Handle(
        ListCardNotesRequest request,
        CancellationToken cancellationToken)
    {
        var (card, specDir) = await CardNotesHandlerSupport.RequireWorkCardAsync(
            boardStore,
            request.ProjectRoot,
            request.CardId,
            cancellationToken);
        var notes = await notesStore.LoadAsync(
            request.ProjectRoot,
            specDir,
            card.Id,
            cancellationToken);
        return new ListCardNotesResult(card.Id, notes.Count, notes);
    }
}

public sealed class AddCardNoteHandler(DodaluBoardStore boardStore, CardNotesStore notesStore)
    : IRequestHandler<AddCardNoteRequest, AddCardNoteResult>
{
    public async Task<AddCardNoteResult> Handle(
        AddCardNoteRequest request,
        CancellationToken cancellationToken)
    {
        var (card, specDir) = await CardNotesHandlerSupport.RequireWorkCardAsync(
            boardStore,
            request.ProjectRoot,
            request.CardId,
            cancellationToken);
        var note = await notesStore.AddAsync(
            request.ProjectRoot,
            specDir,
            card.Id,
            request.Text,
            cancellationToken: cancellationToken);
        var notes = await notesStore.LoadAsync(
            request.ProjectRoot,
            specDir,
            card.Id,
            cancellationToken);
        return new AddCardNoteResult(true, note, notes);
    }
}

public sealed class DeleteCardNoteHandler(DodaluBoardStore boardStore, CardNotesStore notesStore)
    : IRequestHandler<DeleteCardNoteRequest, DeleteCardNoteResult>
{
    public async Task<DeleteCardNoteResult> Handle(
        DeleteCardNoteRequest request,
        CancellationToken cancellationToken)
    {
        var (card, specDir) = await CardNotesHandlerSupport.RequireWorkCardAsync(
            boardStore,
            request.ProjectRoot,
            request.CardId,
            cancellationToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.NoteId);
        var deleted = await notesStore.DeleteAsync(
            request.ProjectRoot,
            specDir,
            card.Id,
            request.NoteId,
            cancellationToken);
        var notes = await notesStore.LoadAsync(
            request.ProjectRoot,
            specDir,
            card.Id,
            cancellationToken);
        return new DeleteCardNoteResult(deleted, notes);
    }
}

internal static class CardNotesHandlerSupport
{
    public static async Task<(CardRecord Card, string? SpecDocumentsDirectory)> RequireWorkCardAsync(
        DodaluBoardStore boardStore,
        string projectRoot,
        string cardId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);
        var board = await boardStore.LoadStateAsync(projectRoot, cancellationToken);
        var card = DodaluBoardRules.FindCard(board, cardId.Trim());
        if (DodaluBoardRules.IsBucket(card))
        {
            throw new InvalidOperationException("Buckets cannot have notes.");
        }

        return (card, board.SpecDocumentsDirectory);
    }
}
