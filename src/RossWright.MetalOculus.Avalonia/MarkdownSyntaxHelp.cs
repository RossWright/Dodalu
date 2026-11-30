using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace RossWright.MetalOculus.Avalonia;

public enum MarkdownSyntaxHelpScope
{
    /// <summary>Card summary: compact subset rendered on the board.</summary>
    CardSummary,

    /// <summary>Full card document / MarkView source editor.</summary>
    Document
}

/// <summary>
/// Floating help (?) over the bottom-right of a Markdown edit surface, with a
/// collapsible syntax panel underneath. Toggle with the ? button or F1; closes
/// when the edit control loses focus.
/// </summary>
public static class MarkdownSyntaxHelp
{
    /// <summary>
    /// Wraps <paramref name="editControl"/> with a bottom-right (?) button and a
    /// collapsible help panel underneath.
    /// </summary>
    /// <param name="expandEditor">
    /// When true, the editor fills remaining height (document split). When false,
    /// the editor keeps its natural height (summary box).
    /// </param>
    /// <param name="betweenEditorAndHelp">
    /// Optional chrome (e.g. character count) shown under the editor and above help.
    /// </param>
    public static Control CreateShell(
        Control editControl,
        MarkdownSyntaxHelpScope scope,
        bool expandEditor = true,
        double helpButtonSize = 22,
        Control? betweenEditorAndHelp = null,
        Control? focusTarget = null)
    {
        ArgumentNullException.ThrowIfNull(editControl);
        var focus = focusTarget ?? editControl;

        var helpButton = CreateHelpButton(helpButtonSize);
        helpButton.HorizontalAlignment = HorizontalAlignment.Right;
        helpButton.VerticalAlignment = VerticalAlignment.Bottom;
        helpButton.Margin = new Thickness(0, 0, 8, 8);
        helpButton.ZIndex = 10;

        var editorLayer = new Grid
        {
            Children = { editControl, helpButton }
        };

        var helpRoot = CreateHelpContent(scope);
        helpRoot.IsVisible = false;

        Control shell;
        if (expandEditor)
        {
            var rows = betweenEditorAndHelp is null ? "*,Auto" : "*,Auto,Auto";
            var grid = new Grid
            {
                RowDefinitions = new RowDefinitions(rows),
                Children = { editorLayer }
            };
            var nextRow = 1;
            if (betweenEditorAndHelp is not null)
            {
                Grid.SetRow(betweenEditorAndHelp, nextRow++);
                grid.Children.Add(betweenEditorAndHelp);
            }

            Grid.SetRow(helpRoot, nextRow);
            grid.Children.Add(helpRoot);
            shell = grid;
        }
        else
        {
            var stack = new StackPanel
            {
                Spacing = 6,
                Children = { editorLayer }
            };
            if (betweenEditorAndHelp is not null)
            {
                stack.Children.Add(betweenEditorAndHelp);
            }

            stack.Children.Add(helpRoot);
            shell = stack;
        }

        var open = false;

        void SetOpen(bool value)
        {
            open = value;
            helpRoot.IsVisible = value;
        }

        void ToggleHelp()
        {
            SetOpen(!open);
        }

        helpButton.Click += (_, args) =>
        {
            args.Handled = true;
            ToggleHelp();
            Dispatcher.UIThread.Post(() => focus.Focus(), DispatcherPriority.Input);
        };

        focus.AddHandler(
            InputElement.KeyDownEvent,
            (_, args) =>
            {
                if (args.Key != Key.F1)
                {
                    return;
                }

                args.Handled = true;
                ToggleHelp();
            },
            RoutingStrategies.Tunnel,
            handledEventsToo: true);

        focus.LostFocus += (_, _) =>
        {
            Dispatcher.UIThread.Post(
                () =>
                {
                    if (!open)
                    {
                        return;
                    }

                    if (ShouldRemainOpen(focus, helpRoot, helpButton))
                    {
                        return;
                    }

                    SetOpen(false);
                },
                DispatcherPriority.Input);
        };

        return shell;
    }

