using RossWright.MetalChain;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core.Commands;

public sealed class ListCardAttachmentsHandler(DodaluBoardStore store)
    : IRequestHandler<ListCardAttachmentsRequest, ListCardAttachmentsResult>
{
    public async Task<ListCardAttachmentsResult> Handle(
        ListCardAttachmentsRequest request,
        CancellationToken cancellationToken)
    {
        var cardId = AttachmentHandlerSupport.RequireCardId(request.CardId);
        var board = await store.LoadStateAsync(request.ProjectRoot, cancellationToken);
        var card = AttachmentHandlerSupport.RequireCard(board, cardId);
        if (DodaluBoardRules.IsBucket(card))
        {
            throw new InvalidOperationException("Buckets cannot have attachments.");
        }

        var attachments = card.Attachments ?? [];
        var items = attachments
            .Select(attachment =>
            {
                var clone = attachment.Clone();
                return new CardAttachmentListItem(
                    clone,
                    CardAttachmentService.PathExistsOnDisk(request.ProjectRoot, clone.Path));
            })
            .ToList();

        return new ListCardAttachmentsResult(cardId, items.Count, items);
    }
}

public sealed class LinkCardAttachmentHandler(
    DodaluBoardStore store,
    CardAttachmentService attachments)
    : IRequestHandler<LinkCardAttachmentRequest, LinkCardAttachmentResult>
{
    public async Task<LinkCardAttachmentResult> Handle(
        LinkCardAttachmentRequest request,
        CancellationToken cancellationToken)
    {
        var cardId = AttachmentHandlerSupport.RequireCardId(request.CardId);
        var path = AttachmentHandlerSupport.RequirePath(request.Path);
        AttachmentHandlerSupport.RequireCardExists(
            await store.LoadStateAsync(request.ProjectRoot, cancellationToken),
            cardId);

        var link = await attachments.LinkAsync(
            request.ProjectRoot,
            cardId,
            path,
            cancellationToken);
        var board = await store.LoadStateAsync(request.ProjectRoot, cancellationToken);
        var card = AttachmentHandlerSupport.RequireCard(board, cardId);
        return new LinkCardAttachmentResult(
            link.Linked,
            link.AlreadyLinked,
            link.Attachment,
            card);
    }
}

public sealed class UnlinkCardAttachmentHandler(
    DodaluBoardStore store,
    CardAttachmentService attachments)
    : IRequestHandler<UnlinkCardAttachmentRequest, UnlinkCardAttachmentResult>
{
    public async Task<UnlinkCardAttachmentResult> Handle(
        UnlinkCardAttachmentRequest request,
        CancellationToken cancellationToken)
    {
        var cardId = AttachmentHandlerSupport.RequireCardId(request.CardId);
        var path = AttachmentHandlerSupport.RequirePath(request.Path);
        AttachmentHandlerSupport.RequireCardExists(
            await store.LoadStateAsync(request.ProjectRoot, cancellationToken),
            cardId);

        var removed = await attachments.UnlinkAsync(
            request.ProjectRoot,
            cardId,
            path,
            cancellationToken);
        var board = await store.LoadStateAsync(request.ProjectRoot, cancellationToken);
        var card = AttachmentHandlerSupport.RequireCard(board, cardId);
        return new UnlinkCardAttachmentResult(removed, card);
    }
}

internal static class AttachmentHandlerSupport
{
    public static string RequireCardId(string? cardId)
    {
        if (string.IsNullOrWhiteSpace(cardId))
        {
            throw new ArgumentException("Card id is required.");
        }

        return cardId.Trim();
    }

    public static string RequirePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Path is required.");
        }

        return path.Trim();
    }

    public static void RequireCardExists(DodaluState board, string cardId)
    {
        RequireCard(board, cardId);
    }

    public static CardRecord RequireCard(DodaluState board, string cardId)
    {
        var card = board.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, cardId, StringComparison.OrdinalIgnoreCase));
        if (card is null)
        {
            throw new InvalidOperationException($"Card {cardId} was not found.");
        }

        return card;
    }
}
