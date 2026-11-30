using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class CardSpecPasteServiceTests
{
    [Fact]
    public void BuildMarkdownForRelativePath_uses_image_syntax_for_images()
    {
        var markdown = CardSpecPasteService.BuildMarkdownForRelativePath(
            "docs/dodalu/cards/00042/paste-20260826.png");
        Assert.Equal(
            "![paste-20260826](docs/dodalu/cards/00042/paste-20260826.png)",
            markdown);
    }

    [Fact]
    public void BuildMarkdownForRelativePath_uses_link_syntax_for_other_files()
    {
        var markdown = CardSpecPasteService.BuildMarkdownForRelativePath(
            "docs/dodalu/cards/00042/report.pdf");
        Assert.Equal(
            "[report](docs/dodalu/cards/00042/report.pdf)",
            markdown);
    }
}
