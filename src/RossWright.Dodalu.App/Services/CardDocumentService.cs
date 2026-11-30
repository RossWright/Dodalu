using System.Text;
using System.Text.RegularExpressions;
using RossWright.MetalChain;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Services;

public sealed class CardDocumentService
{
    private readonly DodaluProjectService _projects;
    private readonly IMediator? _mediator;

    public CardDocumentService(DodaluProjectService projects, IMediator? mediator = null)
    {
        _projects = projects;
        _mediator = mediator;
    }

    /// <summary>
    /// Creates the Spec Markdown file if missing.
    /// Requires <see cref="CardRecord.BackingDoc"/> to already be set — does not invent a path.
    /// </summary>
    public async Task<CardDocumentInfo> EnsureDocumentAsync(string projectRoot, CardRecord card)
    {
        if (string.IsNullOrWhiteSpace(card.Id))
        {
            throw new InvalidOperationException("Card is missing an id.");
        }

        var state = await _projects.LoadStateAsync(projectRoot);
        var stateCard = state.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, card.Id, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Card '{card.Id}' no longer exists on the Dodalu Board.");

        if (!BackingDocumentConventions.IsVersionedMarkdownPath(stateCard.BackingDoc))
        {
            throw new InvalidOperationException(
                "This card has no Spec path. Set Spec on the card to create or link a Markdown document.");
        }

        var relativePath = BackingDocumentConventions.NormalizePath(stateCard.BackingDoc!);
        var boardChanged = false;
        if (!string.Equals(stateCard.BackingDoc, relativePath, StringComparison.Ordinal))
        {
            stateCard.BackingDoc = relativePath;
            boardChanged = true;
        }

        var absolutePath = ResolveProjectRelativePath(projectRoot, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);

        if (!File.Exists(absolutePath) || new FileInfo(absolutePath).Length == 0)
        {
            // Missing or empty (save-picker stub): seed from card title/summary.
            var markdown = BuildInitialDocument(stateCard);
            await File.WriteAllTextAsync(absolutePath, markdown, Encoding.UTF8);
        }

        if (boardChanged)
        {
            if (_mediator is not null)
            {
                await _mediator.Send(new UpdateCardRequest(projectRoot, new BoardCardInput
                {
                    Id = stateCard.Id,
                    BackingDoc = stateCard.BackingDoc
                }));
            }
            else
            {
                await _projects.SaveStateAsync(projectRoot, state);
            }
        }

        return new CardDocumentInfo(stateCard.Id, stateCard.Title, relativePath, absolutePath);
    }

    public async Task<string> ReadMarkdownAsync(CardDocumentInfo document)
    {
        return await File.ReadAllTextAsync(document.AbsolutePath, Encoding.UTF8);
    }

    public async Task WriteMarkdownAsync(CardDocumentInfo document, string markdown)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(document.AbsolutePath)!);
        await File.WriteAllTextAsync(document.AbsolutePath, markdown ?? string.Empty, Encoding.UTF8);
    }

    /// <summary>
    /// Expands a bare filename (e.g. <c>feature.md</c>) into the board’s spec documents directory.
    /// Paths that already include a directory are left as project-relative paths.
    /// </summary>
    public static string? NormalizeSpecPath(string? path, string? documentsDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var normalized = path.Trim().Replace('\\', '/').TrimStart('/');
        if (!normalized.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            return normalized;
        }

        if (!normalized.Contains('/'))
        {
            var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(documentsDirectory);
            return $"{directory}/{SanitizeFileName(Path.GetFileNameWithoutExtension(normalized))}.md";
        }

        return BackingDocumentConventions.IsVersionedMarkdownPath(normalized)
            ? BackingDocumentConventions.NormalizePath(normalized)
            : normalized;
    }

    public static string BuildInitialSpecMarkdown(string? title, string? summary, string? fallbackTitle = null)
    {
        var builder = new StringBuilder();
        var heading = string.IsNullOrWhiteSpace(title)
            ? (fallbackTitle ?? "Card")
            : title.Trim();
        builder.Append("# ").AppendLine(heading);
        builder.AppendLine();
        if (!string.IsNullOrWhiteSpace(summary))
        {
            builder.AppendLine(summary.Trim());
            builder.AppendLine();
        }

        return builder.ToString();
    }

    private static string ResolveProjectRelativePath(string projectRoot, string path)
    {
        return Path.IsPathRooted(path)
            ? path
            : Path.GetFullPath(Path.Combine(projectRoot, path.Replace('/', Path.DirectorySeparatorChar)));
    }

    private static string BuildInitialDocument(CardRecord card)
    {
        var builder = new StringBuilder();
        builder.Append("# ").AppendLine(string.IsNullOrWhiteSpace(card.Title) ? card.Id : card.Title);
        builder.AppendLine();
        if (!string.IsNullOrWhiteSpace(card.Summary))
        {
            builder.AppendLine(card.Summary.Trim());
            builder.AppendLine();
        }

        return builder.ToString();
    }

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var chars = value
            .Trim()
            .ToLowerInvariant()
            .Select(ch => invalid.Contains(ch) || char.IsWhiteSpace(ch) ? '-' : ch)
            .ToArray();

        var collapsed = Regex.Replace(new string(chars), "-{2,}", "-", RegexOptions.CultureInvariant)
            .Trim('-');
        return string.IsNullOrWhiteSpace(collapsed) ? "card" : collapsed;
    }
}

public sealed record CardDocumentInfo(
    string CardId,
    string Title,
    string RelativePath,
    string AbsolutePath,
    string? Anchor = null);
