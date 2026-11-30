using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class BucketCreateDialog : UserControl
{
    private const int PersistDebounceMs = 280;

    private readonly Border _dialogRoot;
    private readonly TextBox _titleBox;
    private readonly WrapPanel _selectedTagsPanel;
    private readonly StackPanel _stagePanel;
    private readonly Button _stageBox;
    private readonly Button _deleteButton;
    private readonly List<TagDefinition> _availableTags;
    private readonly List<string> _selectedTagIds = [];
    private readonly Func<Control?, Task<IReadOnlyList<TagDefinition>?>>? _manageTagsAsync;
    private readonly Func<BucketLiveEditPatch, Task>? _persistAsync;
    private readonly SemaphoreSlim _persistGate = new(1, 1);
    private LightDismissPopupSession<bool>? _session;
    private Popup? _addTagPopup;
    private CancellationTokenSource? _persistCts;
    private bool _suppressPersist;
    private string? _lastPersistedSignature;

    public BucketCreateDialog()
        : this(
            title: null,
            selectedTagIds: null,
            availableTags: null,
            allowDelete: false,
            useCardArchive: true,
            persistAsync: null,
            manageTagsAsync: null,
            stages: null,
            selectedStageId: null)
    {
    }

    private BucketCreateDialog(
        string? title,
        IEnumerable<string>? selectedTagIds,
        IEnumerable<TagDefinition>? availableTags,
        bool allowDelete,
        bool useCardArchive,
        Func<BucketLiveEditPatch, Task>? persistAsync,
        Func<Control?, Task<IReadOnlyList<TagDefinition>?>>? manageTagsAsync,
        IEnumerable<StageDefinition>? stages = null,
        string? selectedStageId = null)
    {
        _persistAsync = persistAsync;
        _manageTagsAsync = manageTagsAsync;
        _availableTags = (availableTags ?? [])
            .Select(CloneTag)
            .Where(tag => !string.IsNullOrWhiteSpace(tag.Title))
            .GroupBy(tag => tag.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _titleBox = this.FindControl<TextBox>("TitleBox")!;
        _selectedTagsPanel = this.FindControl<WrapPanel>("SelectedTagsPanel")!;
        _stagePanel = this.FindControl<StackPanel>("StagePanel")!;
        _stageBox = this.FindControl<Button>("StageBox")!;
        _deleteButton = this.FindControl<Button>("DeleteButton")!;
        ConfigureTrashButton(
            _deleteButton,
            useCardArchive ? TrashIconPath : CloseIconPath,
            useCardArchive ? "Archive bucket" : "Delete bucket");

        _suppressPersist = true;
        _titleBox.Text = title ?? "";
        _titleBox.MaxLength = DodaluState.MaxTitleLength;
        _deleteButton.IsVisible = allowDelete;
        foreach (var tagId in selectedTagIds ?? [])
        {
            TrySelectExistingTagId(tagId);
        }

        RebuildSelectedTags();
        _stagePanel.IsVisible = StageComboHelper.Populate(
            _stageBox,
            stages,
            selectedStageId,
            onChanged: () => SchedulePersist(immediate: true)) > 0;
        _lastPersistedSignature = BuildSignature();
        _suppressPersist = false;

        _deleteButton.Click += (_, _) => _session?.Complete(true);
        _titleBox.TextChanged += (_, _) => SchedulePersist();
        _titleBox.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter)
            {
                return;
            }

            args.Handled = true;
            _session?.Complete(false);
        };
        ActualThemeVariantChanged += (_, _) =>
        {
            ApplyTheme();
            RebuildSelectedTags();
            StageComboHelper.RefreshDisplay(_stageBox);
        };
        ApplyTheme();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void TrySelectExistingTagId(string? tagId)
    {
        if (string.IsNullOrWhiteSpace(tagId) || _selectedTagIds.Contains(tagId, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var match = _availableTags.FirstOrDefault(tag =>
            string.Equals(tag.Id, tagId, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return;
        }

        _selectedTagIds.Add(match.Id);
    }

    private void RebuildSelectedTags()
    {
        _selectedTagsPanel.Children.Clear();
        var selected = _selectedTagIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in _availableTags)
        {
            if (!selected.Contains(tag.Id))
            {
                continue;
            }

            selected.Remove(tag.Id);
            _selectedTagsPanel.Children.Add(CreateEditableTagChip(tag));
        }

        if (selected.Count > 0)
        {
            _selectedTagIds.RemoveAll(id => selected.Contains(id));
        }

        if (_selectedTagIds.Count < DodaluState.MaxTagsPerCard)
        {
            _selectedTagsPanel.Children.Add(CreateAddTagChip());
        }
    }

    private Control CreateEditableTagChip(TagDefinition tag)
    {
        var ink = BoardColorPalette.ContrastingInk(tag.Color);
        var chip = CreateTagChipButton(
            content: new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 2,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = tag.Title,
                        FontSize = 11,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = ink,
                        VerticalAlignment = VerticalAlignment.Center
                    },
                    new TextBlock
                    {
                        Text = "×",
                        FontSize = 14,
                        Foreground = ink,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(2, -1, 0, 0)
                    }
                }
            },
            background: BoardColorPalette.BrushOrFallback(tag.Color, TagColorPalette.Default),
            borderBrush: Brushes.Transparent,
            borderThickness: new Thickness(0),
            padding: new Thickness(8, 2, 6, 2),
            tooltip: $"Remove {tag.Title}");
        chip.Click += (_, _) => RemoveSelectedTag(tag.Id);
        chip.KeyDown += (_, args) =>
        {
            if (args.Key is not (Key.Delete or Key.Back))
            {
                return;
            }

            RemoveSelectedTag(tag.Id);
            args.Handled = true;
        };
        return chip;
    }

    private Control CreateAddTagChip()
    {
        var chip = CreateTagChipButton(
            content: new TextBlock
            {
                Text = "+ Add",
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = MutedBrush(),
                VerticalAlignment = VerticalAlignment.Center
            },
            background: Brushes.Transparent,
            borderBrush: DividerBrush(),
            borderThickness: new Thickness(1),
            padding: new Thickness(10, 4),
            tooltip: "Add tag");
        chip.Click += (_, _) => ShowAddTagPopup(chip);
        return chip;
    }

    private void RemoveSelectedTag(string tagId)
    {
        _selectedTagIds.RemoveAll(id => string.Equals(id, tagId, StringComparison.OrdinalIgnoreCase));
        RebuildSelectedTags();
        SchedulePersist(immediate: true);
        FocusAddTagChip();
    }

    private void FocusAddTagChip()
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                var add = _selectedTagsPanel.Children.OfType<Button>().LastOrDefault();
                add?.Focus();
            },
            DispatcherPriority.Input);
    }

    private static Button CreateTagChipButton(
        object content,
        IBrush background,
        IBrush borderBrush,
        Thickness borderThickness,
        Thickness padding,
        string tooltip)
    {
        var chip = new Button
        {
            Content = content,
            Background = background,
            BorderBrush = borderBrush,
            BorderThickness = borderThickness,
            CornerRadius = new CornerRadius(10),
            Padding = padding,
            Margin = new Thickness(0, 0, 6, 6),
            MinHeight = 0,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            FocusAdorner = null
        };
        ToolTip.SetTip(chip, tooltip);
        chip.GotFocus += (_, _) =>
        {
            chip.BorderBrush = DodaluBrand.AccentYellowBrush;
            chip.BorderThickness = new Thickness(1.5);
        };
        chip.LostFocus += (_, _) =>
        {
            chip.BorderBrush = borderBrush;
            chip.BorderThickness = borderThickness;
        };
        return chip;
    }

    private void ShowAddTagPopup(Control launcher)
    {
        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return;
        }

        if (_addTagPopup is { IsOpen: true })
        {
            _addTagPopup.Close();
        }

        var available = _availableTags
            .Where(tag => !_selectedTagIds.Contains(tag.Id, StringComparer.OrdinalIgnoreCase))
            .ToList();

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        header.Children.Add(new TextBlock
        {
            Text = available.Count > 0 ? "Add a tag" : "No unused tags",
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });

        if (_manageTagsAsync is not null)
        {
            var gear = CreateGearButton();
            gear.Click += async (_, args) =>
            {
                args.Handled = true;
                _addTagPopup?.Close();
                await RunWithHostLightDismissDisabledAsync(async () =>
                {
                    var updated = await _manageTagsAsync(this);
                    if (updated is null)
                    {
                        return;
                    }

                    ApplyManagedTags(updated);
                });
            };
            Grid.SetColumn(gear, 1);
            header.Children.Add(gear);
        }

        var chips = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var tag in available)
        {
            chips.Children.Add(CreatePickerTagChip(tag, () =>
            {
                TrySelectExistingTagId(tag.Id);
                RebuildSelectedTags();
                _addTagPopup?.Close();
                SchedulePersist(immediate: true);
            }));
        }

        if (available.Count == 0)
        {
            chips.Children.Add(new TextBlock
            {
                Text = _manageTagsAsync is null
                    ? "No tags available."
                    : "Use the gear to manage tags.",
                Opacity = 0.75,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
        }

        var content = new Border
        {
            Background = SurfaceBrush(),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14),
            Child = new StackPanel
            {
                Spacing = 10,
                Children = { header, chips }
            }
        };
        content.MaxWidth = 420;

        _addTagPopup = LightDismissPopupHelper.ShowNear(
            owner,
            launcher,
            content,
            minWidth: 220,
            minHeight: 80,
            onClosed: () =>
            {
                _addTagPopup = null;
                FocusAddTagChip();
            });
        Dispatcher.UIThread.Post(
            () =>
            {
                var first = chips.Children.OfType<Button>().FirstOrDefault()
                    ?? header.Children.OfType<Button>().FirstOrDefault();
                first?.Focus();
            },
            DispatcherPriority.Input);
    }

    private void ApplyManagedTags(IReadOnlyList<TagDefinition> updated)
    {
        _availableTags.Clear();
        _availableTags.AddRange(
            updated
                .Select(CloneTag)
                .Where(tag => !string.IsNullOrWhiteSpace(tag.Title))
                .GroupBy(tag => tag.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()));
        _selectedTagIds.RemoveAll(id =>
            !_availableTags.Any(tag => string.Equals(tag.Id, id, StringComparison.OrdinalIgnoreCase)));
        RebuildSelectedTags();
        SchedulePersist(immediate: true);
    }

    private Button CreateGearButton()
    {
        var button = new Button
        {
            Width = 28,
            MinWidth = 28,
            Height = 28,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new PathIcon
            {
                Data = Geometry.Parse(GearIconPath),
                Width = 16,
                Height = 16,
                Foreground = PrimaryBrush(),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        ToolTip.SetTip(button, "Board tags");
        return button;
    }

    private Control CreatePickerTagChip(TagDefinition tag, Action onPick)
    {
        var chip = CreateTagChipButton(
            content: new TextBlock
            {
                Text = tag.Title,
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = BoardColorPalette.ContrastingInk(tag.Color),
                VerticalAlignment = VerticalAlignment.Center
            },
            background: BoardColorPalette.BrushOrFallback(tag.Color, TagColorPalette.Default),
            borderBrush: Brushes.Transparent,
            borderThickness: new Thickness(0),
            padding: new Thickness(10, 4),
            tooltip: $"Add {tag.Title}");
        chip.Click += (_, _) => onPick();
        return chip;
    }

    private void ConfigureTrashButton(Button button, string iconPath, string tooltip)
    {
        button.Content = new PathIcon
        {
            Data = Geometry.Parse(iconPath),
            Width = 16,
            Height = 16,
            Foreground = PrimaryBrush(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(button, tooltip);
    }

    private void FocusTitleBox()
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                _titleBox.Focus();
                _titleBox.SelectAll();
            },
            DispatcherPriority.Input);
    }

    private void ApplyTheme()
    {
        _dialogRoot.Background = SurfaceBrush();
        _dialogRoot.BorderBrush = DividerBrush();
        if (_deleteButton.Content is PathIcon icon)
        {
            icon.Foreground = PrimaryBrush();
        }
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private IBrush SurfaceBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));

    private IBrush DividerBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#566173" : "#d8dee8"));

    private IBrush MutedBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#a8b1bf" : "#667085"));

    private IBrush PrimaryBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#f7f9fc" : "#18202b"));

    private void SchedulePersist(bool immediate = false)
    {
        if (_suppressPersist || _persistAsync is null)
        {
            return;
        }

        _persistCts?.Cancel();
        _persistCts?.Dispose();
        _persistCts = new CancellationTokenSource();
        var token = _persistCts.Token;
        _ = PersistDebouncedAsync(immediate, token);
    }

    private async Task PersistDebouncedAsync(bool immediate, CancellationToken token)
    {
        try
        {
            if (!immediate)
            {
                await Task.Delay(PersistDebounceMs, token);
            }

            await PersistAsync();
        }
        catch (OperationCanceledException)
        {
            // Newer edit superseded this persist.
        }
    }

    private async Task PersistAsync()
    {
        if (_persistAsync is null)
        {
            return;
        }

        await _persistGate.WaitAsync();
        try
        {
            var title = _titleBox.Text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(title))
            {
                return;
            }

            var signature = BuildSignature(title);
            if (string.Equals(signature, _lastPersistedSignature, StringComparison.Ordinal))
            {
                return;
            }

            await _persistAsync(new BucketLiveEditPatch(
                title,
                _selectedTagIds.ToArray(),
                StageComboHelper.SelectedStageId(_stageBox)));
            _lastPersistedSignature = signature;
        }
        finally
        {
            _persistGate.Release();
        }
    }

    private async Task FlushPersistAsync()
    {
        _persistCts?.Cancel();
        _persistCts?.Dispose();
        _persistCts = null;
        await PersistAsync();
    }

    private string BuildSignature() => BuildSignature(_titleBox.Text?.Trim() ?? "");

    private string BuildSignature(string title)
    {
        var tags = string.Join('\u001f', _selectedTagIds);
        var stage = StageComboHelper.SelectedStageId(_stageBox) ?? "";
        return $"{title}\u001e{tags}\u001e{stage}";
    }

    private async Task RunWithHostLightDismissDisabledAsync(Func<Task> action)
    {
        _session?.SetLightDismissEnabled(false);
        try
        {
            await action();
        }
        finally
        {
            if (_addTagPopup is not { IsOpen: true })
            {
                _session?.SetLightDismissEnabled(true);
            }
        }
    }

    private Window? ResolveOwnerWindow()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is Window window)
        {
            return window;
        }

        for (var current = topLevel; current is not null;)
        {
            if (current is PopupRoot popupRoot)
            {
                if (popupRoot.ParentTopLevel is Window parentWindow)
                {
                    return parentWindow;
                }

                if (popupRoot.Parent is Popup { PlacementTarget: Control placementTarget })
                {
                    return TopLevel.GetTopLevel(placementTarget) as Window
                           ?? placementTarget.FindAncestorOfType<Window>();
                }

                current = popupRoot.ParentTopLevel;
                continue;
            }

            break;
        }

        return this.FindAncestorOfType<Window>()
               ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                   ?.MainWindow;
    }

    private static TagDefinition CloneTag(TagDefinition tag) =>
        new()
        {
            Id = tag.Id,
            Title = tag.Title,
            Color = tag.Color
        };

    /// <summary>
    /// Opens a live-edit popup. Returns <c>true</c> when Delete was chosen; otherwise dismissed.
    /// </summary>
    public static async Task<bool> ShowLiveAsync(
        Window owner,
        string? title,
        IEnumerable<string>? selectedTagIds,
        IEnumerable<TagDefinition> availableTags,
        Control? launcher,
        Func<BucketLiveEditPatch, Task> persistAsync,
        Func<Control?, Task<IReadOnlyList<TagDefinition>?>>? manageTagsAsync = null,
        bool allowDelete = true,
        bool useCardArchive = true,
        IEnumerable<StageDefinition>? stages = null,
        string? selectedStageId = null)
    {
        var dialog = new BucketCreateDialog(
            title,
            selectedTagIds,
            availableTags,
            allowDelete,
            useCardArchive,
            persistAsync,
            manageTagsAsync,
            stages,
            selectedStageId);
        var session = LightDismissPopupHelper.ShowNearAsync(
            owner,
            launcher,
            dialog,
            dismissResult: false,
            minWidth: 360,
            minHeight: 160);
        dialog._session = session;
        dialog.FocusTitleBox();
        var deleted = await session.Task;
        if (!deleted)
        {
            await dialog.FlushPersistAsync();
        }

        return deleted;
    }

    private const string GearIconPath =
        "M19.43 12.98 C19.47 12.66 19.5 12.34 19.5 12 C19.5 11.66 19.47 11.33 19.42 11.02 L21.54 9.37 L19.54 5.91 L17.04 6.92 C16.52 6.52 15.97 6.2 15.34 5.95 L14.96 3.29 L10.96 3.29 L10.58 5.95 C9.96 6.2 9.39 6.53 8.89 6.92 L6.38 5.91 L4.38 9.37 L6.5 11.02 C6.45 11.34 6.42 11.67 6.42 12 C6.42 12.33 6.45 12.66 6.5 12.98 L4.38 14.63 L6.38 18.09 L8.89 17.08 C9.4 17.48 9.96 17.8 10.58 18.05 L10.96 20.71 L14.96 20.71 L15.34 18.05 C15.96 17.8 16.53 17.47 17.04 17.08 L19.54 18.09 L21.54 14.63 Z M12.96 15.5 C11.03 15.5 9.46 13.93 9.46 12 C9.46 10.07 11.03 8.5 12.96 8.5 C14.89 8.5 16.46 10.07 16.46 12 C16.46 13.93 14.89 15.5 12.96 15.5 Z";

    private const string TrashIconPath =
        "M6 19 C6 20.1 6.9 21 8 21 H16 C17.1 21 18 20.1 18 19 V7 H6 V19 Z M19 4 H15.5 L14.5 3 H9.5 L8.5 4 H5 V6 H19 V4 Z";

    private const string CloseIconPath =
        "M19 6.41 L17.59 5 L12 10.59 L6.41 5 L5 6.41 L10.59 12 L5 17.59 L6.41 19 L12 13.41 L17.59 19 L19 17.59 L13.41 12 Z";
}

public sealed record BucketLiveEditPatch(string Title, IReadOnlyList<string> TagIds, string? StageId);
