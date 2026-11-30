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
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class ManageTagsDialog : UserControl
{
    private const int PersistDebounceMs = 280;

    private readonly Border _dialogRoot;
    private readonly TextBlock _titleBlock;
    private readonly TextBox _newTagBox;
    private readonly Button _addTagButton;
    private readonly Button _newTagColorButton;
    private readonly Border _newTagColorSwatch;
    private readonly StackPanel _tagList;
    private readonly Dictionary<string, int> _tagUsageById;
    private readonly List<TagDraft> _tags = [];
    private readonly Func<IReadOnlyList<TagDefinition>, Task>? _persistAsync;
    private readonly SemaphoreSlim _persistGate = new(1, 1);
    private LightDismissPopupSession<bool>? _session;
    private LightDismissPopupSession<bool>? _colorPickerSession;
    private Control? _colorPickerLauncher;
    private CancellationTokenSource? _persistCts;
    private bool _suppressPersist;
    private string _newTagColor;
    private string? _lastPersistedSignature;

    public ManageTagsDialog()
        : this([], null, null, embedded: false)
    {
    }

    /// <summary>Embeddable tag catalog editor for the board Settings Tags tab.</summary>
    public static ManageTagsDialog CreateEmbedded(
        IEnumerable<TagDefinition> tags,
        IReadOnlyDictionary<string, int>? tagUsageById,
        Func<IReadOnlyList<TagDefinition>, Task> persistAsync) =>
        new(tags, tagUsageById, persistAsync, embedded: true);

    public Task FlushPersistAsync() => FlushPersistAsyncInternal();

    public IReadOnlyList<TagDefinition> CurrentCatalog => BuildResult();

    private async Task FlushPersistAsyncInternal()
    {
        _persistCts?.Cancel();
        _persistCts?.Dispose();
        _persistCts = null;
        await PersistAsync();
    }

    private ManageTagsDialog(
        IEnumerable<TagDefinition> tags,
        IReadOnlyDictionary<string, int>? tagUsageById,
        Func<IReadOnlyList<TagDefinition>, Task>? persistAsync,
        bool embedded)
    {
        _persistAsync = persistAsync;
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _titleBlock = this.FindControl<TextBlock>("TitleBlock")!;
        _newTagBox = this.FindControl<TextBox>("NewTagBox")!;
        _addTagButton = this.FindControl<Button>("AddTagButton")!;
        _newTagColorButton = this.FindControl<Button>("NewTagColorButton")!;
        _newTagColorSwatch = this.FindControl<Border>("NewTagColorSwatch")!;
        _tagList = this.FindControl<StackPanel>("TagList")!;
        var rootScroll = this.FindControl<ScrollViewer>("RootScroll")!;
        _tagUsageById = tagUsageById is null
            ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, int>(tagUsageById, StringComparer.OrdinalIgnoreCase);

        if (embedded)
        {
            _titleBlock.IsVisible = false;
            _dialogRoot.Padding = new Thickness(0);
            _dialogRoot.BorderThickness = new Thickness(0);
            _dialogRoot.Background = Brushes.Transparent;
            MinWidth = 0;
            MaxWidth = double.PositiveInfinity;
            MinHeight = 0;
            // Parent Board Tags tab already scrolls; keep add-row with the list.
            rootScroll.MaxHeight = double.PositiveInfinity;
            rootScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        }

        _suppressPersist = true;
        foreach (var tag in tags)
        {
            _tags.Add(new TagDraft(
                tag.Id,
                tag.Title?.Trim() ?? "",
                DodaluBoardRules.NormalizeColor(tag.Color, TagColorPalette.Default),
                tag.ShowsOnCards));
        }

        _newTagColor = DodaluBoardRules.PickUniqueTagColor(_tags.Select(tag => tag.Color));
        _newTagBox.MaxLength = DodaluState.MaxTagTitleLength;
        ConfigureIconButton(_addTagButton, PlusIconPath, "Add tag");
        ConfigureNewTagColorPicker();
        _lastPersistedSignature = BuildSignature(BuildResult());
        _suppressPersist = false;

        _newTagBox.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                TryAddTag();
                args.Handled = true;
            }
        };
        _addTagButton.Click += (_, _) => TryAddTag();
        ActualThemeVariantChanged += (_, _) =>
        {
            ApplyThemeBrushes();
            RebuildList();
        };
        ApplyThemeBrushes();
        RebuildList();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void ConfigureNewTagColorPicker()
    {
        _newTagColorButton.BorderBrush = DividerBrush();
        _newTagColorSwatch.Background = BoardColorPalette.BrushOrFallback(_newTagColor, TagColorPalette.Default);
        _newTagColorButton.Click += async (_, _) =>
        {
            var picked = await OpenColorPickerAsync(_newTagColorButton, _newTagColor);
            if (picked is null)
            {
                return;
            }

            _newTagColor = picked;
            _newTagColorSwatch.Background = BoardColorPalette.BrushOrFallback(
                _newTagColor,
                TagColorPalette.Default);
        };
    }

    private void RefreshNewTagColorDefault()
    {
        _newTagColor = DodaluBoardRules.PickUniqueTagColor(_tags.Select(tag => tag.Color));
        _newTagColorSwatch.Background = BoardColorPalette.BrushOrFallback(_newTagColor, TagColorPalette.Default);
    }

    private async Task<string?> OpenColorPickerAsync(Control launcher, string selectedColor)
    {
        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return null;
        }

        // Toggle: second click on the same launcher closes the palette.
        if (_colorPickerSession is not null)
        {
            var sameLauncher = ReferenceEquals(_colorPickerLauncher, launcher);
            _colorPickerSession.Complete(false);
            _colorPickerSession = null;
            _colorPickerLauncher = null;
            if (sameLauncher)
            {
                return null;
            }
        }

        _colorPickerLauncher = launcher;
        try
        {
            // Soft-modal nested under Tag Manager so presses on the manager dismiss
            // only this palette (and deeper children), not the manager itself.
            return await ColorSwatchPicker.PickAsync(
                owner,
                launcher,
                selectedColor,
                BoardColorPalette.TagSwatches,
                onSessionOpened: session => _colorPickerSession = session);
        }
        finally
        {
            if (ReferenceEquals(_colorPickerLauncher, launcher))
            {
                _colorPickerSession = null;
                _colorPickerLauncher = null;
            }
        }
    }

    private void TryAddTag()
    {
        var title = _newTagBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(title))
        {
            return;
        }

        if (_tags.Any(tag => string.Equals(tag.Title, title, StringComparison.OrdinalIgnoreCase)))
        {
            _newTagBox.Focus();
            _newTagBox.SelectAll();
            return;
        }

        var id = CreateUniqueTagId(title);
        var color = DodaluBoardRules.NormalizeColor(_newTagColor, TagColorPalette.Default);
        _tags.Add(new TagDraft(id, title, color, showOnCards: true));
        _newTagBox.Text = "";
        RefreshNewTagColorDefault();
        RebuildList();
        SchedulePersist(immediate: true);
        _newTagBox.Focus();
    }

    private string CreateUniqueTagId(string title)
    {
        var baseId = DodaluBoardRules.NormalizeTagId(null, title);
        var candidate = baseId;
        var suffix = 2;
        while (_tags.Any(tag => string.Equals(tag.Id, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{baseId}-{suffix}";
            suffix++;
        }

        return candidate;
    }

    private string? _tagDragId;
    private Point? _tagDragStart;
    private bool _tagDragPastThreshold;
    private Border? _tagDragRow;
    private Border? _tagDropHighlight;
    private int? _tagDropInsertIndex;

    private void RebuildList()
    {
        ClearTagDropHighlight();
        _tagList.Children.Clear();
        if (_tags.Count == 0)
        {
            _tagList.Children.Add(new TextBlock
            {
                Text = "No tags yet.",
                Foreground = MutedBrush(),
                Margin = new Thickness(0, 8, 0, 0)
            });
            return;
        }

        foreach (var tag in _tags)
        {
            _tagList.Children.Add(CreateTagRow(tag));
        }
    }

    private Control CreateTagRow(TagDraft tag)
    {
        var colorButton = new Button
        {
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(1),
            BorderBrush = DividerBrush(),
            Content = new Border
            {
                Background = BoardColorPalette.BrushOrFallback(tag.Color, TagColorPalette.Default),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(4)
            }
        };
        ToolTip.SetTip(colorButton, "Change color");

        colorButton.Click += async (_, _) =>
        {
            var picked = await OpenColorPickerAsync(colorButton, tag.Color);
            if (picked is null)
            {
                return;
            }

            tag.Color = picked;
            if (colorButton.Content is Border swatch)
            {
                swatch.Background = BoardColorPalette.BrushOrFallback(picked, TagColorPalette.Default);
            }

            SchedulePersist(immediate: true);
        };

        var titleBox = new TextBox
        {
            Text = tag.Title,
            MaxLength = DodaluState.MaxTagTitleLength,
            VerticalContentAlignment = VerticalAlignment.Center,
            PlaceholderText = "Tag name"
        };
        titleBox.TextChanged += (_, _) =>
        {
            tag.Title = titleBox.Text?.Trim() ?? "";
            SchedulePersist();
        };

        var visibility = CreateIconButton(
            tag.ShowOnCards ? EyeIconPath : EyeOffIconPath,
            tag.ShowOnCards ? "Hide tag on cards" : "Show tag on cards",
            32);
        if (!tag.ShowOnCards)
        {
            visibility.Opacity = 0.55;
        }

        visibility.Click += (_, _) =>
        {
            tag.ShowOnCards = !tag.ShowOnCards;
            RebuildList();
            SchedulePersist(immediate: true);
        };

        var delete = CreateIconButton(TrashIconPath, "Delete tag", 32);
        delete.Click += async (_, _) =>
        {
            if (!await ConfirmDeleteIfUsedAsync(tag, delete))
            {
                return;
            }

            _tags.Remove(tag);
            RebuildList();
            SchedulePersist(immediate: true);
        };

        var grip = new Border
        {
            Width = 28,
            Height = 32,
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            VerticalAlignment = VerticalAlignment.Center,
            Focusable = true,
            Child = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(GripBarIconPath),
                Fill = MutedBrush(),
                Width = 14,
                Height = 12,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        ToolTip.SetTip(grip, "Drag to reorder (Ctrl+↑/↓)");
        grip.KeyDown += (_, args) =>
        {
            if (!args.KeyModifiers.HasFlag(KeyModifiers.Control)
                && !args.KeyModifiers.HasFlag(KeyModifiers.Meta))
            {
                return;
            }

            var delta = args.Key switch
            {
                Key.Up => -1,
                Key.Down => 1,
                _ => 0
            };
            if (delta == 0)
            {
                return;
            }

            if (TryMoveTag(tag.Id, delta))
            {
                args.Handled = true;
                RebuildList();
                SchedulePersist(immediate: true);
                FocusTagGrip(tag.Id);
            }
        };

        var row = new Border
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 1),
            Tag = tag.Id,
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto"),
                ColumnSpacing = 8,
                Children =
                {
                    grip,
                    colorButton.WithGridColumn(1),
                    titleBox.WithGridColumn(2),
                    visibility.WithGridColumn(3),
                    delete.WithGridColumn(4)
                }
            }
        };

        WireTagDragSource(grip, tag.Id, row);
        return row;
    }

    private void WireTagDragSource(Control handle, string tagId, Border row)
    {
        handle.PointerPressed += (_, args) =>
        {
            if (args.Handled || !args.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            {
                return;
            }

            // Capture on this dialog so parent ScrollViewers cannot steal the gesture.
            ClearTagDrag(resetOpacity: true);
            _tagDragId = tagId;
            _tagDragRow = row;
            _tagDragStart = args.GetPosition(this);
            _tagDragPastThreshold = false;
            _tagDropInsertIndex = null;
            args.Pointer.Capture(this);
            args.Handled = true;
        };
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_tagDragId is null || _tagDragStart is null)
        {
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            ClearTagDrag(resetOpacity: true);
            return;
        }

        var position = e.GetPosition(this);
        var delta = position - _tagDragStart.Value;
        if (!_tagDragPastThreshold && (Math.Abs(delta.X) > 6 || Math.Abs(delta.Y) > 6))
        {
            _tagDragPastThreshold = true;
            if (_tagDragRow is not null)
            {
                _tagDragRow.Opacity = 0.4;
                _tagDragRow.Cursor = new Cursor(StandardCursorType.DragMove);
            }
        }

        if (!_tagDragPastThreshold)
        {
            return;
        }

        e.Handled = true;
        UpdateTagDropTarget(e.GetPosition(_tagList));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_tagDragId is null)
        {
            return;
        }

        var draggedId = _tagDragId;
        var pastThreshold = _tagDragPastThreshold;
        var insertIndex = _tagDropInsertIndex;
        ClearTagDrag(resetOpacity: true);
        if (ReferenceEquals(e.Pointer.Captured, this))
        {
            e.Pointer.Capture(null);
        }

        e.Handled = true;
        if (!pastThreshold || insertIndex is null)
        {
            return;
        }

        if (!TryReorderTagToIndex(draggedId, insertIndex.Value))
        {
            return;
        }

        RebuildList();
        SchedulePersist(immediate: true);
        FocusTagGrip(draggedId);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        ClearTagDrag(resetOpacity: true);
    }

    private void UpdateTagDropTarget(Point positionInList)
    {
        var rows = _tagList.Children.OfType<Border>()
            .Where(row => row.Tag is string)
            .ToList();
        if (rows.Count == 0)
        {
            _tagDropInsertIndex = null;
            ClearTagDropHighlight();
            return;
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var topLeft = row.TranslatePoint(new Point(0, 0), _tagList) ?? default;
            var midY = topLeft.Y + (row.Bounds.Height / 2);
            if (positionInList.Y < midY)
            {
                _tagDropInsertIndex = i;
                SetTagDropHighlight(row, insertBefore: true);
                return;
            }
        }

        _tagDropInsertIndex = rows.Count;
        SetTagDropHighlight(rows[^1], insertBefore: false);
    }

    private void ClearTagDrag(bool resetOpacity)
    {
        if (resetOpacity && _tagDragRow is not null)
        {
            _tagDragRow.Opacity = 1;
            _tagDragRow.Cursor = Cursor.Default;
        }

        _tagDragId = null;
        _tagDragStart = null;
        _tagDragPastThreshold = false;
        _tagDragRow = null;
        _tagDropInsertIndex = null;
        ClearTagDropHighlight();
    }

    private bool TryReorderTagToIndex(string draggedId, int insertIndex)
    {
        var from = _tags.FindIndex(tag =>
            string.Equals(tag.Id, draggedId, StringComparison.OrdinalIgnoreCase));
        if (from < 0)
        {
            return false;
        }

        var to = Math.Clamp(insertIndex, 0, _tags.Count);
        if (to > from)
        {
            to--;
        }

        if (to == from)
        {
            return false;
        }

        var item = _tags[from];
        _tags.RemoveAt(from);
        _tags.Insert(to, item);
        return true;
    }

    private bool TryMoveTag(string tagId, int delta)
    {
        var index = _tags.FindIndex(tag =>
            string.Equals(tag.Id, tagId, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return false;
        }

        var target = index + delta;
        if (target < 0 || target >= _tags.Count)
        {
            return false;
        }

        var item = _tags[index];
        _tags.RemoveAt(index);
        _tags.Insert(target, item);
        return true;
    }

    private void FocusTagGrip(string tagId)
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                foreach (var row in _tagList.Children.OfType<Border>())
                {
                    if (!string.Equals(row.Tag as string, tagId, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (row.Child is Grid grid)
                    {
                        grid.Children.OfType<Border>().FirstOrDefault()?.Focus();
                    }

                    break;
                }
            },
            DispatcherPriority.Input);
    }

    private void SetTagDropHighlight(Border row, bool insertBefore)
    {
        if (!ReferenceEquals(_tagDropHighlight, row))
        {
            ClearTagDropHighlight();
            _tagDropHighlight = row;
        }

        row.BorderBrush = new SolidColorBrush(Color.Parse("#4c8bf5"));
        row.BorderThickness = insertBefore
            ? new Thickness(0, 2, 0, 0)
            : new Thickness(0, 0, 0, 2);
    }

    private void ClearTagDropHighlight()
    {
        if (_tagDropHighlight is not null)
        {
            _tagDropHighlight.BorderBrush = null;
            _tagDropHighlight.BorderThickness = new Thickness(0);
            _tagDropHighlight = null;
        }
    }

    private async Task<bool> ConfirmDeleteIfUsedAsync(TagDraft tag, Control launcher)
    {
        if (!_tagUsageById.TryGetValue(tag.Id, out var cardCount) || cardCount <= 0)
        {
            return true;
        }

        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return false;
        }

        var title = string.IsNullOrWhiteSpace(tag.Title) ? tag.Id : tag.Title.Trim();
        _session?.SetLightDismissEnabled(false);
        try
        {
            return await ConfirmDialog.ShowAsync(
                owner,
                "Delete tag?",
                $"If you delete the {title} tag, it will be removed from {cardCount} cards. Are you sure?",
                "Delete",
                "Cancel",
                DialogPlacementMode.NearLauncher,
                launcher);
        }
        finally
        {
            _session?.SetLightDismissEnabled(true);
        }
    }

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
            var catalog = BuildResult();
            var signature = BuildSignature(catalog);
            if (string.Equals(signature, _lastPersistedSignature, StringComparison.Ordinal))
            {
                return;
            }

            await _persistAsync(catalog);
            _lastPersistedSignature = signature;
        }
        finally
        {
            _persistGate.Release();
        }
    }

    private IReadOnlyList<TagDefinition> BuildResult()
    {
        var result = new List<TagDefinition>();
        var seenTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in _tags)
        {
            var title = tag.Title.Trim();
            if (string.IsNullOrWhiteSpace(title) || !seenTitles.Add(title))
            {
                continue;
            }

            result.Add(new TagDefinition
            {
                Id = tag.Id,
                Title = DodaluBoardRules.Truncate(title, DodaluState.MaxTagTitleLength),
                Color = DodaluBoardRules.NormalizeColor(tag.Color, TagColorPalette.Default),
                ShowOnCards = tag.ShowOnCards ? null : false
            });
        }

        return result;
    }

    private static string BuildSignature(IReadOnlyList<TagDefinition> tags) =>
        string.Join(
            '\u001e',
            tags.Select(tag =>
                $"{tag.Id}\u001f{tag.Title}\u001f{tag.Color}\u001f{(tag.ShowsOnCards ? "1" : "0")}"));

    private void ApplyThemeBrushes()
    {
        if (_titleBlock.IsVisible)
        {
            _dialogRoot.Background = SurfaceBrush();
            _dialogRoot.BorderBrush = DividerBrush();
        }

        _newTagColorButton.BorderBrush = DividerBrush();
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private IBrush SurfaceBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));

    private IBrush MutedBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#a8b1bf" : "#667085"));

    private IBrush DividerBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#566173" : "#cfd6e1"));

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

    private static Button CreateIconButton(string path, string tooltip, double size)
    {
        var button = new Button
        {
            Width = size,
            MinWidth = size,
            Height = size,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        ConfigureIconButton(button, path, tooltip);
        return button;
    }

    private static void ConfigureIconButton(Button button, string path, string tooltip)
    {
        button.Content = new PathIcon
        {
            Data = Geometry.Parse(path),
            Width = 16,
            Height = 16,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(button, tooltip);
    }

    /// <summary>
    /// Opens manage-tags as a light-dismiss popup. Changes persist live; returns the final catalog on dismiss.
    /// </summary>
    public static async Task<IReadOnlyList<TagDefinition>> ShowLiveAsync(
        Window owner,
        IEnumerable<TagDefinition> tags,
        Control? launcher,
        Func<IReadOnlyList<TagDefinition>, Task> persistAsync,
        IReadOnlyDictionary<string, int>? tagUsageById = null)
    {
        var dialog = new ManageTagsDialog(tags, tagUsageById, persistAsync, embedded: false);
        var session = LightDismissPopupHelper.ShowNearAsync(
            owner,
            launcher,
            dialog,
            dismissResult: false,
            minWidth: 420,
            minHeight: 280);
        dialog._session = session;
        await session.Task;
        await dialog.FlushPersistAsync();
        return dialog.BuildResult();
    }

    private sealed class TagDraft(string id, string title, string color, bool showOnCards)
    {
        public string Id { get; } = id;
        public string Title { get; set; } = title;
        public string Color { get; set; } = color;
        public bool ShowOnCards { get; set; } = showOnCards;
    }

    private const string TrashIconPath =
        "M6 19 C6 20.1 6.9 21 8 21 H16 C17.1 21 18 20.1 18 19 V7 H6 V19 Z M19 4 H15.5 L14.5 3 H9.5 L8.5 4 H5 V6 H19 V4 Z";

    private const string PlusIconPath =
        "M19 13 H13 V19 H11 V13 H5 V11 H11 V5 H13 V11 H19 V13 Z";

    private const string GripBarIconPath =
        "M2 2 H22 V4 H2 Z M2 7 H22 V9 H2 Z M2 12 H22 V14 H2 Z";

    private const string EyeIconPath =
        "M12 4.5 C7 4.5 2.73 7.61 1 12 C2.73 16.39 7 19.5 12 19.5 S21.27 16.39 23 12 C21.27 7.61 17 4.5 12 4.5 Z M12 17 C9.24 17 7 14.76 7 12 S9.24 7 12 7 S17 9.24 17 12 S14.76 17 12 17 Z M12 9 C10.34 9 9 10.34 9 12 S10.34 15 12 15 S15 13.66 15 12 S13.66 9 12 9 Z";

    private const string EyeOffIconPath =
        "M12 7 C14.76 7 17 9.24 17 12 C17 12.65 16.87 13.26 16.64 13.83 L19.56 16.75 C21.07 15.49 22.26 13.86 22.99 12 C21.26 7.61 17 4.5 12 4.5 C10.6 4.5 9.26 4.75 8.02 5.2 L10.18 7.36 C10.74 7.13 11.35 7 12 7 Z M2 4.27 L4.28 6.55 L4.74 7.01 C3.08 8.3 1.78 10.02 1 12 C2.73 16.39 7 19.5 12 19.5 C13.55 19.5 15.03 19.2 16.38 18.66 L16.8 19.08 L19.73 22 L21 20.73 L3.27 3 L2 4.27 Z M7.53 9.8 L9.08 11.35 C9.03 11.56 9 11.78 9 12 C9 13.66 10.34 15 12 15 C12.22 15 12.44 14.97 12.65 14.92 L14.2 16.47 C13.53 16.8 12.79 17 12 17 C9.24 17 7 14.76 7 12 C7 11.21 7.2 10.47 7.53 9.8 Z M11.84 9.02 L15 12.18 L15.02 12.02 C15.02 10.36 13.68 9.02 12.02 9.02 L11.84 9.02 Z";
}
