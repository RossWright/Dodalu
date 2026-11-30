using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Builds Markdown snippets for paste-into-Spec flows and registers attachments.
/// </summary>
public sealed class CardSpecPasteService
{
    private readonly CardAttachmentService _attachments;

    public CardSpecPasteService(CardAttachmentService attachments)
    {
        _attachments = attachments;
    }

    public async Task<string?> TryBuildPasteMarkdownAsync(
        string projectRoot,
        string cardId,
        IClipboard clipboard,
        Func<IReadOnlyList<AttachmentCopySizing.Entry>, Task<bool>> confirmCopyAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(confirmCopyAsync);
        if (string.IsNullOrWhiteSpace(cardId))
        {
            return null;
        }

        var paths = await AttachmentInputPaths.FromClipboardAsync(clipboard);
        if (paths.Count > 0)
        {
            return await BuildFromPathsAsync(
                projectRoot,
                cardId,
                paths,
                CardAttachmentSources.Paste,
                confirmCopyAsync,
                cancellationToken);
        }

        var bitmap = await clipboard.TryGetBitmapAsync();
        if (bitmap is null)
        {
            return null;
        }

        await using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        var bytes = stream.ToArray();
        if (bytes.Length == 0)
        {
            return null;
        }

        if (!await confirmCopyAsync(
                [new AttachmentCopySizing.Entry("", "Pasted image", bytes.Length)]))
        {
            return null;
        }

        var attachment = await _attachments.AddImageBytesAsync(
            projectRoot,
            cardId,
            bytes,
            ".png",
            CardAttachmentSources.Paste,
            cancellationToken);
        return attachment is null
            ? null
            : BuildMarkdownForRelativePath(attachment.Path);
    }

    public async Task<string?> TryBuildDropMarkdownAsync(
        string projectRoot,
        string cardId,
        IDataTransfer dataTransfer,
        Func<IReadOnlyList<AttachmentCopySizing.Entry>, Task<bool>> confirmCopyAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentNullException.ThrowIfNull(dataTransfer);
        ArgumentNullException.ThrowIfNull(confirmCopyAsync);
        if (string.IsNullOrWhiteSpace(cardId))
        {
            return null;
        }

        if (CardAttachmentDrag.TryParseDataTransfer(dataTransfer, out var relative))
        {
            return BuildMarkdownForRelativePath(relative);
        }

        var paths = AttachmentInputPaths.FromDataTransfer(dataTransfer);
        if (paths.Count == 0)
        {
            return null;
        }

        return await BuildFromPathsAsync(
            projectRoot,
            cardId,
            paths,
            CardAttachmentSources.Drop,
            confirmCopyAsync,
            cancellationToken);
    }

    private async Task<string?> BuildFromPathsAsync(
        string projectRoot,
        string cardId,
        IReadOnlyList<string> absolutePaths,
        string source,
        Func<IReadOnlyList<AttachmentCopySizing.Entry>, Task<bool>> confirmCopyAsync,
        CancellationToken cancellationToken)
    {
        var needsCopy = AttachmentCopySizing.PathsNeedingCopy(projectRoot, absolutePaths);
        if (needsCopy.Count > 0
            && !await confirmCopyAsync(AttachmentCopySizing.Measure(needsCopy)))
        {
            return null;
        }

        var snippets = new List<string>();
        foreach (var absolutePath in absolutePaths)
        {
            var relative = await EnsureAttachedAndGetRelativePathAsync(
                projectRoot,
                cardId,
                absolutePath,
                source,
                cancellationToken);
            if (string.IsNullOrWhiteSpace(relative))
            {
                continue;
            }

            snippets.Add(BuildMarkdownForRelativePath(relative));
        }

        return snippets.Count == 0 ? null : string.Join("\n", snippets);
    }

    private async Task<string?> EnsureAttachedAndGetRelativePathAsync(
        string projectRoot,
        string cardId,
        string absolutePath,
        string source,
        CancellationToken cancellationToken)
    {
        if (CardAttachmentService.TryGetProjectRelativePath(projectRoot, absolutePath, out var inProjectRelative))
        {
            await _attachments.AddFilesAsync(
                projectRoot,
                cardId,
                [absolutePath],
                source,
                cancellationToken);
            return inProjectRelative;
        }

        var result = await _attachments.AddFilesDetailedAsync(
            projectRoot,
            cardId,
            [absolutePath],
            source,
            cancellationToken);
        return result.Added.Count > 0 ? result.Added[0].Path : null;
    }

    public static string BuildMarkdownForRelativePath(string relativePath)
    {
        var normalized = BackingDocumentConventions.NormalizePath(relativePath);
        var label = Path.GetFileNameWithoutExtension(
            normalized.Replace('/', Path.DirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(label))
        {
            label = "attachment";
        }

        return CardAttachmentService.IsImagePath(normalized)
            ? $"![{label}]({normalized})"
            : $"[{label}]({normalized})";
    }
}
