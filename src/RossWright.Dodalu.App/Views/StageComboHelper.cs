using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Stage picker for live card/bucket editors. A ComboBox inside a soft-modal
/// popup does not paint the closed selection, so this is a button + nested list.
/// </summary>
internal static class StageComboHelper
{
    private const string ChevronDownPath =
        "M7.41 8.59 L12 13.17 L16.59 8.59 L18 10 L12 16 L6 10 Z";

    public static int Populate(
        Button box,
        IEnumerable<StageDefinition>? stages,
        string? selectedStageId,
        Action? onChanged = null)
    {
        var items = (stages ?? [])
            .OrderBy(stage => stage.Index)
            .Select(Clone)
            .ToList();
        var selected = items.FirstOrDefault(stage =>
                string.Equals(stage.Id, selectedStageId, StringComparison.OrdinalIgnoreCase))
            ?? items.FirstOrDefault();
        var state = new StagePickerState
        {
            Stages = items,
            Selected = selected,
            OnChanged = onChanged
        };
        box.Tag = state;
        box.IsEnabled = items.Count > 0;
        box.Cursor = new Cursor(StandardCursorType.Hand);
        box.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        box.VerticalContentAlignment = VerticalAlignment.Stretch;
        box.Padding = new Thickness(2);
        box.MinHeight = 36;
        box.Background = Brushes.Transparent;
        box.BorderThickness = new Thickness(0);
        box.Click -= OnStageBoxClick;
        box.Click += OnStageBoxClick;
        RefreshDisplay(box);
        return items.Count;
    }

    public static string? SelectedStageId(Button box) =>
        box.Tag is StagePickerState state ? state.Selected?.Id : null;

    public static void RefreshDisplay(Button box)
    {
        if (box.Tag is not StagePickerState state)
        {
            return;
        }

        box.Content = CreateClosedContent(state.Selected, IsDark(box));
    }

    private static async void OnStageBoxClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button box || box.Tag is not StagePickerState state || state.Stages.Count == 0)
        {
            return;
        }

        e.Handled = true;
        if (state.Session is not null)
        {
            state.Session.Complete(false);
            return;
        }

        var owner = ResolveOwnerWindow(box);
        if (owner is null)
        {
            return;
        }

        var list = BuildStageList(box, state);
        var session = LightDismissPopupHelper.ShowNearAsync(
            owner,
            box,
            list,
            dismissResult: false,
            minWidth: Math.Max(240, box.Bounds.Width > 0 ? box.Bounds.Width : 240),
            minHeight: 80);
        state.Session = session;
        try
        {
            await session.Task;
        }
        finally
        {
            if (ReferenceEquals(state.Session, session))
            {
                state.Session = null;
            }
        }
    }

    private static Control BuildStageList(Button box, StagePickerState state)
    {
        var dark = IsDark(box);
        var items = new StackPanel { Spacing = 6 };
        foreach (var stage in state.Stages)
        {
            var captured = stage;
            var choice = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = CreateStageChip(captured, padRightForChevron: false)
            };
            choice.Click += (_, args) =>
            {
                args.Handled = true;
                var previous = state.Selected?.Id;
                state.Selected = captured;
                RefreshDisplay(box);
                state.Session?.Complete(true);
                if (!string.Equals(previous, captured.Id, StringComparison.OrdinalIgnoreCase))
                {
                    state.OnChanged?.Invoke();
                }
            };
            items.Children.Add(choice);
        }

        return new Border
        {
            Padding = new Thickness(10),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.Parse(dark ? "#222832" : "#ffffff")),
            BorderBrush = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#d8dee8")),
            Child = new ScrollViewer
            {
                MaxHeight = 280,
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                Content = items
            }
        };
    }

    private static Control CreateClosedContent(StageDefinition? stage, bool dark)
    {
        var chip = CreateStageChip(stage, padRightForChevron: true);
        var chevron = new PathIcon
        {
            Data = Geometry.Parse(ChevronDownPath),
            Width = 14,
            Height = 14,
            Margin = new Thickness(0, 0, 8, 0),
            Foreground = stage is null
                ? new SolidColorBrush(Color.Parse(dark ? "#a8b1bf" : "#667085"))
                : BoardColorPalette.ContrastingInk(
                    string.IsNullOrWhiteSpace(stage.BackgroundColor) ? "#2b3340" : stage.BackgroundColor),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            IsHitTestVisible = false
        };

        return new Grid
        {
            Children =
            {
                chip,
                chevron
            }
        };
    }

    public static Control CreateStageChip(StageDefinition stage)
    {
        var chip = CreateStageChip(stage, padRightForChevron: false);
        chip.IsHitTestVisible = false;
        return chip;
    }

    private static Control CreateStageChip(StageDefinition? stage, bool padRightForChevron)
    {
        var color = stage is null || string.IsNullOrWhiteSpace(stage.BackgroundColor)
            ? "#2b3340"
            : stage.BackgroundColor;
        var title = stage is null
            ? "Stage"
            : BoardColorPalette.DisplayStageTitle(stage.Title);
        return new Border
        {
            Background = BoardColorPalette.BrushOrFallback(color, "#2b3340"),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 6, padRightForChevron ? 4 : 10, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Child = new TextBlock
            {
                Text = title,
                Foreground = BoardColorPalette.ContrastingInk(color),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            }
        };
    }

    private static Window? ResolveOwnerWindow(Visual visual)
    {
        if (TopLevel.GetTopLevel(visual) is Window window)
        {
            return window;
        }

        return visual.FindAncestorOfType<Window>()
               ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                   ?.MainWindow;
    }

    private static bool IsDark(StyledElement element) =>
        element.ActualThemeVariant == ThemeVariant.Dark;

    private static StageDefinition Clone(StageDefinition stage) =>
        new()
        {
            Id = stage.Id,
            Title = stage.Title,
            Index = stage.Index,
            BackgroundColor = stage.BackgroundColor,
            Width = stage.Width
        };

    private sealed class StagePickerState
    {
        public required List<StageDefinition> Stages { get; init; }
        public StageDefinition? Selected { get; set; }
        public Action? OnChanged { get; init; }
        public LightDismissPopupSession<bool>? Session { get; set; }
    }
}
