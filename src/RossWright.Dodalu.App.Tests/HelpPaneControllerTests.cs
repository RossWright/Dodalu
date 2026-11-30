using Avalonia.Headless;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class HelpPaneControllerTests
{
    private static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.StartNew(typeof(TestApp));

    [Fact]
    public Task OpenIndex_shows_preview_only_help_root() =>
        Session.Dispatch(async () =>
        {
            var controller = new HelpPaneController(new HelpDocumentService());

            var content = controller.OpenIndex();

            Assert.Equal("index.md", content.Document.RelativePath);
            Assert.False(content.View.IsEditable);
            Assert.False(controller.CanNavigateBack);
        }, CancellationToken.None);

    [Fact]
    public Task Navigate_and_back_keep_history_inside_help_pack() =>
        Session.Dispatch(async () =>
        {
            var controller = new HelpPaneController(new HelpDocumentService());
            controller.OpenIndex();

            var cards = controller.Navigate("cards.md");
            Assert.NotNull(cards);
            Assert.Equal("cards.md", cards!.Document.RelativePath);
            Assert.True(controller.CanNavigateBack);

            var back = controller.NavigateBack();
            Assert.NotNull(back);
            Assert.Equal("index.md", back!.Document.RelativePath);
            Assert.False(controller.CanNavigateBack);
        }, CancellationToken.None);

    [Fact]
    public Task Navigate_rejects_unknown_or_escaping_hrefs() =>
        Session.Dispatch(async () =>
        {
            var controller = new HelpPaneController(new HelpDocumentService());
            controller.OpenIndex();

            Assert.Null(controller.Navigate("../README.md"));
            Assert.Null(controller.Navigate("missing.md"));
            Assert.Equal("index.md", controller.CurrentDocument?.RelativePath);
        }, CancellationToken.None);

    [Fact]
    public Task OpenPage_opens_topic_as_fresh_entry() =>
        Session.Dispatch(async () =>
        {
            var controller = new HelpPaneController(new HelpDocumentService());
            controller.OpenIndex();
            controller.Navigate("cards.md");

            var boards = controller.OpenPage(HelpDocumentService.BoardsPage);

            Assert.Equal("boards.md", boards.Document.RelativePath);
            Assert.False(controller.CanNavigateBack);
        }, CancellationToken.None);

    [Fact]
    public Task OpenPage_falls_back_to_index_for_unknown_pages() =>
        Session.Dispatch(async () =>
        {
            var controller = new HelpPaneController(new HelpDocumentService());

            var content = controller.OpenPage("missing.md");

            Assert.Equal("index.md", content.Document.RelativePath);
        }, CancellationToken.None);
}
