using RossWright.Dodalu.Core.Models;
using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class CardDocumentServiceTests
{
    [Fact]
    public async Task EnsureDocument_requires_backing_doc_path()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluProjectService();
            await store.InitializeAsync(projectRoot);
            var state = await store.LoadStateAsync(projectRoot);
            state.Cards.Add(new CardRecord
            {
                Id = "onboarding-checklist",
                Title = "Onboarding checklist",
                Stage = "to-do",
                Index = 10,
                Summary = "Capture the steps a new contributor needs."
            });
            await store.SaveStateAsync(projectRoot, state);

            var service = new CardDocumentService(store);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.EnsureDocumentAsync(projectRoot, state.Cards[0]));
            Assert.Contains("no Spec path", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(Path.Combine(projectRoot, "docs", "dodalu", "cards", "onboarding-checklist.md")));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task EnsureDocument_creates_plain_markdown_when_path_is_set()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluProjectService();
            await store.InitializeAsync(projectRoot);
            var state = await store.LoadStateAsync(projectRoot);
            state.Cards.Add(new CardRecord
            {
                Id = "onboarding-checklist",
                Title = "Onboarding checklist",
                Stage = "to-do",
                Index = 10,
                Summary = "Capture the steps a new contributor needs.",
                BackingDoc = "docs/dodalu/cards/onboarding-checklist.md"
            });
            await store.SaveStateAsync(projectRoot, state);

            var service = new CardDocumentService(store);
            var document = await service.EnsureDocumentAsync(projectRoot, state.Cards[0]);
            var markdown = await service.ReadMarkdownAsync(document);
            var updated = await store.LoadStateAsync(projectRoot);

            Assert.Equal("docs/dodalu/cards/onboarding-checklist.md", document.RelativePath);
            Assert.Equal("docs/dodalu/cards/onboarding-checklist.md", updated.Cards[0].BackingDoc);
            Assert.Contains("# Onboarding checklist", markdown);
            Assert.Contains("Capture the steps a new contributor needs.", markdown);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public void NormalizeSpecPath_expands_bare_filename()
    {
        Assert.Equal("docs/dodalu/cards/feature.md", CardDocumentService.NormalizeSpecPath("feature.md"));
        Assert.Equal("docs/notes/custom.md", CardDocumentService.NormalizeSpecPath("docs/notes/custom.md"));
        Assert.Equal("specs/feature.md", CardDocumentService.NormalizeSpecPath("feature.md", "specs"));
        Assert.Null(CardDocumentService.NormalizeSpecPath("  "));
    }

    [Fact]
    public async Task EnsureDocument_preserves_existing_content()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluProjectService();
            await store.InitializeAsync(projectRoot);
            var documentDirectory = Path.Combine(projectRoot, "docs", "dodalu", "cards");
            Directory.CreateDirectory(documentDirectory);
            var notePath = Path.Combine(documentDirectory, "existing.md");
            await File.WriteAllTextAsync(notePath, "# Existing\n\nKeep this text.\n");

            var state = await store.LoadStateAsync(projectRoot);
            state.Cards.Add(new CardRecord
            {
                Id = "existing",
                Title = "Existing",
                Stage = "to-do",
                Index = 10,
                BackingDoc = "docs/dodalu/cards/existing.md"
            });
            await store.SaveStateAsync(projectRoot, state);

            var service = new CardDocumentService(store);
            var document = await service.EnsureDocumentAsync(projectRoot, state.Cards[0]);
            var markdown = await service.ReadMarkdownAsync(document);

            Assert.Contains("Keep this text.", markdown);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task EnsureDocument_uses_existing_backing_doc_as_canonical_document()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluProjectService();
            await store.InitializeAsync(projectRoot);
            var documentDirectory = Path.Combine(projectRoot, "docs", "dodalu", "cards");
            Directory.CreateDirectory(documentDirectory);
            var documentPath = Path.Combine(documentDirectory, "existing-durable.md");
            await File.WriteAllTextAsync(documentPath, "# Existing Durable\n\nExisting durable text.\n");

            var state = await store.LoadStateAsync(projectRoot);
            state.Cards.Add(new CardRecord
            {
                Id = "existing-durable",
                Title = "Existing durable",
                Stage = "to-do",
                Index = 10,
                BackingDoc = "docs/dodalu/cards/existing-durable.md"
            });
            await store.SaveStateAsync(projectRoot, state);

            var service = new CardDocumentService(store);
            var document = await service.EnsureDocumentAsync(projectRoot, state.Cards[0]);
            var updated = await store.LoadStateAsync(projectRoot);

            Assert.Equal("docs/dodalu/cards/existing-durable.md", document.RelativePath);
            Assert.Equal("docs/dodalu/cards/existing-durable.md", updated.Cards[0].BackingDoc);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    private static string CreateTempProjectRoot()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-card-doc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        return projectRoot;
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        TempDodaluProject.Delete(projectRoot);
    }
}
