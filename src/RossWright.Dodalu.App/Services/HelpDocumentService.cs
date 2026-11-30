using System.Text;
using Avalonia.Platform;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Loads app-shipped Help Markdown from <c>avares://Dodalu/Help/</c>.
/// </summary>
public sealed class HelpDocumentService
{
    public const string IndexFileName = "index.md";
    public const string BoardsPage = "boards.md";
    public const string BoardPage = "board.md";
    public const string ResourcePrefix = "avares://Dodalu/Help/";

    private static readonly HashSet<string> KnownPages = new(StringComparer.OrdinalIgnoreCase)
    {
        "index.md",
        "workflows.md",
        "boards.md",
        "board.md",
        "cards.md",
        "buckets.md",
        "stages.md",
        "specs.md",
        "attachments.md",
        "tags.md",
        "appearance.md",
        "agents-mcp.md",
        "settings.md",
        "shortcuts.md"
    };

    public HelpDocumentInfo Index => LoadRequired(IndexFileName);

    public bool TryLoad(string? relativePath, out HelpDocumentInfo document)
    {
        document = default!;
        var normalized = NormalizePageName(relativePath);
        if (normalized is null || !KnownPages.Contains(normalized))
        {
            return false;
        }

        if (!TryReadResource(normalized, out var markdown))
        {
            return false;
        }

        document = new HelpDocumentInfo(
            RelativePath: normalized,
            Title: TitleFromFileName(normalized),
            Markdown: markdown);
        return true;
    }

    public HelpDocumentInfo LoadRequired(string relativePath)
    {
        if (!TryLoad(relativePath, out var document))
        {
            throw new FileNotFoundException($"Help page '{relativePath}' was not found in the app pack.");
        }

        return document;
    }

    public static string? NormalizePageName(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        var path = relativePath.Trim().Replace('\\', '/').Split('#', 2)[0].Trim();
        path = path.TrimStart('/');
        if (path.StartsWith("./", StringComparison.Ordinal))
        {
            path = path[2..];
        }

        if (path.Contains("..", StringComparison.Ordinal)
            || path.Contains('/', StringComparison.Ordinal)
            || Path.IsPathRooted(path))
        {
            return null;
        }

        if (!path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            path += ".md";
        }

        path = path.ToLowerInvariant();
        return string.Equals(path, "columns.md", StringComparison.Ordinal)
            ? "stages.md"
            : path;
    }

    public static string? NormalizeAnchor(string? href)
    {
        if (string.IsNullOrWhiteSpace(href))
        {
            return null;
        }

        var parts = href.Trim().Replace('\\', '/').Split('#', 2);
        return parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[1])
            ? parts[1].Trim()
            : null;
    }

    private static string TitleFromFileName(string fileName)
    {
        if (string.Equals(fileName, IndexFileName, StringComparison.OrdinalIgnoreCase))
        {
            return "Help";
        }

        if (string.Equals(fileName, "agents-mcp.md", StringComparison.OrdinalIgnoreCase))
        {
            return "Agents & MCP";
        }

        if (string.Equals(fileName, "workflows.md", StringComparison.OrdinalIgnoreCase))
        {
            return "Ways to use Dodalu";
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        return string.Join(' ', stem.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Length <= 3 && !string.Equals(part, "mcp", StringComparison.OrdinalIgnoreCase)
                ? part.ToUpperInvariant()
                : char.ToUpperInvariant(part[0]) + part[1..]));
    }

    private static bool TryReadResource(string fileName, out string markdown)
    {
        markdown = "";
        try
        {
            var uri = new Uri(ResourcePrefix + fileName);
            using var stream = AssetLoader.Open(uri);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            markdown = reader.ReadToEnd();
            return true;
        }
        catch
        {
            // Fallback for hosts without Avalonia asset loader (unit tests).
            return TryReadFromSourceTree(fileName, out markdown);
        }
    }

    private static bool TryReadFromSourceTree(string fileName, out string markdown)
    {
        markdown = "";
        try
        {
            // Prefer the App assembly (this type), not the test host assembly.
            var asm = typeof(HelpDocumentService).Assembly.Location;
            var dir = Path.GetDirectoryName(asm);
            if (string.IsNullOrWhiteSpace(dir))
            {
                return false;
            }

            // bin/Debug/netXX → project Help/, or Content copied beside the exe.
            var candidates = new[]
            {
                Path.Combine(dir, "Help", fileName),
                Path.GetFullPath(Path.Combine(dir, "..", "..", "..", "Help", fileName)),
                Path.GetFullPath(Path.Combine(dir, "..", "..", "..", "..", "RossWright.Dodalu.App", "Help", fileName))
            };
            foreach (var path in candidates)
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                markdown = File.ReadAllText(path);
                return true;
            }
        }
        catch
        {
        }

        return false;
    }
}

public sealed record HelpDocumentInfo(string RelativePath, string Title, string Markdown);
