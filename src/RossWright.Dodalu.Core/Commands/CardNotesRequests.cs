using RossWright.MetalChain;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core.Commands;

public sealed record ListCardNotesRequest(string ProjectRoot, string CardId)
    : IRequest<ListCardNotesResult>;

public sealed record ListCardNotesResult(
    string CardId,
    int Count,
    IReadOnlyList<CardNote> Notes);

public sealed record AddCardNoteRequest(string ProjectRoot, string CardId, string Text)
    : IRequest<AddCardNoteResult>;

public sealed record AddCardNoteResult(bool Created, CardNote Note, IReadOnlyList<CardNote> Notes);

public sealed record DeleteCardNoteRequest(string ProjectRoot, string CardId, string NoteId)
    : IRequest<DeleteCardNoteResult>;

public sealed record DeleteCardNoteResult(bool Deleted, IReadOnlyList<CardNote> Notes);
