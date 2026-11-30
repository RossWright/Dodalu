using System.Text.RegularExpressions;

namespace RossWright.MetalOculus.Avalonia;

/// <summary>
/// Resolves local Markdown image references to file URIs for MarkView preview.
/// </summary>
public static class MarkdownLocalResourceResolver
{
    private static readonly Regex MarkdownImage = new(
        @"!\[(?<alt>[^\]]*)\]\((?<url>[^)]+)\)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string LinkifyLocalImages(
        string markdown,
        string projectRoot,
        string specAbsolutePath)
    {
        if (string.IsNullOrEmpty(markdown)
            || string.IsNullOrWhiteSpace(projectRoot)
            || string.IsNullOrWhiteSpace(specAbsolutePath))
        {
            return markdown;
        }

        var projectFull = Path.GetFullPath(projectRoot);
        var specFull = Path.GetFullPath(specAbsolutePath);
        var specDir = Path.GetDirectoryName(specFull) ?? projectFull;

        return MarkdownImage.Replace(markdown, match =>
        {
            var url = match.Groups["url"].Value.Trim();
            if (IsRemoteOrDataUrl(url))
            {
                return match.Value;
            }

            var absolute = TryResolveLocalPath(url, projectFull, specDir);
            if (absolute is null || !File.Exists(absolute))
            {
                return match.Value;
            }

            var uri = new Uri(absolute).AbsoluteUri;
            return $"![{match.Groups["alt"].Value}]({uri})";
        });
    }

    public static string? TryResolveLocalPath(
        string url,
        string projectRoot,
        string specDirectory)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var trimmed = url.Trim();
        if (IsRemoteOrDataUrl(trimmed))
        {
            return null;
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var absoluteUri) && absoluteUri.IsFile)
        {
            var filePath = Uri.UnescapeDataString(absoluteUri.LocalPath);
            return File.Exists(filePath) ? Path.GetFullPath(filePath) : null;
        }

        if (trimmed.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out absoluteUri) && absoluteUri.IsFile)
            {
                var filePath = Uri.UnescapeDataString(absoluteUri.LocalPath);
                return File.Exists(filePath) ? Path.GetFullPath(filePath) : null;
            }

            return null;
        }

        var projectCandidate = Path.GetFullPath(
            Path.Combine(projectRoot, trimmed.Replace('/', Path.DirectorySeparatorChar)));
        if (File.Exists(projectCandidate))
        {
            return projectCandidate;
        }

        var specCandidate = Path.GetFullPath(
            Path.Combine(specDirectory, trimmed.Replace('/', Path.DirectorySeparatorChar)));
        if (File.Exists(specCandidate))
        {
            return specCandidate;
        }

        return null;
    }

    private static bool IsRemoteOrDataUrl(string url)
    {
        return url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase);
    }
}
