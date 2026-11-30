using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Services;

/// <summary>Board-level text search matching for title, summary, and optional docs.</summary>
public static class BoardTextSearch
{
    public static string NormalizeQuery(string? query) => (query ?? string.Empty).Trim();

    public static bool HasQuery(string? query) => !string.IsNullOrWhiteSpace(NormalizeQuery(query));

    public static bool MatchesCardText(CardRecord card, string? query)
    {
        var needle = NormalizeQuery(query);
        if (needle.Length == 0)
        {
            return true;
        }

        return Contains(card.Title, needle) || Contains(card.Summary, needle);
    }

    public static bool MatchesDocument(string? markdown, string? query)
    {
        var needle = NormalizeQuery(query);
        return needle.Length == 0 || Contains(markdown, needle);
    }

    public static bool CardMatches(
        CardRecord card,
        string? query,
        bool includeDocs,
        IReadOnlySet<string>? docMatchCardIds)
    {
        var needle = NormalizeQuery(query);
        if (needle.Length == 0)
        {
            return true;
        }

        if (MatchesCardText(card, needle))
        {
            return true;
        }

        return includeDocs
            && docMatchCardIds is not null
            && docMatchCardIds.Contains(card.Id);
    }

    private static bool Contains(string? haystack, string needle) =>
        !string.IsNullOrEmpty(haystack)
        && haystack.Contains(needle, StringComparison.OrdinalIgnoreCase);
}
