using RossWright.MetalChain;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core.Commands;

public sealed record ListCardAttachmentsRequest(string ProjectRoot, string CardId)
    : IRequest<ListCardAttachmentsResult>;

public sealed record ListCardAttachmentsResult(
    string CardId,
    int Count,
    IReadOnlyList<CardAttachmentListItem> Attachments);

public sealed record CardAttachmentListItem(CardAttachment Attachment, bool ExistsOnDisk);

public sealed record LinkCardAttachmentRequest(string ProjectRoot, string CardId, string Path)
    : IRequest<LinkCardAttachmentResult>;

public sealed record LinkCardAttachmentResult(
    bool Linked,
    bool AlreadyLinked,
    CardAttachment? Attachment,
    CardRecord Card);

public sealed record UnlinkCardAttachmentRequest(string ProjectRoot, string CardId, string Path)
    : IRequest<UnlinkCardAttachmentResult>;

public sealed record UnlinkCardAttachmentResult(bool Removed, CardRecord Card);