    public static Button CreateHelpButton(double size = 22)
    {
        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        var label = new TextBlock
        {
            Text = "?",
            FontSize = Math.Max(13, size * 0.72),
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.Parse(dark ? "#f7f9fc" : "#344054"))
        };

        var button = new Button
        {
            Width = size,
            MinWidth = size,
            Height = size,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(size / 2.0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            Background = new SolidColorBrush(Color.Parse(dark ? "#343d4a" : "#eef2f7")),
            BorderBrush = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#c8d0dc")),
            BorderThickness = new Thickness(1),
            Content = label
        };
        ToolTip.SetTip(button, "Markdown help (F1)");
        return button;
    }

    public static Control CreateHelpContent(MarkdownSyntaxHelpScope scope)
    {
        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        var surface = new SolidColorBrush(Color.Parse(dark ? "#1b212b" : "#f5f7fa"));
        var muted = new SolidColorBrush(Color.Parse(dark ? "#a8b1bf" : "#667085"));
        var accent = new SolidColorBrush(Color.Parse("#e6b800"));

        var columns = BuildHelpColumns(scope);
        var grid = new Grid { ColumnSpacing = 20 };
        for (var i = 0; i < columns.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = i == columns.Length - 1
                    ? new GridLength(1, GridUnitType.Star)
                    : GridLength.Auto
            });
        }

        var wrap = scope == MarkdownSyntaxHelpScope.CardSummary
            ? TextWrapping.NoWrap
            : TextWrapping.Wrap;

        for (var i = 0; i < columns.Length; i++)
        {
            var column = new StackPanel { Spacing = 4 };
            foreach (var line in columns[i])
            {
                column.Children.Add(new TextBlock
                {
                    Text = line,
                    TextWrapping = wrap,
                    TextTrimming = TextTrimming.None,
                    FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace"),
                    FontSize = 12,
                    LineHeight = 17,
                    Foreground = muted
                });
            }

            column.Focusable = false;
            Grid.SetColumn(column, i);
            grid.Children.Add(column);
        }

        grid.Focusable = false;

        var panel = new Border
        {
            Background = surface,
            BorderBrush = accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 10),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 2, 0, 0),
            Child = grid
        };

        panel.Focusable = false;
        return panel;
    }

    private static string[][] BuildHelpColumns(MarkdownSyntaxHelpScope scope) =>
        scope switch
        {
            MarkdownSyntaxHelpScope.CardSummary =>
            [
                [
                    "*italic* or _italic_",
                    "**bold** or __bold__",
                    "++underline++",
                    "~~strikethrough~~"
                ],
                [
                    "`inline code`",
                    "* bullet item or - bullet item",
                    "1. numbered item",
                    "- [ ] checkbox or - [x] checked item"
                ]
            ],
            _ =>
            [
                [
                    "# Heading 1",
                    "## Heading 2",
                    "### Heading 3",
                    "*italic* / _italic_",
                    "**bold** / __bold__",
                    "++underline++",
                    "~~strikethrough~~",
                    "`inline code`"
                ],
                [
                    "* bullet item",
                    "- bullet item",
                    "1. numbered item",
                    "[link text](url)",
                    "[local doc](docs/x.md)",
                    "> blockquote",
                    "---  horizontal rule"
                ],
                [
                    "```",
                    "fenced code block",
                    "```",
                    "| Col A | Col B |",
                    "| ----- | ----- |",
                    "| cell  | cell  |",
                    "![alt](docs/…/image.png)",
                    "Ctrl+V paste image → path"
                ]
            ]
        };

    private static bool ShouldRemainOpen(Control editControl, Control helpRoot, Control helpButton)
    {
        var focused = TopLevel.GetTopLevel(editControl)?.FocusManager?.GetFocusedElement();
        if (focused is Visual visual
            && (IsUnder(editControl, visual)
                || IsUnder(helpRoot, visual)
                || IsUnder(helpButton, visual)))
        {
            return true;
        }

        try
        {
            return helpRoot.IsPointerOver || helpButton.IsPointerOver;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsUnder(Visual ancestor, Visual? node)
    {
        for (var current = node; current is not null; current = current.GetVisualParent())
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }
}
