using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class BoardTextSearchTests
{
    [Fact]
    public void MatchesCardText_finds_title_and_summary_case_insensitively()
    {
        var card = new CardRecord
        {
            Id = "00001",
            Title = "Ship Search Filter",
            Summary = "Match **Markdown** in the summary body."
        };

        Assert.True(BoardTextSearch.MatchesCardText(card, "search"));
        Assert.True(BoardTextSearch.MatchesCardText(card, "MARKDOWN"));
        Assert.False(BoardTextSearch.MatchesCardText(card, "absent"));
    }

    [Fact]
    public void CardMatches_uses_doc_ids_only_when_include_docs_is_on()
    {
        var card = new CardRecord { Id = "00008", Title = "Other", Summary = "" };
        var docs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "00008" };

        Assert.False(BoardTextSearch.CardMatches(card, "needle", includeDocs: false, docs));
        Assert.True(BoardTextSearch.CardMatches(card, "needle", includeDocs: true, docs));
        Assert.False(BoardTextSearch.CardMatches(card, "needle", includeDocs: true, new HashSet<string>()));
    }

    [Fact]
    public void MatchesDocument_is_case_insensitive()
    {
        Assert.True(BoardTextSearch.MatchesDocument("# Spec\nAccept the SEARCH term.", "search"));
        Assert.False(BoardTextSearch.MatchesDocument("# Spec\nNothing here.", "search"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_query_matches_everything(string? query)
    {
        var card = new CardRecord { Id = "00001", Title = "Any", Summary = "Thing" };
        Assert.True(BoardTextSearch.MatchesCardText(card, query));
        Assert.True(BoardTextSearch.CardMatches(card, query, includeDocs: true, null));
    }
}
