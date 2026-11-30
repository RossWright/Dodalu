namespace RossWright.Dodalu.Core;

public static class BackingDocumentConventions
{
    public static bool IsVersionedMarkdownPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var normalized = NormalizePath(path);
        return normalized.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
            && !normalized.StartsWith($"{DodaluBoardStore.ReservedWorkspaceDirectoryName}/", StringComparison.OrdinalIgnoreCase)
            && !normalized.StartsWith("../", StringComparison.Ordinal)
            && !normalized.Contains("/../", StringComparison.Ordinal)
            && !Path.IsPathRooted(normalized);
    }

    public static string NormalizePath(string path)
    {
        return path.Trim().Replace('\\', '/');
    }
}
