using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Markdig;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace RossWright.Dodalu.App.Views;

/// <summary>Lightweight Markdown → Avalonia inlines for card-face summaries.</summary>
internal static class CardSummaryMarkdown
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseEmphasisExtras()
        .UseTaskLists()
        .Build();

    public static Control Create(
        string? markdown,
        int maxDisplayLength,
        double fontSize,
        IBrush foreground,
        string? inkClass = null,
        bool unlimited = false)
    {
        var block = new TextBlock
        {
            FontSize = fontSize,
            Foreground = foreground,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = unlimited ? 0 : 6,
            TextTrimming = unlimited ? TextTrimming.None : TextTrimming.CharacterEllipsis
        };
        if (!string.IsNullOrWhiteSpace(inkClass))
        {
            block.Classes.Add(inkClass);
        }

        if (string.IsNullOrWhiteSpace(markdown))
        {
            return block;
        }

        var remaining = unlimited ? int.MaxValue / 4 : Math.Max(1, maxDisplayLength);
        var inlines = new InlineCollection();
        var document = Markdown.Parse(markdown.Trim(), Pipeline);
        var firstBlock = true;
        foreach (var child in document)
        {
            if (remaining <= 0)
            {
                break;
            }

            if (!firstBlock)
            {
                AppendLineBreak(inlines, ref remaining);
            }

            firstBlock = false;
            AppendBlock(child, inlines, ref remaining);
        }

        if (inlines.Count == 0)
        {
            block.Text = TruncatePlain(markdown, maxDisplayLength);
            return block;
        }

        block.Inlines = inlines;
        return block;
    }

    public static string TruncatePlain(string? markdown, int maxDisplayLength)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return "";
        }

        var plain = Markdown.ToPlainText(markdown.Trim(), Pipeline).Trim();
        if (plain.Length <= maxDisplayLength)
        {
            return plain;
        }

        return plain[..maxDisplayLength];
    }

    private static void AppendBlock(MarkdownObject block, InlineCollection inlines, ref int remaining)
    {
        switch (block)
        {
            case ListBlock list:
                AppendList(list, inlines, ref remaining);
                break;
            case ListItemBlock item:
                // Nested list item without outer ListBlock context — render children only.
                AppendListItemBody(item, inlines, ref remaining);
                break;
            case ParagraphBlock paragraph:
                AppendContainer(paragraph.Inline, inlines, ref remaining);
                break;
            case HeadingBlock heading:
                AppendContainer(heading.Inline, inlines, ref remaining);
                break;
            case LeafBlock leaf when leaf.Inline is not null:
                AppendContainer(leaf.Inline, inlines, ref remaining);
                break;
            case ContainerBlock container:
                var first = true;
                foreach (var child in container)
                {
                    if (remaining <= 0)
                    {
                        break;
                    }

                    if (!first)
                    {
                        AppendLineBreak(inlines, ref remaining);
                    }

                    first = false;
                    AppendBlock(child, inlines, ref remaining);
                }

                break;
        }
    }

    private static void AppendList(ListBlock list, InlineCollection inlines, ref int remaining)
    {
        var index = 1;
        if (list.IsOrdered
            && int.TryParse(list.OrderedStart, out var orderedStart)
            && orderedStart > 0)
        {
            index = orderedStart;
        }

        var first = true;
        foreach (var child in list)
        {
            if (child is not ListItemBlock item || remaining <= 0)
            {
                continue;
            }

            if (!first)
            {
                AppendLineBreak(inlines, ref remaining);
            }

            first = false;
            if (TryGetTaskState(item, out var isChecked))
            {
                if (list.IsOrdered)
                {
                    AppendLiteral(inlines, $"{index}. ", ref remaining);
                }

                AppendLiteral(inlines, isChecked ? "☑ " : "☐ ", ref remaining);
            }
            else
            {
                var marker = list.IsOrdered ? $"{index}. " : "• ";
                AppendLiteral(inlines, marker, ref remaining);
            }

            AppendListItemBody(item, inlines, ref remaining);
            index++;
        }
    }

    private static void AppendListItemBody(ListItemBlock item, InlineCollection inlines, ref int remaining)
    {
        var first = true;
        foreach (var child in item)
        {
            if (remaining <= 0)
            {
                break;
            }

            // Nested lists inside an item start on a new line; keep paragraph
            // continuations on the same line after the bullet.
            if (!first)
            {
                if (child is ListBlock)
                {
                    AppendLineBreak(inlines, ref remaining);
                }
                else
                {
                    AppendLiteral(inlines, " ", ref remaining);
                }
            }

            first = false;
            AppendBlock(child, inlines, ref remaining);
        }
    }

    private static void AppendContainer(ContainerInline? container, InlineCollection inlines, ref int remaining)
    {
        if (container is null || remaining <= 0)
        {
            return;
        }

        for (var inline = container.FirstChild; inline is not null; inline = inline.NextSibling)
        {
            if (remaining <= 0)
            {
                return;
            }

            AppendInline(inline, inlines, ref remaining);
        }
    }

    private static void AppendInline(Markdig.Syntax.Inlines.Inline inline, InlineCollection inlines, ref int remaining)
    {
        switch (inline)
        {
            case TaskList:
                // Checkbox is drawn as the list marker so we do not double it.
                break;
            case LiteralInline literal:
                AppendLiteral(inlines, literal.Content.ToString(), ref remaining);
                break;
            case CodeInline code:
                AppendLiteral(inlines, code.Content, ref remaining, monospace: true);
                break;
            case LineBreakInline soft when soft.IsHard:
                AppendLineBreak(inlines, ref remaining);
                break;
            case LineBreakInline:
                AppendLiteral(inlines, " ", ref remaining);
                break;
            case EmphasisInline emphasis:
            {
                var span = new Span();
                ApplyEmphasisStyle(span, emphasis);
                var innerRemaining = remaining;
                AppendContainer(emphasis, span.Inlines, ref innerRemaining);
                var used = remaining - innerRemaining;
                remaining = innerRemaining;
                if (used > 0)
                {
                    inlines.Add(span);
                }

                break;
            }
            case LinkInline link:
                // Links are not a summary feature — keep the typed Markdown visible.
                AppendLinkAsSource(link, inlines, ref remaining);
                break;
            case ContainerInline container:
                AppendContainer(container, inlines, ref remaining);
                break;
        }
    }

    private static void AppendLinkAsSource(
        LinkInline link,
        InlineCollection inlines,
        ref int remaining)
    {
        AppendLiteral(inlines, link.IsImage ? "![" : "[", ref remaining);
        AppendContainer(link, inlines, ref remaining);
        if (string.IsNullOrEmpty(link.Url))
        {
            AppendLiteral(inlines, "]", ref remaining);
            return;
        }

        var closer = string.IsNullOrEmpty(link.Title)
            ? $"]({link.Url})"
            : $"]({link.Url} \"{link.Title}\")";
        AppendLiteral(inlines, closer, ref remaining);
    }

    private static bool TryGetTaskState(ListItemBlock item, out bool isChecked)
    {
        foreach (var child in item)
        {
            if (child is not ParagraphBlock { Inline: { } paragraph })
            {
                continue;
            }

            for (var inline = paragraph.FirstChild; inline is not null; inline = inline.NextSibling)
            {
                if (inline is TaskList task)
                {
                    isChecked = task.Checked;
                    return true;
                }
            }
        }

        isChecked = false;
        return false;
    }

    private static void ApplyEmphasisStyle(Span span, EmphasisInline emphasis)
    {
        // Markdig EmphasisExtras: *italic*, **bold**, ~~strike~~, ++underline++
        switch (emphasis.DelimiterChar)
        {
            case '+' when emphasis.DelimiterCount >= 2:
                span.TextDecorations = TextDecorations.Underline;
                break;
            case '~' when emphasis.DelimiterCount >= 2:
                span.TextDecorations = TextDecorations.Strikethrough;
                break;
            case '*' or '_' when emphasis.DelimiterCount >= 2:
                span.FontWeight = FontWeight.Bold;
                break;
            case '*' or '_':
                span.FontStyle = FontStyle.Italic;
                break;
            default:
                if (emphasis.DelimiterCount >= 2)
                {
                    span.FontWeight = FontWeight.Bold;
                }
                else
                {
                    span.FontStyle = FontStyle.Italic;
                }

                break;
        }
    }

    private static void AppendLineBreak(InlineCollection inlines, ref int remaining)
    {
        if (remaining <= 0)
        {
            return;
        }

        // Count a break as one character toward the display budget.
        remaining--;
        inlines.Add(new LineBreak());
    }

    private static void AppendLiteral(
        InlineCollection inlines,
        string? text,
        ref int remaining,
        bool monospace = false)
    {
        if (string.IsNullOrEmpty(text) || remaining <= 0)
        {
            return;
        }

        var slice = text.Length <= remaining ? text : text[..remaining];
        remaining -= slice.Length;
        var run = new Run(slice);
        if (monospace)
        {
            run.FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace");
        }

        inlines.Add(run);
    }
}
