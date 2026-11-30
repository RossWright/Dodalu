using Avalonia.Controls;
using Avalonia.Headless;
using AvaloniaEdit;
using RossWright.MetalOculus.Avalonia;
using Xunit;

namespace RossWright.MetalOculus.Avalonia.Tests;

public sealed class MetalOculusMarkdownDocumentHostTests
{
    private static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.StartNew(typeof(TestApp));

    [Fact]
    public Task SetMarkdown_clears_dirty_and_exposes_markdown() =>
        Session.Dispatch(() =>
        {
            var host = new MetalOculusMarkdownDocumentHost();

            host.SetMarkdown("# Card\n\nNotes");

            Assert.Equal("# Card\n\nNotes", host.Markdown);
            Assert.False(host.IsDirty);
            Assert.False(host.IsEditing);
        }, CancellationToken.None);

    [Fact]
    public Task SetEditing_true_switches_to_split_layout() =>
        Session.Dispatch(() =>
        {
            var host = new MetalOculusMarkdownDocumentHost("# Title\n\nBody");

            host.SetEditing(true);

            Assert.True(host.IsEditing);
            var split = GetSplit(host);
            Assert.Equal(2, split.ColumnDefinitions.Count);
            Assert.NotNull(FindDescendant<TextEditor>(host));
            Assert.True(FindEditorChrome(host).IsVisible);
            Assert.Equal(0, Grid.GetColumn(FindEditorChrome(host)));
            Assert.Equal(1, Grid.GetColumn(FindPreviewHost(host)));
        }, CancellationToken.None);

    [Fact]
    public Task SetEditing_false_collapses_to_preview_only() =>
        Session.Dispatch(() =>
        {
            var host = new MetalOculusMarkdownDocumentHost("# Title\n\nBody");
            host.SetEditing(true);

            host.SetEditing(false);

            Assert.False(host.IsEditing);
            var split = GetSplit(host);
            Assert.Single(split.ColumnDefinitions);
            Assert.False(FindEditorChrome(host).IsVisible);
            Assert.Equal(0, Grid.GetColumn(FindPreviewHost(host)));
        }, CancellationToken.None);

    [Fact]
    public Task Editor_text_change_marks_dirty_and_flush_raises_save() =>
        Session.Dispatch(() =>
        {
            var host = new MetalOculusMarkdownDocumentHost("# Original");
            host.SetEditing(true);
            var editor = Assert.IsType<TextEditor>(FindDescendant<TextEditor>(host));
            string? saved = null;
            host.SaveRequested += (_, args) =>
            {
                saved = args.Markdown;
                args.SaveTask = Task.CompletedTask;
            };

            editor.Document.Text = "# Changed\n\nEdited body";

            Assert.True(host.IsDirty);
            Assert.Equal("# Changed\n\nEdited body", host.Markdown);

            host.MarkSaved();
            Assert.False(host.IsDirty);

            editor.Document.Text = "# Changed again";
            Assert.True(host.IsDirty);

            var flush = host.FlushSaveAsync();
            Assert.True(flush.IsCompletedSuccessfully);
            Assert.Equal("# Changed again", saved);
        }, CancellationToken.None);

    [Fact]
    public Task FlushSaveAsync_is_noop_when_not_dirty() =>
        Session.Dispatch(() =>
        {
            var host = new MetalOculusMarkdownDocumentHost("# Clean");
            var saves = 0;
            host.SaveRequested += (_, _) => saves++;

            var flush = host.FlushSaveAsync();

            Assert.True(flush.IsCompletedSuccessfully);
            Assert.Equal(0, saves);
        }, CancellationToken.None);

    [Fact]
    public Task SetEditing_toggle_round_trips() =>
        Session.Dispatch(() =>
        {
            var host = new MetalOculusMarkdownDocumentHost("# Title");

            host.SetEditing(true);
            Assert.True(host.IsEditing);

            host.SetEditing(false);
            Assert.False(host.IsEditing);
        }, CancellationToken.None);

    [Fact]
    public Task TryUpdatePreviewMarkdown_updates_markdown() =>
        Session.Dispatch(() =>
        {
            var host = new MetalOculusMarkdownDocumentHost("# Original");

            host.TryUpdatePreviewMarkdown("# Updated\n\nParagraph");

            Assert.Equal("# Updated\n\nParagraph", host.Markdown);
        }, CancellationToken.None);

    [Fact]
    public Task ScrollSourceLineIntoView_stores_pending_align() =>
        Session.Dispatch(() =>
        {
            var host = new MetalOculusMarkdownDocumentHost("# Title");

            host.ScrollSourceLineIntoView(0, -12);
            Assert.Equal(1, host.PendingAlignLine);
            Assert.Equal(0, host.PendingAlignOffsetY);

            host.ScrollSourceLineIntoView(4, 120.5);
            Assert.Equal(4, host.PendingAlignLine);
            Assert.Equal(120.5, host.PendingAlignOffsetY);

            host.ScrollSourceLineIntoView(2, double.NaN);
            Assert.Equal(2, host.PendingAlignLine);
            Assert.Equal(0, host.PendingAlignOffsetY);
        }, CancellationToken.None);

    [Fact]
    public void FindHeadingAnchorForSourceLine_returns_nearest_heading_at_or_before_line()
    {
        var markdown =
            """
            # Title

            First paragraph.

            ## Section

            Second paragraph.
            """;

        Assert.Equal("title", MetalOculusMarkdownDocumentHost.FindHeadingAnchorForSourceLine(markdown, 1));
        Assert.Equal("title", MetalOculusMarkdownDocumentHost.FindHeadingAnchorForSourceLine(markdown, 3));
        Assert.Equal("section", MetalOculusMarkdownDocumentHost.FindHeadingAnchorForSourceLine(markdown, 5));
        Assert.Equal("section", MetalOculusMarkdownDocumentHost.FindHeadingAnchorForSourceLine(markdown, 7));
        Assert.Null(MetalOculusMarkdownDocumentHost.FindHeadingAnchorForSourceLine(markdown, 0));
    }

    [Fact]
    public void LinkifyProjectDocumentReferences_emits_plain_markdown_links()
    {
        var markdown = "Source: `docs/notes/follow-up.md#section`";

        var linked = MetalOculusMarkdownDocumentHost.LinkifyProjectDocumentReferences(markdown);

        Assert.Equal(
            "Source: [`docs/notes/follow-up.md#section`](docs/notes/follow-up.md#section)",
            linked);
    }

    private static Grid GetSplit(MetalOculusMarkdownDocumentHost host)
    {
        var root = Assert.IsType<Grid>(host.Content);
        return Assert.IsType<Grid>(root.Children[0]);
    }

    private static Border FindEditorChrome(MetalOculusMarkdownDocumentHost host)
    {
        var split = GetSplit(host);
        return Assert.IsType<Border>(split.Children[0]);
    }

    private static Control FindPreviewHost(MetalOculusMarkdownDocumentHost host)
    {
        var split = GetSplit(host);
        return Assert.IsAssignableFrom<Control>(split.Children[1]);
    }

    private static T? FindDescendant<T>(Control root)
        where T : Control
    {
        if (root is T match)
        {
            return match;
        }

        switch (root)
        {
            case Panel panel:
                foreach (var child in panel.Children.OfType<Control>())
                {
                    var found = FindDescendant<T>(child);
                    if (found is not null)
                    {
                        return found;
                    }
                }

                break;
            case Decorator decorator when decorator.Child is Control child:
                return FindDescendant<T>(child);
            case ContentControl contentControl when contentControl.Content is Control content:
                return FindDescendant<T>(content);
        }

        return null;
    }
}
