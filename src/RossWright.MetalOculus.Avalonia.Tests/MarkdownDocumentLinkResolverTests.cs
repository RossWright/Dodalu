using RossWright.MetalOculus.Avalonia;
using Xunit;

namespace RossWright.MetalOculus.Avalonia.Tests;

public sealed class MarkdownDocumentLinkResolverTests
{
    [Fact]
    public void ResolveCandidates_leading_slash_docs_path_includes_project_root_candidate()
    {
        var candidates = MarkdownDocumentLinkResolver.ResolveCandidates(
            "docs/dodalu/cards/sample-card.md",
            "/docs/notes/follow-up.md#section");

        Assert.Equal(2, candidates.Count);
        Assert.Equal("docs/dodalu/cards/docs/notes/follow-up.md", candidates[0].RelativePath);
        Assert.Equal("docs/notes/follow-up.md", candidates[1].RelativePath);
        Assert.Equal("section", candidates[1].Anchor);
    }

    [Fact]
    public void ResolveDocumentHref_prefers_current_document_relative_over_project_root()
    {
        var resolved = MarkdownDocumentLinkResolver.Resolve(
            "docs/spec-map.md",
            "architecture/overview.md");

        Assert.NotNull(resolved);
        Assert.Equal("docs/architecture/overview.md", resolved.Value.RelativePath);
    }

    [Fact]
    public void ResolveCandidates_includes_project_root_fallback()
    {
        var candidates = MarkdownDocumentLinkResolver.ResolveCandidates(
            "docs/spec-map.md",
            "/architecture/overview.md");

        Assert.Equal(
            ["docs/architecture/overview.md", "architecture/overview.md"],
            candidates.Select(candidate => candidate.RelativePath).ToArray());
    }

    [Fact]
    public void ResolveDocumentHref_resolves_docs_prefixed_paths_relative_to_current_document()
    {
        var resolved = MarkdownDocumentLinkResolver.Resolve(
            "docs/dodalu/cards/sample-card.md",
            "docs/notes/follow-up.md");

        Assert.NotNull(resolved);
        Assert.Equal("docs/dodalu/cards/docs/notes/follow-up.md", resolved.Value.RelativePath);
    }

    [Fact]
    public void ResolveDocumentHref_resolves_relative_links_from_current_document_directory()
    {
        var resolved = MarkdownDocumentLinkResolver.Resolve(
            "docs/dodalu/cards/sample-card.md",
            "linked.md#target");

        Assert.NotNull(resolved);
        Assert.Equal("docs/dodalu/cards/linked.md", resolved.Value.RelativePath);
        Assert.Equal("target", resolved.Value.Anchor);
    }

    [Theory]
    [InlineData("https://example.com/doc.md")]
    [InlineData("file:///c:/temp/doc.md")]
    [InlineData("../../../../outside.md")]
    public void ResolveDocumentHref_rejects_external_or_escaping_paths(string href)
    {
        var resolved = MarkdownDocumentLinkResolver.Resolve(
            "docs/dodalu/cards/sample-card.md",
            href);

        Assert.Null(resolved);
    }

    [Fact]
    public void ResolveDocumentHref_resolves_parent_relative_links_within_the_project()
    {
        var resolved = MarkdownDocumentLinkResolver.Resolve(
            "docs/dodalu/cards/sample-card.md",
            "../../DataModel.md");

        Assert.NotNull(resolved);
        Assert.Equal("docs/DataModel.md", resolved.Value.RelativePath);
    }

    [Fact]
    public void ResolveDocumentHref_resolves_same_folder_relative_links()
    {
        var resolved = MarkdownDocumentLinkResolver.Resolve(
            "docs/DataModel.md",
            "AgentGuidance.md");

        Assert.NotNull(resolved);
        Assert.Equal("docs/AgentGuidance.md", resolved.Value.RelativePath);
    }
}
