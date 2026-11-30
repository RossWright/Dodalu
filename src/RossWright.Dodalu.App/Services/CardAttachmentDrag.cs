using Avalonia.Input;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Payload for internal attachment drag-reorder from the card popout.
/// </summary>
public static class CardAttachmentDrag
{
    public const string Prefix = "dodalu-card-attachment:";

    public static string Payload(string relativePath) =>
        Prefix + BackingDocumentConventions.NormalizePath(relativePath);

    public static bool TryParsePayload(string? text, out string relativePath)
    {
        relativePath = "";
        if (string.IsNullOrWhiteSpace(text)
            || !text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        relativePath = text.Substring(Prefix.Length);
        return !string.IsNullOrWhiteSpace(relativePath);
    }

    public static bool TryParseDataTransfer(IDataTransfer? dataTransfer, out string relativePath)
    {
        if (TryParsePayload(dataTransfer?.TryGetText() as string, out relativePath))
        {
            return true;
        }

        relativePath = "";
        return false;
    }
}
