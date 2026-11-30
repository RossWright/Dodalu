using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Resolves local file/folder paths from OS drag-drop and clipboard payloads.
/// </summary>
public static class AttachmentInputPaths
{
    public static IReadOnlyList<string> FromStorageItems(IEnumerable<IStorageItem>? items)
    {
        if (items is null)
        {
            return [];
        }

        var paths = new List<string>();
        foreach (var item in items)
        {
            if (TryResolveStorageItem(item, out var path))
            {
                paths.Add(path);
            }
        }

        return paths
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<string> FromDataTransfer(IDataTransfer? dataTransfer)
    {
        if (dataTransfer is null)
        {
            return [];
        }

        var fromFiles = FromStorageItems(dataTransfer.TryGetFiles());
        if (fromFiles.Count > 0)
        {
            return fromFiles;
        }

        return Core.AttachmentPathText.TryParseExistingPaths(dataTransfer.TryGetText());
    }

    public static async Task<IReadOnlyList<string>> FromClipboardAsync(IClipboard clipboard)
    {
        var files = await clipboard.TryGetFilesAsync();
        var fromFiles = FromStorageItems(files);
        if (fromFiles.Count > 0)
        {
            return fromFiles;
        }

        string? text = null;
        try
        {
            text = await clipboard.TryGetTextAsync();
        }
        catch (TimeoutException)
        {
            // Ignore clipboard timeouts; treat as empty.
        }

        return Core.AttachmentPathText.TryParseExistingPaths(text);
    }

    public static bool TryResolveStorageItem(IStorageItem? item, out string absolutePath)
    {
        absolutePath = "";
        if (item is null)
        {
            return false;
        }

        var local = item.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(local)
            && (File.Exists(local) || Directory.Exists(local)))
        {
            absolutePath = Path.GetFullPath(local);
            return true;
        }

        if (item.Path is { IsAbsoluteUri: true, Scheme: "file" } uri)
        {
            return Core.AttachmentPathText.TryResolveExistingPath(
                Uri.UnescapeDataString(uri.LocalPath),
                out absolutePath);
        }

        return Core.AttachmentPathText.TryResolveExistingPath(item.Name, out absolutePath);
    }
}
