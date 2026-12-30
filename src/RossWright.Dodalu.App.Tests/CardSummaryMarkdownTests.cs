using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Media;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class CardSummaryMarkdownTests
{
    internal static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.StartNew(typeof(TestApp));

    [Fact]
    public async Task Task_list_items_render_as_checkboxes_not_empty_links()
    {
        await Session.Dispatch(async () =>
        {
            var text = Flatten(CardSummaryMarkdown.Create(
                "- [ ] pack\n- [x] ship\n- leftover",
                maxDisplayLength: 200,
                fontSize: 13,
                foreground: Brushes.White,
                unlimited: true));

            Assert.Contains("☐ pack", text);
            Assert.Contains("☑ ship", text);
            Assert.Contains("• leftover", text);
            Assert.DoesNotContain("[ ]", text);
            Assert.DoesNotContain("[x]", text);
            await Task.CompletedTask;
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task Links_stay_as_typed_markdown()
    {
        await Session.Dispatch(async () =>
        {
            var text = Flatten(CardSummaryMarkdown.Create(
                "See [docs](https://example.com) later",
                maxDisplayLength: 200,
                fontSize: 13,
                foreground: Brushes.White,
                unlimited: true));

            Assert.Contains("[docs](https://example.com)", text);
            await Task.CompletedTask;
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task Ordered_task_list_keeps_numbers()
    {
        await Session.Dispatch(async () =>
        {
            var text = Flatten(CardSummaryMarkdown.Create(
                "1. [ ] first\n2. [X] second",
                maxDisplayLength: 200,
                fontSize: 13,
                foreground: Brushes.White,
                unlimited: true));

            Assert.Contains("1. ☐ first", text);
            Assert.Contains("2. ☑ second", text);
            await Task.CompletedTask;
        },
            CancellationToken.None);
    }

    private static string Flatten(Control control)
    {
        var block = Assert.IsType<TextBlock>(control);
        if (block.Inlines is not { Count: > 0 } inlines)
        {
            return block.Text ?? "";
        }

        return FlattenInlines(inlines);
    }

    private static string FlattenInlines(InlineCollection inlines)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case Run run:
                    builder.Append(run.Text);
                    break;
                case LineBreak:
                    builder.Append('\n');
                    break;
                case Span span:
                    builder.Append(FlattenInlines(span.Inlines));
                    break;
            }
        }

        return builder.ToString();
    }
}
