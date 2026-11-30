using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class HelpDocumentServiceTests
{
    [Fact]
    public void Index_loads_shipped_markdown()
    {
        var service = new HelpDocumentService();

        var index = service.Index;

        Assert.Equal("index.md", index.RelativePath);
        Assert.Equal("Help", index.Title);
        Assert.Contains("Dodalu", index.Markdown, StringComparison.Ordinal);
        Assert.Contains("boards.md", index.Markdown, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("boards.md", "boards.md")]
    [InlineData("./Cards", "cards.md")]
    [InlineData("AGENTS-MCP.md", "agents-mcp.md")]
    [InlineData("shortcuts.md#zoom", "shortcuts.md")]
    [InlineData("columns.md", "stages.md")]
    public void NormalizePageName_accepts_help_pack_relative_links(string href, string expected)
    {
        Assert.Equal(expected, HelpDocumentService.NormalizePageName(href));
    }

    [Theory]
    [InlineData("../secrets.md")]
    [InlineData("sub/folder.md")]
    [InlineData("C:\\Windows\\file.md")]
    [InlineData("")]
    [InlineData(null)]
    public void NormalizePageName_rejects_escaping_or_nested_paths(string? href)
    {
        Assert.Null(HelpDocumentService.NormalizePageName(href));
    }

    [Fact]
    public void TryLoad_resolves_each_index_topic()
    {
        var service = new HelpDocumentService();
        var index = service.Index;
        var links = new[]
        {
            "workflows.md",
            "boards.md",
            "board.md",
            "cards.md",
            "buckets.md",
            "stages.md",
            "specs.md",
            "tags.md",
            "appearance.md",
            "agents-mcp.md",
            "settings.md",
            "shortcuts.md"
        };

        foreach (var link in links)
        {
            Assert.True(service.TryLoad(link, out var page), $"missing help page: {link}");
            Assert.False(string.IsNullOrWhiteSpace(page.Markdown));
            Assert.Contains(link, index.Markdown, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TryLoad_rejects_unknown_pages()
    {
        var service = new HelpDocumentService();

        Assert.False(service.TryLoad("not-a-real-page.md", out _));
    }

    [Fact]
    public void NormalizeAnchor_reads_fragment()
    {
        Assert.Equal("zoom", HelpDocumentService.NormalizeAnchor("shortcuts.md#zoom"));
        Assert.Null(HelpDocumentService.NormalizeAnchor("shortcuts.md"));
    }
}
