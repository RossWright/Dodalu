using Avalonia.Headless;
using RossWright.Dodalu.Core.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class CardDocumentPaneControllerTests
{
    private static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.StartNew(typeof(TestApp));

    [Fact]
    public void NormalizeRelativeProjectPath_strips_anchor_and_normalizes_separators()
    {
        var normalized = CardDocumentPaneController.NormalizeRelativeProjectPath(
            @"docs\dodalu\cards\example.md#section");

        Assert.Equal("docs/dodalu/cards/example.md", normalized);
    }

    [Theory]
    [InlineData("https://example.com/doc.md")]
    [InlineData("file:///c:/temp/doc.md")]
    [InlineData("../../../../outside.md")]
    public void ResolveDocumentHref_rejects_external_or_escaping_paths(string href)
    {
        var current = new CardDocumentInfo(
            CardId: "test",
            Title: "Test",
            RelativePath: "docs/dodalu/cards/test.md",
            AbsolutePath: @"C:\project\docs\dodalu\cards\test.md");

        var resolved = CardDocumentPaneController.ResolveDocumentHref(current, href);

        Assert.Null(resolved);
    }

    [Fact]
    public void ResolveDocumentHref_resolves_relative_links_from_current_document_directory()
    {
        var current = new CardDocumentInfo(
            CardId: "test",
            Title: "Test",
            RelativePath: "docs/dodalu/cards/test.md",
            AbsolutePath: @"C:\project\docs\dodalu\cards\test.md");

        var resolved = CardDocumentPaneController.ResolveDocumentHref(current, "linked.md#target");

        Assert.NotNull(resolved);
        Assert.Equal("docs/dodalu/cards/linked.md", resolved.Value.RelativePath);
        Assert.Equal("target", resolved.Value.Anchor);
    }

    [Fact]
    public void ResolveDocumentHref_resolves_parent_relative_links_within_the_project()
    {
        var current = new CardDocumentInfo(
            CardId: "test",
            Title: "Test",
            RelativePath: "docs/dodalu/cards/test.md",
            AbsolutePath: @"C:\project\docs\dodalu\cards\test.md");

        var resolved = CardDocumentPaneController.ResolveDocumentHref(current, "../../DataModel.md");

        Assert.NotNull(resolved);
        Assert.Equal("docs/DataModel.md", resolved.Value.RelativePath);
    }

    [Fact]
    public void ResolveDocumentHref_resolves_dot_slash_links_from_current_document_directory()
    {
        var current = new CardDocumentInfo(
            CardId: "test",
            Title: "Test",
            RelativePath: "docs/DataModel.md",
            AbsolutePath: @"C:\project\docs\DataModel.md");

        var resolved = CardDocumentPaneController.ResolveDocumentHref(current, "./AgentGuidance.md");

        Assert.NotNull(resolved);
        Assert.Equal("docs/AgentGuidance.md", resolved.Value.RelativePath);
    }

    [Fact]
    public Task NavigateCommandAsync_resolves_architecture_link_relative_to_docs_document() =>
        Session.Dispatch(async () =>
        {
            var projectRoot = CreateTempProjectRoot();
            CardDocumentPaneController? controller = null;
            try
            {
                var store = new DodaluProjectService();
                await store.InitializeAsync(projectRoot);
                var docs = Path.Combine(projectRoot, "docs");
                var architecture = Path.Combine(docs, "architecture");
                Directory.CreateDirectory(architecture);
                await File.WriteAllTextAsync(Path.Combine(docs, "spec-map.md"), "# Spec Map\n");
                await File.WriteAllTextAsync(
                    Path.Combine(architecture, "overview.md"),
                    "# Architecture Overview\n");

                var state = await store.LoadStateAsync(projectRoot);
                state.Cards.Add(new CardRecord
                {
                    Id = "spec-map",
                    Title = "Spec Map",
                    Stage = "to-do",
                    Index = 10,
                    BackingDoc = "docs/spec-map.md"
                });
                await store.SaveStateAsync(projectRoot, state);

                controller = new CardDocumentPaneController(new CardDocumentService(store), work => _ = Task.Run(work));
                await controller.OpenCardAsync(projectRoot, state.Cards[0]);

                var result = await controller.NavigateCommandAsync(
                    projectRoot,
                    "architecture/overview.md");

                Assert.Equal(CardDocumentCommandOutcome.Shown, result.Outcome);
                Assert.NotNull(result.Content);
                Assert.Equal("docs/architecture/overview.md", result.Content.Document.RelativePath);
            }
            finally
            {
                controller?.Dispose();
                DeleteTempProjectRoot(projectRoot);
            }
        }, CancellationToken.None);

    [Fact]
    public Task NavigateCommandAsync_resolves_leading_slash_href_relative_to_current_document_when_present() =>
        Session.Dispatch(async () =>
        {
            var projectRoot = CreateTempProjectRoot();
            CardDocumentPaneController? controller = null;
            try
            {
                var store = new DodaluProjectService();
                await store.InitializeAsync(projectRoot);
                var docs = Path.Combine(projectRoot, "docs");
                var architecture = Path.Combine(docs, "architecture");
                Directory.CreateDirectory(architecture);
                await File.WriteAllTextAsync(Path.Combine(docs, "spec-map.md"), "# Spec Map\n");
                await File.WriteAllTextAsync(
                    Path.Combine(architecture, "overview.md"),
                    "# Architecture Overview\n");

                var state = await store.LoadStateAsync(projectRoot);
                state.Cards.Add(new CardRecord
                {
                    Id = "spec-map",
                    Title = "Spec Map",
                    Stage = "to-do",
                    Index = 10,
                    BackingDoc = "docs/spec-map.md"
                });
                await store.SaveStateAsync(projectRoot, state);

                controller = new CardDocumentPaneController(new CardDocumentService(store), work => _ = Task.Run(work));
                await controller.OpenCardAsync(projectRoot, state.Cards[0]);

                // URI parsing sometimes injects a leading '/'.
                var result = await controller.NavigateCommandAsync(
                    projectRoot,
                    "/architecture/overview.md");

                Assert.Equal(CardDocumentCommandOutcome.Shown, result.Outcome);
                Assert.NotNull(result.Content);
                Assert.Equal("docs/architecture/overview.md", result.Content.Document.RelativePath);
            }
            finally
            {
                controller?.Dispose();
                DeleteTempProjectRoot(projectRoot);
            }
        }, CancellationToken.None);

    [Fact]
    public void ResolveDocumentHref_prefers_current_document_relative_for_leading_slash_hrefs()
    {
        var current = new CardDocumentInfo(
            CardId: "test",
            Title: "Test",
            RelativePath: "docs/dodalu/cards/test.md",
            AbsolutePath: @"C:\project\docs\dodalu\cards\test.md");

        var resolved = CardDocumentPaneController.ResolveDocumentHref(
            current,
            "/docs/notes/follow-up.md#section");

        Assert.NotNull(resolved);
        Assert.Equal("docs/dodalu/cards/docs/notes/follow-up.md", resolved.Value.RelativePath);
        Assert.Equal("section", resolved.Value.Anchor);
    }

    [Fact]
    public Task ReloadCurrentDocumentAsync_updates_existing_viewer_markdown() =>
        Session.Dispatch(async () =>
        {
            var projectRoot = CreateTempProjectRoot();
            CardDocumentPaneController? controller = null;
            try
            {
                (controller, var documentPath) = await OpenTempDocumentAsync(projectRoot);

                await File.WriteAllTextAsync(documentPath, "# Test\n\n## Notes\n\nUpdated content.\n");
                var reloaded = await controller.ReloadCurrentDocumentAsync();

                Assert.True(reloaded);
                Assert.Contains("Updated content.", controller.CurrentView?.Markdown);
            }
            finally
            {
                controller?.Dispose();
                DeleteTempProjectRoot(projectRoot);
            }
        }, CancellationToken.None);

    [Fact]
    public Task OpenCardAsync_refreshes_viewer_when_document_file_changes() =>
        Session.Dispatch(async () =>
        {
            var projectRoot = CreateTempProjectRoot();
            CardDocumentPaneController? controller = null;
            try
            {
                (controller, var documentPath) = await OpenTempDocumentAsync(projectRoot);
                var reloaded = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                controller.DocumentReloaded += (_, args) => reloaded.TrySetResult(args.Markdown);

                await File.WriteAllTextAsync(documentPath, "# Test\n\n## Notes\n\nChanged by another writer.\n");

                var markdown = await reloaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.Contains("Changed by another writer.", markdown);
                Assert.Contains("Changed by another writer.", controller.CurrentView?.Markdown);
            }
            finally
            {
                controller?.Dispose();
                DeleteTempProjectRoot(projectRoot);
            }
        }, CancellationToken.None);

    [Fact]
    public Task NavigateCommandAsync_returns_failed_result_for_missing_document() =>
        Session.Dispatch(async () =>
        {
            var projectRoot = CreateTempProjectRoot();
            CardDocumentPaneController? controller = null;
            try
            {
                (controller, _) = await OpenTempDocumentAsync(projectRoot);

                var result = await controller.NavigateCommandAsync(projectRoot, "missing.md");

                Assert.Equal(CardDocumentCommandOutcome.Failed, result.Outcome);
                Assert.Equal("Document not found", result.FailureTitle);
                Assert.Equal("Dodalu could not find docs/dodalu/cards/missing.md.", result.FailureMessage);
                Assert.Null(result.Content);
            }
            finally
            {
                controller?.Dispose();
                DeleteTempProjectRoot(projectRoot);
            }
        }, CancellationToken.None);

    [Fact]
    public Task OpenProjectDocumentCommandAsync_opens_project_root_document_without_current_document() =>
        Session.Dispatch(async () =>
        {
            var projectRoot = CreateTempProjectRoot();
            CardDocumentPaneController? controller = null;
            try
            {
                var store = new DodaluProjectService();
                await store.InitializeAsync(projectRoot);
                var documentDirectory = Path.Combine(projectRoot, "docs", "dodalu", "cards");
                Directory.CreateDirectory(documentDirectory);
                await File.WriteAllTextAsync(
                    Path.Combine(documentDirectory, "linked.md"),
                    "# Linked\n\nSection target.\n");
                var state = await store.LoadStateAsync(projectRoot);
                controller = new CardDocumentPaneController(new CardDocumentService(store), work => _ = Task.Run(work));

                var result = await controller.OpenProjectDocumentCommandAsync(
                    projectRoot,
                    state,
                    "docs/dodalu/cards/linked.md#section-target");

                Assert.Equal(CardDocumentCommandOutcome.Shown, result.Outcome);
                Assert.NotNull(result.Content);
                Assert.Equal("docs/dodalu/cards/linked.md", result.Content.Document.RelativePath);
                Assert.Equal("section-target", result.Content.Document.Anchor);
                Assert.Contains("Section target.", result.Content.View.Markdown);
            }
            finally
            {
                controller?.Dispose();
                DeleteTempProjectRoot(projectRoot);
            }
        }, CancellationToken.None);

    [Fact]
    public Task NavigateBackCommandAsync_returns_no_change_without_history() =>
        Session.Dispatch(async () =>
        {
            var projectRoot = CreateTempProjectRoot();
            CardDocumentPaneController? controller = null;
            try
            {
                (controller, _) = await OpenTempDocumentAsync(projectRoot);

                var result = await controller.NavigateBackCommandAsync();

                Assert.Equal(CardDocumentCommandOutcome.NoChange, result.Outcome);
                Assert.Null(result.Content);
            }
            finally
            {
                controller?.Dispose();
                DeleteTempProjectRoot(projectRoot);
            }
        }, CancellationToken.None);

    private static async Task<(CardDocumentPaneController Controller, string DocumentPath)> OpenTempDocumentAsync(string projectRoot)
    {
        var store = new DodaluProjectService();
        await store.InitializeAsync(projectRoot);
        var documentDirectory = Path.Combine(projectRoot, "docs", "dodalu", "cards");
        Directory.CreateDirectory(documentDirectory);
        var documentPath = Path.Combine(documentDirectory, "test.md");
        await File.WriteAllTextAsync(documentPath, "# Test\n\n## Notes\n\nInitial content.\n");

        var state = await store.LoadStateAsync(projectRoot);
        state.Cards.Add(new CardRecord
        {
            Id = "test",
            Title = "Test",
            Stage = "to-do",
            Index = 10,
            BackingDoc = "docs/dodalu/cards/test.md"
        });
        await store.SaveStateAsync(projectRoot, state);

        var controller = new CardDocumentPaneController(new CardDocumentService(store), work => _ = Task.Run(work));
        await controller.OpenCardAsync(projectRoot, state.Cards[0]);
        return (controller, documentPath);
    }

    private static string CreateTempProjectRoot()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-card-doc-pane-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        return projectRoot;
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        TempDodaluProject.Delete(projectRoot);
    }
}
