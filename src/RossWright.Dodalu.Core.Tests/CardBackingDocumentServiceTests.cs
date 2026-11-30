using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class CardBackingDocumentServiceTests
{
    [Fact]
    public async Task EnsureAndReadAsync_creates_plain_markdown_with_title_and_summary()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await SaveCardAsync(store, projectRoot, summary: "Short summary for the card.");
            var service = new CardBackingDocumentService(store);

            var result = await service.EnsureAndReadAsync(projectRoot, "sample-card");

            Assert.Equal("docs/dodalu/cards/sample-card.md", result.Path);
            Assert.Contains("# Sample card", result.Markdown);
            Assert.Contains("Short summary for the card.", result.Markdown);
            Assert.False(string.IsNullOrWhiteSpace(result.Revision));

            var state = await store.LoadStateAsync(projectRoot);
            Assert.Equal("docs/dodalu/cards/sample-card.md", state.Cards.Single().BackingDoc);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task EnsureAndReadAsync_preserves_existing_markdown()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await SaveCardAsync(store, projectRoot);
            await WriteProjectFileAsync(
                projectRoot,
                "docs/dodalu/cards/sample-card.md",
                """
                # Sample card

                Keep existing notes.
                """);
            var service = new CardBackingDocumentService(store);

            var result = await service.EnsureAndReadAsync(projectRoot, "sample-card");

            Assert.Contains("Keep existing notes.", result.Markdown);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    private static async Task SaveCardAsync(
        DodaluBoardStore store,
        string projectRoot,
        string? summary = null)
    {
        await store.SaveStateAsync(projectRoot, new DodaluState
        {
            Stages = DodaluState.CreateDefault().Stages,
            Cards =
            [
                new CardRecord
                {
                    Id = "sample-card",
                    Title = "Sample card",
                    Stage = "to-do",
                    Index = 10,
                    Summary = summary
                }
            ]
        });
    }

    private static async Task WriteProjectFileAsync(string projectRoot, string relativePath, string content)
    {
        var path = Path.Combine(projectRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content);
    }

    private static string CreateTempProjectRoot()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-backing-doc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        Directory.CreateDirectory(Path.Combine(projectRoot, ".dodalu"));
        return projectRoot;
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        if (Directory.Exists(projectRoot))
        {
            Directory.Delete(projectRoot, recursive: true);
        }
    }
}
