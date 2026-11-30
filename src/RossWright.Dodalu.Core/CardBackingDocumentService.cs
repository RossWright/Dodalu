using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

public sealed class CardBackingDocumentService
{
    private readonly DodaluBoardStore _store;

    public CardBackingDocumentService(DodaluBoardStore store)
    {
        _store = store;
    }

    public async Task<BackingDocumentReadResult> EnsureAndReadAsync(
        string projectRoot,
        string cardId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);

        var state = await _store.LoadStateAsync(projectRoot, cancellationToken);
        var card = DodaluBoardRules.FindCard(state, cardId);
        var relativePath = SelectBackingDocumentPath(card, state.SpecDocumentsDirectory);
        var absolutePath = ResolveProjectRelativePath(projectRoot, relativePath);
        var markdown = await LoadOrCreateMarkdownAsync(card, absolutePath, cancellationToken);
        await SaveCardDocumentMetadataAsync(projectRoot, state, card, relativePath, cancellationToken);

        return new BackingDocumentReadResult(
            CardId: card.Id,
            Path: relativePath,
            AbsolutePath: absolutePath,
            Markdown: markdown,
            Revision: ComputeRevision(markdown));
    }

    private static string SelectBackingDocumentPath(CardRecord card, string? documentsDirectory)
    {
        if (BackingDocumentConventions.IsVersionedMarkdownPath(card.BackingDoc))
        {
            return BackingDocumentConventions.NormalizePath(card.BackingDoc!);
        }

        var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(documentsDirectory);
        return $"{directory}/{SanitizeFileName(card.Id)}.md";
    }

    private static async Task<string> LoadOrCreateMarkdownAsync(
        CardRecord card,
        string absolutePath,
        CancellationToken cancellationToken)
    {
        if (File.Exists(absolutePath))
        {
            return await File.ReadAllTextAsync(absolutePath, Encoding.UTF8, cancellationToken);
        }

        var markdown = BuildInitialDocument(card);
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
        await File.WriteAllTextAsync(absolutePath, markdown, Encoding.UTF8, cancellationToken);
        return markdown;
    }

    private async Task SaveCardDocumentMetadataAsync(
        string projectRoot,
        DodaluState state,
        CardRecord card,
        string relativePath,
        CancellationToken cancellationToken)
    {
        if (string.Equals(card.BackingDoc, relativePath, StringComparison.Ordinal))
        {
            return;
        }

        card.BackingDoc = relativePath;
        await _store.SaveStateAsync(projectRoot, state, cancellationToken);
    }

    internal static string BuildInitialDocument(CardRecord card)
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

    private static string ResolveProjectRelativePath(string projectRoot, string relativePath)
    {
        return Path.GetFullPath(Path.Combine(
            projectRoot,
            relativePath.Replace('/', Path.DirectorySeparatorChar)));
    }

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Select(ch => invalid.Contains(ch) ? '-' : ch).ToArray());
        cleaned = Regex.Replace(cleaned, @"-+", "-").Trim('-');
        return string.IsNullOrWhiteSpace(cleaned) ? "card" : cleaned;
    }

    private static string ComputeRevision(string markdown)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(markdown));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

public sealed record BackingDocumentReadResult(
    string CardId,
    string Path,
    string AbsolutePath,
    string Markdown,
    string Revision);
