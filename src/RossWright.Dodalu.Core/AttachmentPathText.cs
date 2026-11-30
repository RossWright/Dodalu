namespace RossWright.Dodalu.Core;

/// <summary>
/// Parses clipboard / drop text into existing local file or folder paths.
/// Linux file managers often put a plain path or text/uri-list instead of a
/// dedicated file clipboard format.
/// </summary>
public static class AttachmentPathText
{
    private static readonly HashSet<string> IgnoredLines = new(StringComparer.OrdinalIgnoreCase)
    {
        "copy",
        "cut",
        "link"
    };

    /// <summary>
    /// When <paramref name="text"/> is only existing local paths (and optional
    /// gnome-copied-files keywords), returns those paths. Otherwise empty —
    /// so normal multi-line text paste is not stolen.
    /// </summary>
    public static IReadOnlyList<string> TryParseExistingPaths(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var lines = text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n', StringSplitOptions.None)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#') && !IgnoredLines.Contains(line))
            .ToList();

        if (lines.Count == 0)
        {
            return [];
        }

        var paths = new List<string>(lines.Count);
        foreach (var line in lines)
        {
            if (!TryResolveExistingPath(line, out var path))
            {
                return [];
            }

            paths.Add(path);
        }

        return paths
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static bool TryResolveExistingPath(string? candidate, out string absolutePath)
    {
        absolutePath = "";
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        var raw = candidate.Trim().Trim('"');
        if (raw.Length == 0)
        {
            return false;
        }

        if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) && uri.IsFile)
        {
            raw = Uri.UnescapeDataString(uri.LocalPath);
        }
        else if (raw.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            // file:/path or malformed variants
            if (Uri.TryCreate(raw, UriKind.Absolute, out uri) && uri.IsFile)
            {
                raw = Uri.UnescapeDataString(uri.LocalPath);
            }
        }

        try
        {
            var full = Path.GetFullPath(raw);
            if (File.Exists(full) || Directory.Exists(full))
            {
                absolutePath = full;
                return true;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        return false;
    }
}
