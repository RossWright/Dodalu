namespace RossWright.MetalOculus.Avalonia;

public static class MarkdownDocumentLinkResolver
{
    public static ResolvedMarkdownDocumentLink? Resolve(
        string currentDocumentRelativePath,
        string? href)
    {
        var candidates = ResolveCandidates(currentDocumentRelativePath, href);
        return candidates.Count == 0 ? null : candidates[0];
    }

    /// <summary>
    /// Returns navigation candidates in preference order:
    /// 1) relative to the current document directory,
    /// 2) project-root relative (same path from repo root).
    /// Callers that can check the filesystem should try each until a file exists.
    /// </summary>
    public static IReadOnlyList<ResolvedMarkdownDocumentLink> ResolveCandidates(
        string currentDocumentRelativePath,
        string? href)
    {
        var normalized = NormalizeHref(href);
        if (normalized is null)
        {
            return [];
        }

        var parts = normalized.Split('#', 2);
        var path = parts[0];
        var anchor = parts.Length == 2 ? NormalizeAnchor(parts[1]) : null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return [];
        }

        // Leading '/' may be authored (project-root) or injected by WebView/URI
        // parsing. Always try current-document relative first after stripping it.
        var trimmed = path.TrimStart('/');
        var results = new List<ResolvedMarkdownDocumentLink>();

        var relativeToCurrent = ResolveRelativeToCurrentDocument(currentDocumentRelativePath, trimmed);
        if (!string.IsNullOrWhiteSpace(relativeToCurrent) && IsPathInsideProjectRoot(relativeToCurrent))
        {
            results.Add(new ResolvedMarkdownDocumentLink(relativeToCurrent, anchor));
        }

        var fromProjectRoot = NormalizeRelativeProjectPath(trimmed);
        if (!string.IsNullOrWhiteSpace(fromProjectRoot)
            && IsPathInsideProjectRoot(fromProjectRoot)
            && !results.Any(candidate =>
                string.Equals(candidate.RelativePath, fromProjectRoot, StringComparison.OrdinalIgnoreCase)))
        {
            results.Add(new ResolvedMarkdownDocumentLink(fromProjectRoot, anchor));
        }

        return results;
    }

    public static string NormalizeRelativeProjectPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }

        return CollapseRelativeSegments(path.Split('#', 2)[0].Trim().Replace('\\', '/').TrimStart('/')) ?? "";
    }

    private static string? NormalizeHref(string? href)
    {
        if (string.IsNullOrWhiteSpace(href))
        {
            return null;
        }

        var normalized = Uri.UnescapeDataString(href.Trim()).Replace('\\', '/');
        if (normalized.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("http:", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("https:", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
            || IsUnsafeRootedPath(normalized))
        {
            return null;
        }

        return normalized;
    }

    private static bool IsUnsafeRootedPath(string path)
    {
        // Drive paths / UNC — not markdown local links. A single leading '/' is OK.
        return Path.IsPathRooted(path)
            && !path.StartsWith("/", StringComparison.Ordinal)
            && !path.StartsWith("./", StringComparison.Ordinal);
    }

    private static string? ResolveRelativeToCurrentDocument(string currentDocumentRelativePath, string path)
    {
        var current = NormalizeRelativeProjectPath(currentDocumentRelativePath);
        var currentDirectory = GetRelativeDirectory(current);
        var combined = string.IsNullOrEmpty(currentDirectory)
            ? path
            : $"{currentDirectory}/{path}";
        return CollapseRelativeSegments(combined.Replace('\\', '/'));
    }

    private static string GetRelativeDirectory(string relativeFilePath)
    {
        var normalized = relativeFilePath.Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        return slash < 0 ? "" : normalized[..slash];
    }

    private static string? CollapseRelativeSegments(string path)
    {
        var segments = path.Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        var stack = new List<string>();
        foreach (var segment in segments)
        {
            if (segment is ".")
            {
                continue;
            }

            if (segment is "..")
            {
                if (stack.Count == 0)
                {
                    return null;
                }

                stack.RemoveAt(stack.Count - 1);
                continue;
            }

            stack.Add(segment);
        }

        return stack.Count == 0 ? null : string.Join('/', stack);
    }

    private static bool IsPathInsideProjectRoot(string relativePath)
    {
        var collapsed = CollapseRelativeSegments(relativePath);
        return !string.IsNullOrWhiteSpace(collapsed)
            && !collapsed.StartsWith(".dodalu/", StringComparison.OrdinalIgnoreCase);
    }

    private static string? NormalizeAnchor(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}

public readonly record struct ResolvedMarkdownDocumentLink(string RelativePath, string? Anchor);
