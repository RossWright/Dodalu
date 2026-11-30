using Avalonia.Input;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Builds Markdown snippets when attachments are dropped onto the Spec editor.
/// </summary>
public static class AttachmentDropMarkdown
{
    public static string? TryBuildFromDataTransfer(IDataTransfer? dataTransfer, string projectRoot)
    {
        if (CardAttachmentDrag.TryParseDataTransfer(dataTransfer, out var relative))
        {
            return CardSpecPasteService.BuildMarkdownForRelativePath(relative);
        }

        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            return null;
        }

        var paths = AttachmentInputPaths.FromDataTransfer(dataTransfer);
        if (paths.Count != 1)
        {
            return null;
        }

        if (!CardAttachmentService.TryGetProjectRelativePath(projectRoot, paths[0], out relative))
        {
            return null;
        }

        return CardSpecPasteService.BuildMarkdownForRelativePath(relative);
    }

    public static bool CanAcceptDataTransfer(IDataTransfer? dataTransfer, string projectRoot)
    {
        if (CardAttachmentDrag.TryParseDataTransfer(dataTransfer, out _))
        {
            return true;
        }

        return AttachmentInputPaths.FromDataTransfer(dataTransfer).Count > 0;
    }
}
