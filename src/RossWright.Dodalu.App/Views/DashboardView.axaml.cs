using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RossWright;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class DashboardView : UserControl
{
    private const string CardDragPrefix = "dodalu-card:";
    private const string ColumnDragPrefix = "dodalu-column:";
    private const int ArchivedColumnWidthUnits = 2;
    private const string ArchivedColumnBackground = "#5a5a5a";
    internal const string ArchivedStageId = "__archived__";
    private const double ColumnWidth = 270;
    private const double ColumnStackInnerWidth = 246;
    private const double ColumnStackSpacing = 10;
    /// <summary>Matches <c>Board</c> <c>Spacing</c> in DashboardView.axaml (gap between columns).</summary>
    private const double BoardColumnGap = 16;
    /// <summary>Collapsed stage strip width in pixels.</summary>
    private const double CollapsedColumnWidth = 50;
    private static readonly Cursor ColumnResizeCursor = new(StandardCursorType.SizeWestEast);

    private readonly Border _boardBackgroundLayer;
    private readonly TiledWallpaperControl _tiledWallpaperHost;
    private readonly Image _wallpaperImage;
    private readonly ContentControl _archivedColumnHost;
    private readonly Button _archiveIconButton;
    private readonly ScrollViewer _boardScroll;
    private readonly StackPanel _board;
    private readonly Border _dragGhostHost;
    private readonly Image _dragGhostImage;
    private readonly Border _cardDropIndicator;
    private readonly Canvas _dragGhostLayer;
    private readonly BoardWallpaperService _wallpapers = new();
    private string? _projectRoot;
    private DodaluState? _state;
    private DodaluWorkFile _workFile = DodaluWorkFile.CreateEmpty();
    private IReadOnlyDictionary<string, IReadOnlyList<CardNote>> _notesByCardId =
        new Dictionary<string, IReadOnlyList<CardNote>>(StringComparer.OrdinalIgnoreCase);
    private BoardAppearance? _appearanceOverride;
    private bool _isBoardEditing;
    private readonly List<string> _selectedCardIds = [];
    private readonly CardClipboardUiService _cardClipboardUi = new();
    private readonly DispatcherTimer _foreignCardDragTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private bool _ownCardDragActive;
    private string? _foreignGhostPathLoaded;
    private string? _lastSelectedCardId;
    /// <summary>Work card currently shown in the sole-selection expanded read view.</summary>
    private string? _renderedExpandedCardId;
    private bool _archivedColumnCollapsed = true;
    private string? _textSearchQuery;
    private bool _textSearchIncludeDocs;
    private HashSet<string>? _textSearchDocMatches;
    private Point? _dragStart;
    private string? _dragPayload;
    private PointerPressedEventArgs? _dragPressArgs;
    private Control? _dragSourceVisual;
    private double _dragGhostOpacity = 1;
    private string? _cardDropStageId;
    private string? _cardDropBeforeCardId;
    private string? _openBucketId;
    private string? _cardDropBucketId;
    private TextBox? _inlineTitleEditBox;
    private Action? _commitInlineTitleEdit;
    private readonly HashSet<string> _collapsedStageIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, StageTagFilter> _stageTagFilters = new(StringComparer.OrdinalIgnoreCase);
    private StageTagFilter? _boardTagFilter;
    private bool _tagFilterRenderPending;
    private Popup? _tagFilterPopup;
    private string? _columnResizeStageId;
    private bool _columnResizeRightEdge;
    private double _columnResizeStartX;
    private int _columnResizeStartWidth;
    private int _columnResizePreviewWidth;
    private string? _keyboardFocusCardId;
    private string? _keyboardFocusStageId;
    /// <summary>
    /// Sticky: yellow stage focus chrome only after Tab/arrow focus, not pointer
    /// or programmatic restore after a pointer collapse.
    /// </summary>
    private bool _stageFocusChromeFromKeyboard;

    public DashboardView()
    {
        AvaloniaXamlLoader.Load(this);
        _boardBackgroundLayer = this.FindControl<Border>("BoardBackgroundLayer")!;
        _tiledWallpaperHost = this.FindControl<TiledWallpaperControl>("TiledWallpaperHost")!;
        _wallpaperImage = this.FindControl<Image>("WallpaperImage")!;
        _archivedColumnHost = this.FindControl<ContentControl>("ArchivedColumnHost")!;
        _archiveIconButton = this.FindControl<Button>("ArchiveIconButton")!;
        ConfigureArchiveIconButton();
        _boardScroll = this.FindControl<ScrollViewer>("BoardScroll")!;
        _board = this.FindControl<StackPanel>("Board")!;
        _dragGhostHost = this.FindControl<Border>("DragGhostHost")!;
        _dragGhostImage = this.FindControl<Image>("DragGhostImage")!;
        _cardDropIndicator = this.FindControl<Border>("CardDropIndicator")!;
        _dragGhostLayer = this.FindControl<Canvas>("DragGhostLayer")!;
        AttachedToVisualTree += (_, _) => RenderBoard();
        ActualThemeVariantChanged += (_, _) => RenderBoard();

        AddHandler(DragDrop.DragOverEvent, OnBoardDragOver, handledEventsToo: true);
        AddHandler(DragDrop.DropEvent, OnBoardDrop, handledEventsToo: true);
        AddHandler(DragDrop.DragLeaveEvent, OnBoardDragLeave, handledEventsToo: true);
        DragDrop.SetAllowDrop(this, true);
        _foreignCardDragTimer.Tick += (_, _) => PollForeignCardDrag();
        AttachedToVisualTree += (_, _) => _foreignCardDragTimer.Start();
        DetachedFromVisualTree += (_, _) =>
        {
            _foreignCardDragTimer.Stop();
            HideForeignDragChrome();
        };
        AddHandler(
            InputElement.PointerPressedEvent,
            OnBoardPointerPressedClearSelection,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        AddHandler(InputElement.PointerPressedEvent, OnInlineTitleEditPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(InputElement.PointerMovedEvent, OnColumnWidthResizePointerMoved, RoutingStrategies.Tunnel);
        AddHandler(InputElement.PointerReleasedEvent, OnColumnWidthResizePointerReleased, RoutingStrategies.Tunnel);
        AddHandler(InputElement.PointerCaptureLostEvent, OnColumnWidthResizePointerCaptureLost, RoutingStrategies.Tunnel);
        AddHandler(InputElement.KeyDownEvent, OnKeyboardNavigate, RoutingStrategies.Tunnel);
    }

    private void OnKeyboardNavigate(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !e.Handled)
        {
            // Soft-modals dismiss first (window tunnel). Then close a bucket split,
            // then clear card selection and park keyboard focus so stage action
            // chrome is not stuck open.
            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            if (KeyboardFocusNavigation.IsTypingSurface(focused))
            {
                return;
            }

            if (_openBucketId is not null)
            {
                CloseOpenBucket();
                e.Handled = true;
                return;
            }

            var cleared = false;
            if (HasCardSelection)
            {
                ClearCardSelection();
                cleared = true;
            }

            if (TryClearBoardKeyboardFocus())
            {
                cleared = true;
            }

            if (cleared)
            {
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Tab && TryHandleStageCardTab(e))
        {
            return;
        }

        if (TryHandleStageSelectAll(e))
        {
            return;
        }

        if (TryHandleCardMultiSelect(e))
        {
            return;
        }

        if (TryHandleCardKeyboardReorder(e))
        {
            return;
        }

        KeyboardFocusNavigation.TryHandleArrowKey(this, e, IsBoardSurfaceTarget);
    }

    /// <summary>
    /// Ctrl+↑/↓ reorders the focused card among siblings in the same stage or bucket.
    /// Uses catalog sibling order (index), matching drag drop within a parent.
    /// </summary>
    private bool TryHandleCardKeyboardReorder(KeyEventArgs e)
    {
        if (_state is null || _isBoardEditing || e.Handled)
        {
            return false;
        }

        if (e.Key is not (Key.Up or Key.Down))
        {
            return false;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl)
        {
            return false;
        }

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        if (focused is null
            || KeyboardFocusNavigation.IsTypingSurface(focused as IInputElement)
            || LightDismissPopupHelper.IsInsideOpenSoftModal(focused))
        {
            return false;
        }

        if (focused is not Border border
            || !border.Classes.Contains("dodalu-card")
            || border.Tag is not string cardId)
        {
            return false;
        }

        var card = _state.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, cardId, StringComparison.OrdinalIgnoreCase));
        if (card is null || card.IsArchived || card.Parent is null)
        {
            return false;
        }

        var siblings = GetReorderSiblings(card).ToList();
        var index = siblings.FindIndex(item =>
            string.Equals(item.Id, card.Id, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return false;
        }

        var delta = e.Key == Key.Up ? -1 : 1;
        var targetIndex = index + delta;
        if (targetIndex < 0 || targetIndex >= siblings.Count)
        {
            e.Handled = true;
            return true;
        }

        // Insert before the neighbor when moving up; when moving down, insert before
        // the card after that neighbor (null = append).
        string? beforeCardId;
        if (delta < 0)
        {
            beforeCardId = siblings[targetIndex].Id;
        }
        else if (targetIndex + 1 < siblings.Count)
        {
            beforeCardId = siblings[targetIndex + 1].Id;
        }
        else
        {
            beforeCardId = null;
        }

        var parent = card.Parent;
        string targetStage;
        string? targetBucketId = null;
        if (string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            targetBucketId = parent.Id;
            targetStage = DodaluBoardRules.GetParentStageId(_state, card);
        }
        else
        {
            targetStage = parent.Id;
        }

        if (string.IsNullOrWhiteSpace(targetStage))
        {
            return false;
        }

        _keyboardFocusCardId = card.Id;
        MoveCardStageRequested?.Invoke(
            this,
            new CardStageMoveRequest(
                card,
                targetStage,
                beforeCardId,
                InsertAtPosition: true,
                TargetBucketId: targetBucketId));
        e.Handled = true;
        return true;
    }

    private IReadOnlyList<CardRecord> GetReorderSiblings(CardRecord card)
    {
        if (_state is null || card.Parent is null)
        {
            return [];
        }

        var parent = card.Parent;
        if (string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            return SortStageCards(DodaluBoardRules.ActiveChildren(_state, parent.Id));
        }

        var stageId = parent.Id;
        var topLevel = _state.Cards
            .Where(candidate =>
                !candidate.IsArchived
                && DodaluBoardRules.IsTopLevelInStage(candidate, stageId));
        return FilterStageCards(stageId, SortStageCards(topLevel));
    }

    /// <summary>
    /// Clears keyboard focus on the board (cards, stage headers, header action
    /// buttons) so hover-reveal chrome is not pinned open after Tab/arrows.
    /// </summary>
    private bool TryClearBoardKeyboardFocus()
    {
        var focusManager = TopLevel.GetTopLevel(this)?.FocusManager;
        var focused = focusManager?.GetFocusedElement() as Visual;
        if (focused is null)
        {
            return false;
        }

        if (!ReferenceEquals(focused, this) && !this.IsVisualAncestorOf(focused))
        {
            return false;
        }

        if (LightDismissPopupHelper.IsInsideOpenSoftModal(focused))
        {
            return false;
        }

        _keyboardFocusCardId = null;
        _keyboardFocusStageId = null;
        _stageFocusChromeFromKeyboard = false;
        focusManager!.Focus(null);
        return true;
    }

    private static bool IsBoardSurfaceTarget(Control control) =>
        control.Classes.Contains("dodalu-card")
        || control.Classes.Contains("dodalu-ghost-add")
        || control.Classes.Contains(KeyboardFocusNavigation.TargetClass);

    /// <summary>
    /// Tab through cards in a stage left-to-right, top-to-bottom (by position),
    /// with the ghost add control last. Leaves the stage when Tab would walk off
    /// either end so focus can move to the next column/chrome.
    /// </summary>
    private bool TryHandleStageCardTab(KeyEventArgs e)
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        if (focused is null)
        {
            return false;
        }

        var column = FindContainingStageColumn(focused);
        if (column is null)
        {
            return false;
        }

        var targets = CollectStageCardTabTargets(column);
        if (targets.Count == 0)
        {
            return false;
        }

        var current = -1;
        for (var i = 0; i < targets.Count; i++)
        {
            if (ReferenceEquals(targets[i], focused)
                || targets[i].IsVisualAncestorOf(focused))
            {
                current = i;
                break;
            }
        }

        if (current < 0)
        {
            return false;
        }

        var forward = !e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var next = forward ? current + 1 : current - 1;
        if (next < 0 || next >= targets.Count)
        {
            return false;
        }

        targets[next].Focus();
        targets[next].BringIntoView();
        e.Handled = true;
        return true;
    }

    private static Border? FindContainingStageColumn(Visual? visual)
    {
        for (var current = visual; current is not null; current = current.GetVisualParent())
        {
            if (current is Border border
                && border.Classes.Contains("dodalu-column")
                && !border.Classes.Contains("dodalu-archived-column"))
            {
                return border;
            }

            if (current is Border pane && pane.Classes.Contains("dodalu-bucket-pane"))
            {
                return pane;
            }
        }

        return null;
    }

    private static List<Control> CollectStageCardTabTargets(Control column)
    {
        var cards = new List<Control>();
        Control? ghost = null;
        foreach (var control in column.GetVisualDescendants().OfType<Control>())
        {
            if (!control.IsVisible || !control.IsEnabled || !control.Focusable)
            {
                continue;
            }

            if (control.Classes.Contains("dodalu-ghost-add"))
            {
                ghost = control;
                continue;
            }

            if (control.Classes.Contains("dodalu-card"))
            {
                cards.Add(control);
            }
        }

        cards.Sort((left, right) =>
        {
            var leftOrigin = left.TranslatePoint(new Point(0, 0), column) ?? default;
            var rightOrigin = right.TranslatePoint(new Point(0, 0), column) ?? default;
            var byY = leftOrigin.Y.CompareTo(rightOrigin.Y);
            return byY != 0 ? byY : leftOrigin.X.CompareTo(rightOrigin.X);
        });

        if (ghost is not null)
        {
            cards.Add(ghost);
        }

        return cards;
    }

    /// <summary>
    /// Ctrl/Cmd+A selects every visible top-level card in the focused stage.
    /// Ctrl/Cmd+Shift+A adds those cards to the current selection.
    /// </summary>
    private bool TryHandleStageSelectAll(KeyEventArgs e)
    {
        if (_state is null || _isBoardEditing || e.Handled || e.Key != Key.A)
        {
            return false;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl)
        {
            return false;
        }

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (KeyboardFocusNavigation.IsTypingSurface(focused))
        {
            return false;
        }

        if (ResolveFocusedStageId(focused as Visual) is not { } stageId)
        {
            return false;
        }

        var add = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (!SelectCardsInStage(stageId, addToSelection: add))
        {
            return false;
        }

        e.Handled = true;
        return true;
    }

    private string? ResolveFocusedStageId(Visual? focused)
    {
        if (focused is Control control
            && control.Classes.Contains(KeyboardFocusNavigation.TargetClass)
            && !control.Classes.Contains("dodalu-card")
            && control.Tag is string stageTag
            && !string.IsNullOrWhiteSpace(stageTag))
        {
            return stageTag;
        }

        if (FindContainingStageColumn(focused) is { } column
            && column.Tag is string columnStage
            && !column.Classes.Contains("dodalu-archived-column"))
        {
            return columnStage;
        }

        if (focused is Border border
            && border.Classes.Contains("dodalu-card")
            && border.Tag is string cardId
            && TryGetLiveCard(cardId, out var card)
            && card is not null)
        {
            return DodaluBoardRules.GetParentStageId(_state!, card);
        }

        return string.IsNullOrWhiteSpace(_keyboardFocusStageId) ? null : _keyboardFocusStageId;
    }

    private bool TryHandleCardMultiSelect(KeyEventArgs e)
    {
        if (!KeyboardFocusNavigation.IsActivateKey(e.Key))
        {
            return false;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl)
        {
            return false;
        }

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is not Border border
            || !border.Classes.Contains("dodalu-card")
            || border.Tag is not string cardId)
        {
            return false;
        }

        ToggleCardSelection(cardId);
        e.Handled = true;
        return true;
    }

    public void FocusDefaultTarget()
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_keyboardFocusCardId is { } cardId && FindCardControl(cardId) is { } card)
                {
                    card.Focus();
                    card.BringIntoView();
                    return;
                }

                if (_keyboardFocusStageId is { } stageId && FindKeyboardStageTarget(stageId) is { } stage)
                {
                    stage.Focus();
                    stage.BringIntoView();
                }
            },
            DispatcherPriority.Loaded);
    }

    private Control? FindKeyboardStageTarget(string stageId) =>
        this.GetVisualDescendants()
            .OfType<Control>()
            .FirstOrDefault(control =>
                control.Classes.Contains(KeyboardFocusNavigation.TargetClass)
                && control.Tag is string id
                && string.Equals(id, stageId, StringComparison.OrdinalIgnoreCase)
                && !control.Classes.Contains("dodalu-card"));

    public event EventHandler<CardRecord>? CardRequested;
    public event EventHandler<CardEditLaunchRequest>? EditCardRequested;
    public event EventHandler<CardRecord>? RemoveCardRequested;
    public event EventHandler<CardRecord>? DeleteArchivedCardRequested;
    public event EventHandler<Control?>? DeleteAllArchivedCardsRequested;
    public event EventHandler<CreateCardLaunchRequest>? CreateCardRequested;
    public event EventHandler<CreateCardLaunchRequest>? CreateBucketRequested;
    public event EventHandler<PutCardsInBucketLaunchRequest>? PutCardsInBucketRequested;
    public event EventHandler<CreateCardInBucketLaunchRequest>? CreateCardInBucketRequested;
    public event EventHandler<CardStageMoveRequest>? MoveCardStageRequested;
    public event EventHandler<CardFilesDropRequest>? CardFilesDropped;
    public event EventHandler<MoveVisibleCardsRequest>? MoveVisibleCardsRequested;
    public event EventHandler<DeleteVisibleCardsRequest>? DeleteVisibleCardsRequested;
    public event EventHandler<SelectedCardsTagAdjustRequest>? AdjustSelectedCardTagsRequested;
    public event EventHandler<CardClipboardRequest>? CardClipboardCutRequested;
    public event EventHandler<CardClipboardRequest>? CardClipboardCopyRequested;
    public event EventHandler<CardClipboardPasteRequest>? CardClipboardPasteRequested;
    public event EventHandler<CardClipboardCopyToRequest>? CardClipboardCopyToRequested;
    public event EventHandler<OtherBoardsCopyToMenuEventArgs>? OtherBoardsCopyToSubmenuOpening;
    public event EventHandler<CardClipboardDropRequest>? CardClipboardDropRequested;
    public event EventHandler? CardSelectionChanged;
    public event EventHandler<Control?>? AddColumnRequested;
    public event EventHandler<ColumnEditLaunchRequest>? UpdateColumnRequested;
    public event EventHandler<StageTitleChangedRequest>? ColumnTitleChangedRequested;
    public event EventHandler<StageWidthChangedRequest>? ColumnWidthChangedRequested;
    public event EventHandler<IReadOnlyList<StageDefinition>>? ReorderColumnsRequested;
    public event EventHandler<string>? MoveColumnLeftRequested;
    public event EventHandler<string>? MoveColumnRightRequested;
    public event EventHandler<IReadOnlyList<string>>? CollapsedStagesChanged;
    public event EventHandler<bool>? ArchivedColumnCollapsedChanged;
    public event EventHandler<Control?>? ManageTagsRequested;
    public event EventHandler? BoardTagFilterChanged;
    public event EventHandler<AddWorkLaunchRequest>? AddWorkRequested;

    /// <summary>Adds a note on the expanded card face. Returns the card's notes after the write.</summary>
    public Func<string, string, Task<IReadOnlyList<CardNote>>>? AddCardNoteAsync { get; set; }

    /// <summary>When true, Archived docks as a right-edge strip (default).</summary>
    public bool ArchivedColumnCollapsed
    {
        get => _archivedColumnCollapsed;
        set
        {
            if (_archivedColumnCollapsed == value)
            {
                return;
            }

            _archivedColumnCollapsed = value;
            RenderBoard();
        }
    }

    public void SetTextSearch(string? query, bool includeDocs, IReadOnlySet<string>? docMatchCardIds)
    {
        var normalized = BoardTextSearch.NormalizeQuery(query);
        HashSet<string>? docs = null;
        if (includeDocs && docMatchCardIds is not null)
        {
            docs = new HashSet<string>(docMatchCardIds, StringComparer.OrdinalIgnoreCase);
        }

        var queryChanged = !string.Equals(_textSearchQuery, normalized, StringComparison.Ordinal);
        var docsFlagChanged = _textSearchIncludeDocs != includeDocs;
        var docsSetChanged = !SameStringSet(_textSearchDocMatches, docs);
        if (!queryChanged && !docsFlagChanged && !docsSetChanged)
        {
            return;
        }

        _textSearchQuery = string.IsNullOrEmpty(normalized) ? null : normalized;
        _textSearchIncludeDocs = includeDocs && _textSearchQuery is not null;
        _textSearchDocMatches = _textSearchIncludeDocs ? docs : null;
        RenderBoard();
    }

    public void ClearTextSearch() => SetTextSearch(null, includeDocs: false, docMatchCardIds: null);

    public bool HasTextSearch => BoardTextSearch.HasQuery(_textSearchQuery);

    private static bool SameStringSet(HashSet<string>? left, HashSet<string>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        return left.SetEquals(right);
    }

    public bool IsBoardEditing
    {
        get => _isBoardEditing;
        set
        {
            if (_isBoardEditing == value)
            {
                return;
            }

            _isBoardEditing = value;
            RenderBoard();
        }
    }

    public DodaluState? BoardState => _state;

    public DodaluWorkFile WorkFile => _workFile;

    public void SetBoard(string projectRoot, DodaluState state, DodaluWorkFile? workFile = null)
    {
        if (!string.Equals(_projectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            _openBucketId = null;
        }

        _projectRoot = projectRoot;
        _state = state;
        if (workFile is not null)
        {
            _workFile = workFile;
        }

        _appearanceOverride = null;
        PruneCollapsedStages();
        PruneOpenBucket();
        RenderBoard();
    }

    /// <summary>
    /// The file on disk now matches <paramref name="state"/>. Keep the live appearance
    /// preview, but remember this state so a later reload is not treated as external.
    /// </summary>
    public void RememberPersistedState(DodaluState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _state = state;
    }

    public void SetWorkFile(DodaluWorkFile workFile)
    {
        _workFile = workFile ?? DodaluWorkFile.CreateEmpty();
        RenderBoard();
    }

    public void SetCardNotes(
        IReadOnlyDictionary<string, IReadOnlyList<CardNote>>? notesByCardId,
        bool rebuildExpanded = true)
    {
        _notesByCardId = notesByCardId
            ?? new Dictionary<string, IReadOnlyList<CardNote>>(StringComparer.OrdinalIgnoreCase);
        if (!rebuildExpanded)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(_renderedExpandedCardId))
        {
            RebuildCardFace(_renderedExpandedCardId);
            return;
        }

        RenderBoard();
    }

    public Control? FindCardControl(string cardId)
    {
        if (string.IsNullOrWhiteSpace(cardId))
        {
            return null;
        }

        return this.GetVisualDescendants()
            .OfType<Control>()
            .FirstOrDefault(control =>
                control.Classes.Contains("dodalu-card")
                && control.Tag is string id
                && string.Equals(id, cardId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// After a board refresh, wait for layout, scroll the card into view, and return a
    /// launcher with real bounds so the edit popup anchors to the card (not the window corner).
    /// </summary>
    public async Task<Control?> PrepareCardEditLauncherAsync(string cardId)
    {
        if (string.IsNullOrWhiteSpace(cardId))
        {
            return null;
        }

        for (var attempt = 0; attempt < 4; attempt++)
        {
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Loaded);
            var control = FindCardControl(cardId);
            if (control is null)
            {
                continue;
            }

            control.BringIntoView();
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Loaded);
            control = FindCardControl(cardId);
            if (control is not null
                && control.IsVisible
                && control.Bounds.Width > 0
                && control.Bounds.Height > 0
                && TopLevel.GetTopLevel(control) is not null)
            {
                return control;
            }
        }

        return FindCardControl(cardId);
    }

    /// <summary>
    /// After a board refresh, wait for layout and return a compact stage control
    /// (column header when available) suitable as a live stage-edit popup launcher.
    /// Prefer the header over the full column so popup MaxHeight is not collapsed.
    /// </summary>
    public async Task<Control?> PrepareColumnEditLauncherAsync(string stageId)
    {
        if (string.IsNullOrWhiteSpace(stageId))
        {
            return null;
        }

        for (var attempt = 0; attempt < 4; attempt++)
        {
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Loaded);
            var control = FindColumnEditLauncher(stageId);
            if (control is null)
            {
                continue;
            }

            control.BringIntoView();
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Loaded);
            control = FindColumnEditLauncher(stageId);
            if (control is not null
                && control.IsVisible
                && control.Bounds.Width > 0
                && control.Bounds.Height > 0
                && TopLevel.GetTopLevel(control) is not null)
            {
                return control;
            }
        }

        return FindColumnEditLauncher(stageId);
    }

    public Control? FindColumnEditLauncher(string stageId)
    {
        var column = FindColumnControl(stageId);
        if (column is null)
        {
            return null;
        }

        var header = column.GetVisualDescendants()
            .OfType<Control>()
            .FirstOrDefault(control => control.Classes.Contains("dodalu-column-header"));
        return header ?? column;
    }

    public Control? FindColumnControl(string stageId)
    {
        if (string.IsNullOrWhiteSpace(stageId))
        {
            return null;
        }

        return this.GetVisualDescendants()
            .OfType<Border>()
            .FirstOrDefault(border =>
                border.Classes.Contains("dodalu-column")
                && border.Tag is string id
                && string.Equals(id, stageId, StringComparison.OrdinalIgnoreCase));
    }

    public void SetCollapsedStages(IEnumerable<string>? stageIds)
    {
        _collapsedStageIds.Clear();
        if (stageIds is not null)
        {
            foreach (var stageId in stageIds)
            {
                if (!string.IsNullOrWhiteSpace(stageId))
                {
                    _collapsedStageIds.Add(stageId.Trim());
                }
            }
        }

        PruneCollapsedStages();
        RenderBoard();
    }

    public IReadOnlyList<string> CollapsedStageIds =>
        _collapsedStageIds.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToArray();

    public void PreviewAppearance(BoardAppearance appearance, string? wallpaperAbsolutePathOverride = null)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        var recard = _appearanceOverride is null
            || !ColorsEqual(_appearanceOverride.CardBackgroundColor, appearance.CardBackgroundColor)
            || !ColorsEqual(_appearanceOverride.CardForegroundColor, appearance.CardForegroundColor)
            || _appearanceOverride.ChangeSelectedCardColors != appearance.ChangeSelectedCardColors
            || !ColorsEqual(_appearanceOverride.SelectionColor, appearance.SelectionColor)
            || !ColorsEqual(_appearanceOverride.SelectionForegroundColor, appearance.SelectionForegroundColor)
            || !ColorsEqual(_appearanceOverride.BucketColor, appearance.BucketColor)
            || !ColorsEqual(_appearanceOverride.BucketForegroundColor, appearance.BucketForegroundColor)
            || !ColorsEqual(_appearanceOverride.BucketCardColor, appearance.BucketCardColor)
            || !ColorsEqual(_appearanceOverride.BucketCardForegroundColor, appearance.BucketCardForegroundColor);
        _appearanceOverride = appearance;
        ApplyBoardAppearance(appearance, wallpaperAbsolutePathOverride);
        RefreshColumnBackgrounds();
        if (recard)
        {
            RenderBoard();
        }
    }

    /// <summary>
    /// Live-updates a column face color without persisting (custom color matrix drag).
    /// </summary>
    public void PreviewStageBackground(string stageId, string? backgroundColor)
    {
        foreach (var column in EnumerateStageColumnFaces())
        {
            if (column.Tag is not string id
                || !string.Equals(id, stageId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            column.Background = BoardColorPalette.BrushOrFallback(
                backgroundColor,
                IsDark ? "#202732" : "#eef2f6",
                EffectiveColumnOpacity);
            return;
        }
    }

    /// <summary>
    /// Apply board JSON under an open live editor without <see cref="RenderBoard"/> —
    /// keeps the edit popup's PlacementTarget alive while updating the card/stage face.
    /// </summary>
    public void ApplyLiveEditPreview(DodaluState state, string? cardId, string? stageId)
    {
        ArgumentNullException.ThrowIfNull(state);
        _state = state;
        var owner = TopLevel.GetTopLevel(this) as Window;
        // Face patch swaps inner controls (edit pencil, etc.). Release PlacementTarget to the
        // window first so Avalonia does not close the soft-modal when those children detach.
        if (owner is not null && !string.IsNullOrWhiteSpace(cardId))
        {
            LightDismissPopupHelper.ReleaseLiveEditorLauncher(owner);
        }

        if (!string.IsNullOrWhiteSpace(cardId))
        {
            var card = state.Cards.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, cardId, StringComparison.OrdinalIgnoreCase));
            if (card is not null)
            {
                PatchLiveCardFace(card);
            }
        }

        if (!string.IsNullOrWhiteSpace(stageId))
        {
            var stage = state.Stages.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, stageId, StringComparison.OrdinalIgnoreCase));
            if (stage is not null)
            {
                PatchLiveStageFace(stage);
            }
        }

        if (owner is not null && !string.IsNullOrWhiteSpace(cardId))
        {
            LightDismissPopupHelper.ReanchorLiveEditor(owner, FindCardControl(cardId));
        }
    }

    private void PatchLiveCardFace(CardRecord card)
    {
        if (FindCardControl(card.Id) is not Border border || border.Child is not Border body)
        {
            return;
        }

        var built = CreateCard(card);
        if (built is not Border builtBorder || builtBorder.Child is not Border builtBody)
        {
            return;
        }

        // Keep the same card Border (popup launcher) and body chrome; swap face content only.
        var content = builtBody.Child;
        builtBody.Child = null;
        body.Child = content;
        ApplyCardChrome(border, IsCardSelected(card.Id));
    }

    private void PatchLiveStageFace(StageDefinition stage)
    {
        PreviewStageBackground(stage.Id, stage.BackgroundColor);
        ApplyLiveStageWidth(stage);

        var titleHost = this.GetVisualDescendants()
            .OfType<ContentControl>()
            .FirstOrDefault(control =>
                control.Classes.Contains("dodalu-stage-title-host")
                && control.Tag is string id
                && string.Equals(id, stage.Id, StringComparison.OrdinalIgnoreCase));
        if (titleHost is null || titleHost.Content is TextBox)
        {
            return;
        }

        titleHost.Content = CreateTitleDisplay(stage);
    }

    /// <summary>
    /// Live-updates a stage column's pixel width and card packing without
    /// <see cref="RenderBoard"/> (keeps the stage-edit popup launcher alive).
    /// </summary>
    private void ApplyLiveStageWidth(StageDefinition stage)
    {
        if (IsStageCollapsed(stage.Id))
        {
            return;
        }

        var widthUnits = DodaluBoardRules.NormalizeStageWidth(stage.Width);
        var pixelWidth = ResolveStageColumnPixelWidth(widthUnits);
        var column = FindColumnControl(stage.Id) as Border;
        if (column is null)
        {
            return;
        }

        column.Width = pixelWidth;

        // Resize-grip Panel and/or open-bucket Grid hosts are sized to the column width.
        for (var visual = column.Parent as Control;
             visual is not null && !ReferenceEquals(visual, _board);
             visual = visual.Parent as Control)
        {
            if (visual is Layoutable { Width: > 0 } layoutable
                && !double.IsNaN(layoutable.Width))
            {
                layoutable.Width = pixelWidth;
            }

            if (ReferenceEquals(visual.Parent, _board))
            {
                break;
            }
        }

        RebuildLiveStageCardsBody(stage, column, widthUnits);
    }

    private void RebuildLiveStageCardsBody(StageDefinition stage, Border column, int widthUnits)
    {
        if (_state is null || column.Child is not Grid grid)
        {
            return;
        }

        var bodyRow = _isBoardEditing ? 2 : 1;
        Control? existing = null;
        foreach (var child in grid.Children.OfType<Control>())
        {
            if (Grid.GetRow(child) == bodyRow)
            {
                existing = child;
                break;
            }
        }

        if (existing is null)
        {
            return;
        }

        var stageCards = SortStageCards(
            _state.Cards.Where(card =>
                !card.IsArchived
                && string.Equals(card.StageId, stage.Id, StringComparison.OrdinalIgnoreCase)));
        var visibleCards = FilterStageCards(stage.Id, stageCards);

        Control? ghost = null;
        if (!_isBoardEditing)
        {
            ghost = CreateGhostAddCard(
                "Add card",
                launcher => CreateCardRequested?.Invoke(
                    this,
                    new CreateCardLaunchRequest(stage.Id, launcher)));
            WireHoverReveal(column, ghost);
        }

        var newBody = WrapStageCardsScroll(
            CreateStageCardsHost(stage, visibleCards, widthUnits, trailingGhost: ghost));
        Grid.SetRow(newBody, bodyRow);
        var index = grid.Children.IndexOf(existing);
        grid.Children.RemoveAt(index);
        grid.Children.Insert(index, newBody);
    }

    private BoardAppearance EffectiveAppearance =>
        _appearanceOverride ?? _state?.Appearance ?? BoardAppearance.CreateDefault();

    private double EffectiveColumnOpacity =>
        BoardAppearance.NormalizeColumnOpacity(EffectiveAppearance.ColumnOpacity);

    private static bool ColorsEqual(string? left, string? right) =>
        string.Equals(left ?? "", right ?? "", StringComparison.OrdinalIgnoreCase);

    private void RenderBoard()
    {
        ClearInlineTitleEditTracking();
        HideDragGhost();
        _board.Children.Clear();
        _archivedColumnHost.Content = null;
        _archivedColumnHost.IsVisible = false;
        _archiveIconButton.IsVisible = false;
        if (_state is null)
        {
            return;
        }

        ApplyBoardAppearance(EffectiveAppearance);
        PruneCardSelection();
        if (_state.Features.ShowsStageTagFilters)
        {
            PruneStageTagFilters();
        }
        else
        {
            _stageTagFilters.Clear();
        }

        if (_state.Features.ShowsBoardTagFilter)
        {
            SyncBoardTagFilter();
        }
        else
        {
            _boardTagFilter = null;
        }

        foreach (var stage in _state.Stages.OrderBy(stage => stage.Index))
        {
            var cards = SortStageCards(
                _state.Cards.Where(card =>
                    !card.IsArchived
                    && string.Equals(card.StageId, stage.Id, StringComparison.OrdinalIgnoreCase)));
            SyncStageTagFilter(stage.Id, cards);
            _board.Children.Add(CreateStageColumn(stage, cards));
        }

        if (_isBoardEditing)
        {
            _board.Children.Add(CreateAddColumnPlaceholder());
        }

        if (!_isBoardEditing && _state.Features.UsesCardArchive)
        {
            var archived = SortArchivedCards(_state.Cards.Where(card => card.IsArchived));
            var visibleArchived = FilterCardsByTextSearch(archived);
            var archiveChrome = _state.Features.ArchiveChromeMode;
            if (archiveChrome == BoardArchiveChrome.Hidden)
            {
                // Cards still archive via menus; chrome is off.
            }
            else if (archiveChrome == BoardArchiveChrome.Icon && _archivedColumnCollapsed)
            {
                ShowArchiveIcon(visibleArchived.Count);
            }
            else
            {
                Control column = archiveChrome == BoardArchiveChrome.Column && _archivedColumnCollapsed
                    ? CreateCollapsedArchivedColumn(visibleArchived)
                    : CreateArchivedColumn(visibleArchived);
                column.Margin = new Thickness(16, 0, 0, 0);
                _archivedColumnHost.Content = column;
                _archivedColumnHost.IsVisible = true;
            }
        }

        RestoreKeyboardFocus();
        _renderedExpandedCardId = SoleSelectedLiveCardId();
    }

    private void RestoreKeyboardFocus()
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_keyboardFocusCardId is { } cardId && FindCardControl(cardId) is { } card)
                {
                    card.Focus();
                    return;
                }

                if (_keyboardFocusStageId is { } stageId && FindKeyboardStageTarget(stageId) is { } stage)
                {
                    stage.Focus();
                }
            },
            DispatcherPriority.Input);
    }

    private Control CreateArchivedColumn(IReadOnlyList<CardRecord> cards)
    {
        var pixelWidth = ResolveStageColumnPixelWidth(ArchivedColumnWidthUnits);
        var cardsHost = CreateArchivedCardsHost(cards);
        var header = CreateArchivedColumnHeader(cards.Count, out var hoverActions);

        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            RowSpacing = 10
        };
        header.Margin = new Thickness(0, 0, 12, 0);
        grid.Children.Add(header.WithGridRow(0));
        grid.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = cardsHost
        }.WithGridRow(1));

        var column = new Border
        {
            Width = pixelWidth,
            Padding = new Thickness(12, 12, 0, 12),
            Background = CreateArchivedColumnBackgroundBrush(),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = grid
        };
        column.Classes.Add("dodalu-column");
        column.Classes.Add("dodalu-archived-column");
        WireHoverReveal(column, hoverActions);
        AttachArchivedColumnDropHandlers(column);
        return column;
    }

    private IBrush CreateArchivedColumnBackgroundBrush()
    {
        var baseBrush = BoardColorPalette.BrushOrFallback(ArchivedColumnBackground, "#5a5a5a");
        if (baseBrush is not SolidColorBrush solid)
        {
            return baseBrush;
        }

        var color = solid.Color;
        var alpha = (byte)Math.Clamp((int)Math.Round(255 * EffectiveColumnOpacity), 0, 255);
        return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
    }

    private Control CreateArchivedColumnHeader(int count, out Control[] hoverActions)
    {
        const double headerActionSize = 28;

        var countBubble = new Border
        {
            Padding = new Thickness(8, 0),
            MinHeight = 22,
            MinWidth = 28,
            Background = SurfaceBrush(),
            CornerRadius = new CornerRadius(10),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = count.ToString(),
                FontSize = 12,
                Foreground = MutedBrush(),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var title = new TextBlock
        {
            Text = "Archived",
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Foreground = ColumnInk(ArchivedColumnBackground),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var titleArea = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 8,
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            Children =
            {
                countBubble,
                title.WithGridColumn(1)
            }
        };
        ToolTip.SetTip(titleArea, "Collapse Archived");
        titleArea.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(titleArea).Properties.IsLeftButtonPressed)
            {
                return;
            }

            SetArchivedCollapsed(collapsed: true);
            args.Handled = true;
        };

        var header = new Grid
        {
            MinHeight = headerActionSize,
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children = { titleArea }
        };

        if (count <= 0)
        {
            hoverActions = [];
            titleArea.Tag = ArchivedStageId;
            WireStageKeyboardTarget(titleArea, ArchivedStageId, () => SetArchivedCollapsed(collapsed: true));
            return header;
        }

        var deleteAll = CreateIconButton(
            DeleteAllIconPath,
            "Delete all archived cards",
            headerActionSize,
            ColumnInk(ArchivedColumnBackground));
        deleteAll.Click += (_, args) =>
        {
            DeleteAllArchivedCardsRequested?.Invoke(this, deleteAll);
            args.Handled = true;
        };
        deleteAll.IsVisible = true;

        var actionsSlot = new Panel
        {
            Width = headerActionSize,
            Height = headerActionSize,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { deleteAll }
        };
        header.Children.Add(actionsSlot.WithGridColumn(1));
        hoverActions = [];
        titleArea.Tag = ArchivedStageId;
        WireStageKeyboardTarget(titleArea, ArchivedStageId, () => SetArchivedCollapsed(collapsed: true));
        return header;
    }

    private Control CreateCollapsedArchivedColumn(IReadOnlyList<CardRecord> cards)
    {
        var count = new Border
        {
            Padding = new Thickness(4, 2),
            MinHeight = 22,
            MinWidth = 28,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = SurfaceBrush(),
            CornerRadius = new CornerRadius(10),
            Child = new TextBlock
            {
                Text = cards.Count.ToString(),
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Foreground = MutedBrush(),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var columnInk = ColumnInk(ArchivedColumnBackground);
        var content = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            RowSpacing = 8,
            Children = { count }
        };

        var sidewaysTitle = new LayoutTransformControl
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 4, 0, 0),
            LayoutTransform = new RotateTransform(90),
            Child = new TextBlock
            {
                Text = "Archived",
                FontSize = 15,
                FontWeight = FontWeight.Bold,
                Foreground = columnInk,
                TextAlignment = TextAlignment.Left,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 220
            }
        };
        content.Children.Add(sidewaysTitle.WithGridRow(1));

        var column = new Border
        {
            Width = CollapsedColumnWidth,
            Padding = new Thickness(6, 10, 6, 10),
            Background = CreateArchivedColumnBackgroundBrush(),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            VerticalAlignment = VerticalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand),
            Tag = ArchivedStageId,
            Child = content
        };
        column.Classes.Add("dodalu-column");
        column.Classes.Add("dodalu-archived-column");
        ToolTip.SetTip(
            column,
            cards.Count == 1
                ? "Archived · 1 card · click to expand"
                : $"Archived · {cards.Count} cards · click to expand");
        column.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(column).Properties.IsLeftButtonPressed)
            {
                return;
            }

            SetArchivedCollapsed(collapsed: false);
            args.Handled = true;
        };
        WireStageKeyboardTarget(column, ArchivedStageId, () => SetArchivedCollapsed(collapsed: false));
        AttachArchivedColumnDropHandlers(column);
        return column;
    }

    private void ConfigureArchiveIconButton()
    {
        _archiveIconButton.Content = new PathIcon
        {
            Data = Geometry.Parse(DeleteAllIconPath),
            Width = 18,
            Height = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _archiveIconButton.Click += (_, _) => SetArchivedCollapsed(collapsed: false);
        AttachArchivedColumnDropHandlers(_archiveIconButton);
    }

    private void ShowArchiveIcon(int archivedCount)
    {
        if (_archiveIconButton.Content is PathIcon icon)
        {
            icon.Foreground = PrimaryBrush();
        }

        ToolTip.SetTip(
            _archiveIconButton,
            archivedCount == 1
                ? "Archived · 1 card · click to expand, or drop a card here"
                : $"Archived · {archivedCount} cards · click to expand, or drop a card here");
        _archiveIconButton.IsVisible = true;
    }

    private void SetArchivedCollapsed(bool collapsed)
    {
        if (_archivedColumnCollapsed == collapsed)
        {
            return;
        }

        _keyboardFocusStageId = collapsed ? ArchivedStageId : null;
        _keyboardFocusCardId = null;
        _archivedColumnCollapsed = collapsed;
        ArchivedColumnCollapsedChanged?.Invoke(this, collapsed);
        RenderBoard();
    }

    private Control CreateArchivedCardsHost(IReadOnlyList<CardRecord> cards)
    {
        if (cards.Count == 0)
        {
            return new TextBlock
            {
                Text = "No archived cards",
                Foreground = ColumnInk(ArchivedColumnBackground),
                Opacity = 0.85,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 12, 0)
            };
        }

        var widthUnits = ArchivedColumnWidthUnits;
        var columns = string.Join(",", Enumerable.Repeat("*", widthUnits));
        var host = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions(columns),
            ColumnSpacing = ColumnStackSpacing,
            Margin = new Thickness(0, 0, 12, 0)
        };
        var stacks = new StackPanel[widthUnits];
        for (var index = 0; index < widthUnits; index++)
        {
            stacks[index] = new StackPanel { Spacing = 10 };
            host.Children.Add(stacks[index].WithGridColumn(index));
        }

        var cardControls = cards.Select(CreateArchivedCard).ToList();
        var measureSize = new Size(ColumnStackInnerWidth, double.PositiveInfinity);
        var heights = new double[cardControls.Count];
        for (var index = 0; index < cardControls.Count; index++)
        {
            cardControls[index].Measure(measureSize);
            heights[index] = cardControls[index].DesiredSize.Height;
        }

        var assignments = AssignCardsToStacks(heights, widthUnits, stackSpacing: 10);
        for (var index = 0; index < cardControls.Count; index++)
        {
            stacks[assignments[index]].Children.Add(cardControls[index]);
        }

        return host;
    }

    private Control CreateArchivedCard(CardRecord card)
    {
        var content = new StackPanel { Spacing = 6 };
        var features = _state?.Features ?? BoardFeatures.CreateDefault();
        var hasNumber = features.UsesNumbers;
        var tags = features.ShowsTagsOnCards ? CreateCardTagChips(card) : null;
        var hasLeadingMeta = hasNumber || tags is not null;
        var deleteSize = CardTagChipHeight + 4;
        var deleteButton = CreateIconButton(CloseIconPath, "Delete forever", deleteSize);
        deleteButton.Click += (_, args) =>
        {
            DeleteArchivedCardRequested?.Invoke(this, card);
            args.Handled = true;
        };
        // Reserve a fixed slot so hover-reveal does not reflow the card.
        var deleteSlot = new Panel
        {
            Width = deleteSize,
            Height = deleteSize,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { deleteButton }
        };

        if (hasLeadingMeta)
        {
            var meta = CreateArchivedCardMetaRow(card, hasNumber, tags, deleteSlot);
            content.Children.Add(meta);
            MaybeAppendCardCoverImage(content, card, BoardCoverImagePosition.AboveTitle, features);
            content.Children.Add(CreateCardTitleBlock(card));
        }
        else
        {
            // Same as live cards: no empty meta strip — title sits at the top with
            // the delete control on the trailing edge.
            MaybeAppendCardCoverImage(content, card, BoardCoverImagePosition.AboveTitle, features);
            var titleRow = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                ClipToBounds = false
            };
            var title = CreateCardTitleBlock(card);
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = new Thickness(0, 0, 4, 0);
            Grid.SetColumn(title, 0);
            deleteSlot.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(deleteSlot, 1);
            titleRow.Children.Add(title);
            titleRow.Children.Add(deleteSlot);
            content.Children.Add(titleRow);
        }

        MaybeAppendCardCoverImage(content, card, BoardCoverImagePosition.BetweenTitleAndSummary, features);

        if (!string.IsNullOrWhiteSpace(card.Summary))
        {
            content.Children.Add(CreateCardSummaryControl(card.Summary));
        }

        MaybeAppendCardCoverImage(content, card, BoardCoverImagePosition.BelowSummary, features);

        AppendCardAttachmentCount(content, card, features);

        var body = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(10),
            ClipToBounds = false,
            Child = content,
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        var selected = IsCardSelected(card.Id);
        var border = new Border
        {
            Background = SurfaceBrush(),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = false,
            Child = body,
            Tag = card.Id,
            Opacity = 0.92
        };
        border.Classes.Add("dodalu-card");
        border.Classes.Add("dodalu-archived-card");
        ApplyCardChrome(border, selected);
        WireCardKeyboard(border, card, archived: true);
        WireHoverReveal(border, deleteButton);

        // Drag to a live column restores; clicks only adjust selection.
        WireDragSource(
            body,
            CardDragPrefix + card.Id,
            border,
            onClick: modifiers => HandleArchivedCardClick(card.Id, modifiers));

        return border;
    }

    private Control CreateArchivedCardMetaRow(
        CardRecord card,
        bool hasNumber,
        Control? tags,
        Control deleteSlot)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            MinHeight = CardTagChipHeight,
            ClipToBounds = false
        };

        if (hasNumber)
        {
            row.Children.Add(new TextBlock
            {
                Text = FormatCardReference(card.Id),
                FontSize = CardSummaryFontSize,
                Foreground = MutedBrush(),
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        if (tags is not null)
        {
            tags.Margin = new Thickness(6, 0, 0, 0);
            tags.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(tags, 1);
            row.Children.Add(tags);
        }

        Grid.SetColumn(deleteSlot, 2);
        row.Children.Add(deleteSlot);
        return row;
    }

    private void ApplyBoardAppearance(BoardAppearance appearance, string? wallpaperAbsolutePathOverride = null)
    {
        var background = BoardColorPalette.BrushOrFallback(
            appearance.BackgroundColor,
            IsDark ? BoardAppearance.DefaultBackgroundColorDark : BoardAppearance.DefaultBackgroundColorLight);
        Background = background;
        _boardBackgroundLayer.Background = background;
        _tiledWallpaperHost.SetBitmap(null);
        _wallpaperImage.Source = null;
        _wallpaperImage.IsVisible = false;

        var wallpaperPath = !string.IsNullOrWhiteSpace(wallpaperAbsolutePathOverride)
            ? wallpaperAbsolutePathOverride
            : string.IsNullOrWhiteSpace(_projectRoot)
                ? null
                : _wallpapers.ResolveWallpaperAbsolutePath(_projectRoot, appearance.WallpaperFile);
        Bitmap? bitmap = null;
        if (BoardWallpaperService.IsBuiltInDefault(appearance.WallpaperFile)
            && string.IsNullOrWhiteSpace(wallpaperAbsolutePathOverride))
        {
            bitmap = BoardWallpaperService.LoadBuiltInDefaultBitmap();
        }
        else if (wallpaperPath is not null && File.Exists(wallpaperPath))
        {
            try
            {
                bitmap = new Bitmap(wallpaperPath);
            }
            catch
            {
                bitmap = null;
            }
        }

        if (bitmap is null)
        {
            return;
        }

        var mode = WallpaperModes.Normalize(appearance.WallpaperMode);
        switch (mode)
        {
            case WallpaperModes.Tile:
                _tiledWallpaperHost.SetBitmap(bitmap);
                break;
            case WallpaperModes.Center:
                _wallpaperImage.Source = bitmap;
                _wallpaperImage.Stretch = Stretch.None;
                _wallpaperImage.HorizontalAlignment = HorizontalAlignment.Center;
                _wallpaperImage.VerticalAlignment = VerticalAlignment.Center;
                _wallpaperImage.IsVisible = true;
                break;
            case WallpaperModes.Zoom:
                _wallpaperImage.Source = bitmap;
                _wallpaperImage.Stretch = Stretch.UniformToFill;
                _wallpaperImage.HorizontalAlignment = HorizontalAlignment.Stretch;
                _wallpaperImage.VerticalAlignment = VerticalAlignment.Stretch;
                _wallpaperImage.IsVisible = true;
                break;
            case WallpaperModes.Stretch:
                _wallpaperImage.Source = bitmap;
                _wallpaperImage.Stretch = Stretch.Fill;
                _wallpaperImage.HorizontalAlignment = HorizontalAlignment.Stretch;
                _wallpaperImage.VerticalAlignment = VerticalAlignment.Stretch;
                _wallpaperImage.IsVisible = true;
                break;
            default:
                _wallpaperImage.Source = bitmap;
                _wallpaperImage.Stretch = Stretch.Uniform;
                _wallpaperImage.HorizontalAlignment = HorizontalAlignment.Stretch;
                _wallpaperImage.VerticalAlignment = VerticalAlignment.Stretch;
                _wallpaperImage.IsVisible = true;
                break;
        }
    }

    private void RefreshColumnBackgrounds()
    {
        if (_state is null)
        {
            return;
        }

        foreach (var column in EnumerateStageColumnFaces())
        {
            if (column.Tag is not string stageId)
            {
                continue;
            }

            var stage = _state.Stages.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, stageId, StringComparison.OrdinalIgnoreCase));
            if (stage is null)
            {
                continue;
            }

            column.Background = CreateColumnBackgroundBrush(stage);
        }

        foreach (var pane in EnumerateBoardBordersWithClass("dodalu-bucket-pane"))
        {
            pane.Background = CreateBucketPaneBackgroundBrush();
        }

        if (_archivedColumnHost.Content is Border archived
            && archived.Classes.Contains("dodalu-archived-column"))
        {
            archived.Background = CreateArchivedColumnBackgroundBrush();
        }
    }

    private IBrush CreateColumnBackgroundBrush(StageDefinition stage)
    {
        return BoardColorPalette.BrushOrFallback(
            stage.BackgroundColor,
            IsDark ? "#202732" : "#eef2f6",
            EffectiveColumnOpacity);
    }

    private IBrush CreateBucketPaneBackgroundBrush() =>
        BoardColorPalette.BrushOrFallback(
            EffectiveBucketColor(),
            IsDark ? BoardAppearance.DefaultBucketColorDark : BoardAppearance.DefaultBucketColorLight,
            EffectiveColumnOpacity);

    private Control CreateAddColumnPlaceholder()
    {
        var ink = MutedBrush();
        var fill = new SolidColorBrush(Color.FromArgb(80, 128, 128, 128));

        var outline = new Avalonia.Controls.Shapes.Rectangle
        {
            Stroke = ink,
            StrokeThickness = 2,
            StrokeDashArray = new AvaloniaList<double> { 6, 4 },
            RadiusX = 8,
            RadiusY = 8,
            Fill = Brushes.Transparent,
            IsHitTestVisible = false
        };

        var plus = new PathIcon
        {
            Data = Geometry.Parse(PlusIconPath),
            Width = 28,
            Height = 28,
            Foreground = ink,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        // Border with a real Background so the entire column hit-tests (Transparent
        // Button chrome only receives clicks on its content / + icon).
        var host = new Border
        {
            Width = ColumnWidth,
            MinHeight = 220,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = fill,
            CornerRadius = new CornerRadius(8),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Panel
            {
                Children = { outline, plus }
            }
        };
        host.Classes.Add("dodalu-ghost-add");
        ToolTip.SetTip(host, "Add stage");

        void ApplyGhostFocus(bool focused)
        {
            outline.Stroke = focused ? DodaluBrand.AccentYellowBrush : ink;
            outline.StrokeThickness = focused ? 2.5 : 2;
            outline.StrokeDashArray = focused ? null : new AvaloniaList<double> { 6, 4 };
            plus.Foreground = focused ? DodaluBrand.AccentYellowBrush : ink;
        }

        void Launch() => AddColumnRequested?.Invoke(this, host);

        host.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(host).Properties.IsLeftButtonPressed)
            {
                return;
            }

            args.Handled = true;
            Launch();
        };
        host.GotFocus += (_, _) => ApplyGhostFocus(focused: true);
        host.LostFocus += (_, _) => ApplyGhostFocus(focused: false);
        host.Focusable = true;
        KeyboardFocusNavigation.MarkTarget(host, Launch);
        return host;
    }

    private IEnumerable<Border> EnumerateStageColumnFaces()
    {
        foreach (var child in _board.Children.OfType<Control>())
        {
            foreach (var column in EnumerateStageColumnFaces(child))
            {
                yield return column;
            }
        }
    }

    private static IEnumerable<Border> EnumerateStageColumnFaces(Control root)
    {
        if (root is Border border && border.Classes.Contains("dodalu-column"))
        {
            yield return border;
            yield break;
        }

        if (root is not Panel panel)
        {
            yield break;
        }

        foreach (var child in panel.Children.OfType<Control>())
        {
            foreach (var nested in EnumerateStageColumnFaces(child))
            {
                yield return nested;
            }
        }
    }

    private IEnumerable<Border> EnumerateBoardBordersWithClass(string className)
    {
        foreach (var child in _board.Children.OfType<Control>())
        {
            foreach (var match in EnumerateBordersWithClass(child, className))
            {
                yield return match;
            }
        }
    }

    private static IEnumerable<Border> EnumerateBordersWithClass(Control root, string className)
    {
        if (root is Border border && border.Classes.Contains(className))
        {
            yield return border;
        }

        IEnumerable<Control> children = root switch
        {
            Panel panel => panel.Children.OfType<Control>(),
            Decorator decorator when decorator.Child is Control child => [child],
            ContentControl content when content.Content is Control nested => [nested],
            _ => []
        };

        foreach (var child in children)
        {
            foreach (var match in EnumerateBordersWithClass(child, className))
            {
                yield return match;
            }
        }
    }

    private Control CreateStageColumn(StageDefinition stage, IReadOnlyList<CardRecord> cards)
    {
        if (IsStageCollapsed(stage.Id))
        {
            return CreateCollapsedStageColumn(stage, cards);
        }

        var visibleCards = FilterStageCards(stage.Id, cards);
        var widthUnits = ResolveStageWidthUnits(stage);
        var pixelWidth = ResolveStageColumnPixelWidth(widthUnits);
        var openBucket = ResolveOpenBucketInStage(stage.Id);
        var column = CreateStageColumnFace(stage, cards, visibleCards, visibleCards, widthUnits, pixelWidth);

        Control result = column;
        if (openBucket is not null)
        {
            var children = FilterCardsByTextSearch(
                FilterCardsByTags(
                    stage.Id,
                    SortStageCards(DodaluBoardRules.ActiveChildren(_state!, openBucket.Id))));
            var host = new Grid
            {
                Width = pixelWidth,
                MinHeight = 160,
                VerticalAlignment = VerticalAlignment.Stretch,
                RowDefinitions = new RowDefinitions($"*,{BoardColumnGap},*")
            };
            host.Children.Add(column.WithGridRow(0));
            host.Children.Add(CreateBucketSplitPane(stage, openBucket, children, widthUnits).WithGridRow(2));
            result = host;
        }

        if (_isBoardEditing)
        {
            AttachColumnDropHandlers(column, stage.Id);
            return WrapColumnWithWidthResizeGrips(result, stage, pixelWidth);
        }

        return result;
    }

    private Border CreateStageColumnFace(
        StageDefinition stage,
        IReadOnlyList<CardRecord> cards,
        IReadOnlyList<CardRecord> visibleCards,
        IReadOnlyList<CardRecord> bodyCards,
        int widthUnits,
        double pixelWidth)
    {
        var rows = _isBoardEditing
            ? new RowDefinitions("Auto,Auto,*")
            : new RowDefinitions("Auto,*");

        var grid = new Grid
        {
            RowDefinitions = rows,
            RowSpacing = 10
        };
        var header = CreateStageHeader(stage, cards, visibleCards, out var hoverActions);
        header.Margin = new Thickness(0, 0, 12, 0);
        grid.Children.Add(header.WithGridRow(_isBoardEditing ? 1 : 0));

        var column = new Border
        {
            Width = pixelWidth,
            Padding = new Thickness(12, 12, 0, 12),
            Background = CreateColumnBackgroundBrush(stage),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            VerticalAlignment = VerticalAlignment.Stretch,
            Tag = stage.Id,
            Child = grid
        };
        column.Classes.Add("dodalu-column");

        WireHoverReveal(column, hoverActions, preserveSpace: true);

        Control? ghost = null;
        if (!_isBoardEditing)
        {
            ghost = CreateGhostAddCard(
                "Add card",
                launcher => CreateCardRequested?.Invoke(
                    this,
                    new CreateCardLaunchRequest(stage.Id, launcher)));
            WireHoverReveal(column, ghost);
        }

        var body = WrapStageCardsScroll(
            CreateStageCardsHost(stage, bodyCards, widthUnits, trailingGhost: ghost));
        if (_isBoardEditing)
        {
            var dragHandle = CreateColumnDragHandle(stage, column);
            dragHandle.Margin = new Thickness(0, 0, 12, 0);
            grid.Children.Add(dragHandle.WithGridRow(0));
            grid.Children.Add(body.WithGridRow(2));
        }
        else
        {
            grid.Children.Add(body.WithGridRow(1));
        }

        AttachCardDropHandlers(column, stage.Id);
        column.ContextMenu = CreateColumnContextMenu(stage, column);
        return column;
    }

    private Control CreateCollapsedStageColumn(StageDefinition stage, IReadOnlyList<CardRecord> cards)
    {
        var title = VisibleStageTitle(stage.Title, isBoardEditing: false);
        var hasTitle = title is not null;
        var tooltipTitle = BoardColorPalette.DisplayStageTitle(stage.Title);
        var visibleWorkCount = CountWorkCardsInStageList(FilterStageCards(stage.Id, cards));
        var totalWorkCount = CountWorkCardsInStageList(cards);
        var showCardCounts = _state?.Features.ShowsStageCardCounts != false;

        var metrics = new StackPanel
        {
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        if (showCardCounts)
        {
            metrics.Children.Add(CreateCardCountBubble(visibleWorkCount));
        }

        AppendStageEffortBubbles(metrics, stage, splitForCollapsed: true);

        var hasMetrics = metrics.Children.Count > 0;
        var content = new Grid
        {
            RowDefinitions = new RowDefinitions(hasMetrics ? "Auto,*" : "*"),
            RowSpacing = 8
        };
        if (hasMetrics)
        {
            content.Children.Add(metrics);
        }

        var columnInk = ColumnInk(stage.BackgroundColor);
        if (hasTitle)
        {
            // +90° puts the title top→bottom with letter tops facing right (flipped from -90°).
            var sidewaysTitle = new LayoutTransformControl
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 0, 0),
                LayoutTransform = new RotateTransform(90),
                Child = new TextBlock
                {
                    Text = title!,
                    FontSize = 15,
                    FontWeight = FontWeight.Bold,
                    Foreground = columnInk,
                    TextAlignment = TextAlignment.Left,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 220
                }
            };
            content.Children.Add(sidewaysTitle.WithGridRow(hasMetrics ? 1 : 0));
        }

        var column = new Border
        {
            Width = CollapsedColumnWidth,
            Padding = new Thickness(3, 10, 3, 10),
            Background = CreateColumnBackgroundBrush(stage),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            VerticalAlignment = VerticalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand),
            Tag = stage.Id,
            Child = content
        };
        column.Classes.Add("dodalu-column");
        var countLabel = visibleWorkCount == totalWorkCount
            ? $"{totalWorkCount} work cards"
            : $"{visibleWorkCount} of {totalWorkCount} work cards";
        ToolTip.SetTip(
            column,
            hasTitle
                ? $"{tooltipTitle} · {countLabel} · click to expand"
                : $"{countLabel} · click to expand");
        column.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(column).Properties.IsLeftButtonPressed)
            {
                return;
            }

            _keyboardFocusStageId = stage.Id;
            _keyboardFocusCardId = null;
            ToggleStageCollapsed(stage.Id);
            args.Handled = true;
        };
        WireStageKeyboardTarget(column, stage.Id, () => ToggleStageCollapsed(stage.Id));

        AttachCardDropHandlers(column, stage.Id);
        column.ContextMenu = CreateColumnContextMenu(stage, column);
        return column;
    }

    private static ScrollViewer WrapStageCardsScroll(Control content) =>
        new()
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = content
        };

    private CardRecord? ResolveOpenBucketInStage(string stageId)
    {
        if (_state is null || string.IsNullOrWhiteSpace(_openBucketId))
        {
            return null;
        }

        var bucket = _state.Cards.FirstOrDefault(card =>
            string.Equals(card.Id, _openBucketId, StringComparison.OrdinalIgnoreCase));
        if (bucket is null
            || bucket.IsArchived
            || !DodaluBoardRules.IsBucket(bucket)
            || !DodaluBoardRules.IsTopLevelInStage(bucket, stageId))
        {
            return null;
        }

        return bucket;
    }

    private Control CreateBucketSplitPane(
        StageDefinition stage,
        CardRecord bucket,
        IReadOnlyList<CardRecord> children,
        int widthUnits)
    {
        var parent = CardParent.ForBucket(bucket.Id);
        var chrome = CreateBucketSplitToolbar(bucket);
        chrome.Margin = new Thickness(0, 0, 12, 0);

        Control? ghost = null;
        if (!_isBoardEditing)
        {
            ghost = CreateGhostAddCard(
                "Add card in bucket",
                launcher => CreateCardInBucketRequested?.Invoke(
                    this,
                    new CreateCardInBucketLaunchRequest(bucket.Id, launcher)));
        }

        var cardsHost = CreatePackedCardsHost(
            stage,
            children,
            widthUnits,
            control => AttachParentDropHandlers(control, parent),
            emptyTrailing: children.Count == 0 ? CreateEmptyBucketRemoveLink(bucket) : null,
            emptyForeground: MutedBrush(),
            trailingGhost: ghost);

        var body = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            RowSpacing = 8
        };
        body.Children.Add(chrome.WithGridRow(0));
        body.Children.Add(WrapStageCardsScroll(cardsHost).WithGridRow(1));

        var well = new Border
        {
            Background = CreateBucketPaneBackgroundBrush(),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 12, 0, 12),
            VerticalAlignment = VerticalAlignment.Stretch,
            ClipToBounds = false,
            Child = body
        };
        well.Classes.Add("dodalu-bucket-pane");
        well.ContextMenu = CreateBucketPaneContextMenu(bucket, well);
        AttachParentDropHandlers(well, parent);
        if (ghost is not null)
        {
            WireHoverReveal(well, ghost);
        }

        return well;
    }

    private Control CreateBucketSplitToolbar(CardRecord bucket)
    {
        var stack = new StackPanel { Spacing = 6 };

        var identity = CreateBucketIdentityContent(bucket, interactiveMeta: true);
        if (identity is not null)
        {
            stack.Children.Add(identity);
        }

        var title = new TextBlock
        {
            Text = DisplayCardTitle(bucket),
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            Foreground = OpenBucketForegroundBrush(),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "dodalu-card-ink" }
        };

        var titleHit = new Border
        {
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Child = title
        };
        ToolTip.SetTip(titleHit, "Edit bucket");

        var close = CreateIconButton(ChevronUpIconPath, "Close bucket", 28);
        close.Click += (_, _) => CloseOpenBucket();

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };
        actions.Children.Add(close);

        var titleRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            MinHeight = 28,
            ColumnSpacing = 8
        };
        Grid.SetColumn(titleHit, 0);
        Grid.SetColumn(actions, 1);
        titleRow.Children.Add(titleHit);
        titleRow.Children.Add(actions);
        stack.Children.Add(titleRow);

        // Meta (tags/number) and title open the bucket editor. Close keeps its own handler.
        WireBucketPaneEditClick(stack, bucket, titleHit);
        return stack;
    }

    private Control? CreateBucketIdentityContent(CardRecord bucket, bool interactiveMeta, Control? actions = null)
    {
        var features = _state?.Features ?? BoardFeatures.CreateDefault();
        var hasNumber = features.UsesNumbers;
        var tags = features.ShowsTagsOnCards ? CreateCardTagChips(bucket) : null;
        var effort = CreateBucketEffortCluster(bucket);
        var countBadge = TryCreateBucketCountBadge(bucket);
        if (!hasNumber && tags is null && effort is null && countBadge is null && actions is null)
        {
            return null;
        }

        var meta = CreateCardMetaRow(bucket, hasNumber, effort, tags, actions, countBadge);
        if (meta is null)
        {
            return null;
        }

        if (!interactiveMeta)
        {
            // Ghost face: count/tags/effort should not eat the click. Keep the pencil live.
            DisableHitTestExcept(meta, actions);
        }

        return meta;
    }

    private static void DisableHitTestExcept(Control node, Control? keep)
    {
        if (keep is null || ReferenceEquals(node, keep))
        {
            if (keep is null)
            {
                node.IsHitTestVisible = false;
            }

            return;
        }

        if (node is Panel panel)
        {
            foreach (var child in panel.Children.OfType<Control>().ToList())
            {
                if (ReferenceEquals(child, keep) || IsLogicalAncestor(child, keep))
                {
                    DisableHitTestExcept(child, keep);
                }
                else
                {
                    child.IsHitTestVisible = false;
                }
            }

            return;
        }

        if (node is Decorator { Child: Control decorated })
        {
            if (ReferenceEquals(decorated, keep) || IsLogicalAncestor(decorated, keep))
            {
                DisableHitTestExcept(decorated, keep);
            }
            else
            {
                decorated.IsHitTestVisible = false;
            }
        }
    }

    private static bool IsLogicalAncestor(StyledElement ancestor, StyledElement descendant)
    {
        for (var current = descendant.Parent; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    private Control? TryCreateBucketCountBadge(CardRecord bucket)
    {
        if (_state?.Features.ShowsBucketCardCounts == false)
        {
            return null;
        }

        var count = _state is null ? 0 : DodaluBoardRules.ActiveChildCount(_state, bucket.Id);
        return CreateBucketCountBadge(count);
    }

    private void WireBucketPaneEditClick(Control host, CardRecord bucket, Control launcher)
    {
        var armed = false;
        host.AddHandler(
            InputElement.PointerPressedEvent,
            (EventHandler<PointerPressedEventArgs>)((_, args) =>
            {
                if (!args.GetCurrentPoint(host).Properties.IsLeftButtonPressed
                    || ShouldIgnoreBucketPaneEditSource(args.Source as Visual))
                {
                    return;
                }

                armed = true;
            }),
            RoutingStrategies.Bubble);

        host.AddHandler(
            InputElement.PointerReleasedEvent,
            (EventHandler<PointerReleasedEventArgs>)((_, args) =>
            {
                if (!armed || args.InitialPressMouseButton != MouseButton.Left)
                {
                    return;
                }

                armed = false;
                if (ShouldIgnoreBucketPaneEditSource(args.Source as Visual))
                {
                    return;
                }

                args.Handled = true;
                EditCardRequested?.Invoke(this, new CardEditLaunchRequest(bucket, launcher));
            }),
            RoutingStrategies.Bubble);

        host.PointerCaptureLost += (_, _) => armed = false;
    }

    private static bool ShouldIgnoreBucketPaneEditSource(Visual? source)
    {
        for (var current = source; current is not null; current = current.GetVisualParent())
        {
            if (current is Button or ToggleButton)
            {
                return true;
            }

            if (current is Control control && control.Classes.Contains("dodalu-effort-bubble"))
            {
                return true;
            }
        }

        return false;
    }

    private Control CreateEmptyBucketRemoveLink(CardRecord bucket)
    {
        var useArchive = _state?.Features.UsesCardArchive == true;
        var label = new TextBlock
        {
            Text = useArchive ? "Archive this" : "Delete this",
            FontSize = 13,
            Foreground = MutedBrush(),
            TextDecorations = TextDecorations.Underline,
            VerticalAlignment = VerticalAlignment.Center
        };
        var button = new Button
        {
            Content = label,
            Padding = new Thickness(0),
            MinHeight = 0,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        button.Classes.Add("dodalu-ghost-icon");
        ToolTip.SetTip(button, useArchive ? "Archive this empty bucket" : "Delete this empty bucket");
        button.Click += (_, _) => RemoveCardRequested?.Invoke(this, bucket);
        return button;
    }

    private Control CreateBucketCountBadge(int count) =>
        CreateCardCountBubble(count);

    private Border CreateCardCountBubble(int count, bool elevateOnCard = false)
    {
        // Compact padding so icon+number fits collapsed stage strips (~35px).
        var bubble = CreateRoundBubble(CreateCardCountContent(count), elevateOnCard);
        bubble.Padding = elevateOnCard ? new Thickness(6, 0) : new Thickness(5, 0);
        bubble.MinWidth = 0;
        // Keep bubble icon/number independent of card/bucket face ink (dark bucket
        // foreground was painting the count invisible on the dark bubble).
        bubble.Classes.Add("dodalu-fixed-ink");
        return bubble;
    }

    private Control CreateCardCountContent(int count)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        row.Children.Add(CreateCardCountIcon());
        row.Children.Add(CreateBubbleText(count.ToString()));
        return row;
    }

    /// <summary>Small card glyph (outline + text lines) for count bubbles.</summary>
    private Control CreateCardCountIcon()
    {
        const double size = 9;
        var ink = MutedBrush();
        return new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Avalonia.Controls.Shapes.Path
            {
                Width = 24,
                Height = 24,
                Stretch = Stretch.Uniform,
                Fill = ink,
                Data = Geometry.Parse(CardCountIconPath)
            }
        };
    }

    private TextBlock CreateBubbleText(string text) =>
        new()
        {
            Text = text,
            FontSize = 12,
            LineHeight = 14,
            Foreground = MutedBrush(),
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "dodalu-card-muted" }
        };

    private Border CreateRoundBubble(Control content, bool elevateOnCard = false, bool effortBubble = false)
    {
        if (content is TextBlock text)
        {
            text.Foreground = MutedBrush();
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.VerticalAlignment = VerticalAlignment.Center;
        }

        // Card meta row is chip-height (~18); keep elevated bubbles from growing taller
        // than stage count pills (shadow is visual-only but content was measuring tall).
        var border = new Border
        {
            Padding = elevateOnCard ? new Thickness(7, 0) : new Thickness(8, 0),
            MinHeight = elevateOnCard ? 18 : 22,
            MaxHeight = elevateOnCard ? 18 : double.PositiveInfinity,
            MinWidth = elevateOnCard ? 28 : 0,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = elevateOnCard ? CardBubbleSurfaceBrush() : SurfaceBrush(),
            CornerRadius = new CornerRadius(elevateOnCard ? 9 : 10),
            ClipToBounds = true,
            Child = content
        };
        if (effortBubble)
        {
            border.Classes.Add("dodalu-effort-bubble");
        }

        if (elevateOnCard)
        {
            // Soft edge so bubbles don't melt into the card face.
            border.BoxShadow = BoxShadows.Parse(IsDark ? "0 0 4 0 #55ffffff" : "0 0 3 0 #66000000");
        }

        return border;
    }

    /// <summary>
    /// Simple hourglass: top/bottom bars + triangles. Sand in the upper chamber
    /// means remaining; sand in the lower chamber means spent.
    /// </summary>
    private Control CreateHourglassIcon(bool sandAtTop)
    {
        const double size = 10;
        var ink = MutedBrush();
        var canvas = new Canvas
        {
            Width = size,
            Height = size,
            ClipToBounds = true,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "dodalu-card-muted" }
        };

        var barHeight = 1.1;
        var inset = 0.6;
        canvas.Children.Add(new Avalonia.Controls.Shapes.Rectangle
        {
            Width = size - inset * 2,
            Height = barHeight,
            Fill = ink,
            [Canvas.LeftProperty] = inset,
            [Canvas.TopProperty] = 0
        });
        canvas.Children.Add(new Avalonia.Controls.Shapes.Rectangle
        {
            Width = size - inset * 2,
            Height = barHeight,
            Fill = ink,
            [Canvas.LeftProperty] = inset,
            [Canvas.TopProperty] = size - barHeight
        });

        var top = barHeight + 0.45;
        var bottom = size - barHeight - 0.45;
        var left = 1.2;
        var right = size - 1.2;
        var midX = size / 2;
        var midY = size / 2;

        canvas.Children.Add(new Avalonia.Controls.Shapes.Polygon
        {
            Points = new Points
            {
                new Point(left, top),
                new Point(right, top),
                new Point(midX, midY)
            },
            Fill = sandAtTop ? ink : Brushes.Transparent,
            Stroke = ink,
            StrokeThickness = 1,
            StrokeJoin = PenLineJoin.Round
        });
        canvas.Children.Add(new Avalonia.Controls.Shapes.Polygon
        {
            Points = new Points
            {
                new Point(left, bottom),
                new Point(right, bottom),
                new Point(midX, midY)
            },
            Fill = sandAtTop ? Brushes.Transparent : ink,
            Stroke = ink,
            StrokeThickness = 1,
            StrokeJoin = PenLineJoin.Round
        });

        return canvas;
    }

    private Control CreateEffortAmountContent(bool sandAtTop, string amountText)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 3,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        row.Children.Add(CreateHourglassIcon(sandAtTop));
        row.Children.Add(CreateBubbleText(amountText));
        return row;
    }

    private Control CreateCombinedEffortContent(string remainingText, string spentText)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        row.Children.Add(CreateHourglassIcon(sandAtTop: true));
        row.Children.Add(CreateBubbleText(remainingText));
        row.Children.Add(CreateHourglassIcon(sandAtTop: false));
        row.Children.Add(CreateBubbleText(spentText));
        return row;
    }

    private IBrush CardBubbleSurfaceBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#2c3440" : "#e8eef6"));

    private bool ShouldShowEffortBubbles(bool hasAnyEffortSet)
    {
        if (_state?.Features.UsesEffort != true)
        {
            return false;
        }

        if (!_state.Features.ShowsRemainingEffort && !_state.Features.ShowsSpentEffort)
        {
            return false;
        }

        return !(_state.Features.HidesEmptyEffortBubbles) || hasAnyEffortSet;
    }

    private void AppendStageEffortBubbles(Panel metrics, StageDefinition stage, bool splitForCollapsed)
    {
        if (_state is null
            || !ShouldShowEffortBubbles(EffortAggregates.StageHasAnyEffortSet(_state, _workFile, stage.Id)))
        {
            return;
        }

        var remaining = EffortAggregates.StageRemaining(_state, _workFile, stage.Id);
        var spent = EffortAggregates.StageSpent(_state, _workFile, stage.Id);
        // Collapsed strips are tight — number only; expanded headers keep the suffix.
        var suffix = splitForCollapsed ? null : _state.EffortSuffix;
        var showRemaining = _state.Features.ShowsRemainingEffort;
        var showSpent = _state.Features.ShowsSpentEffort;

        if (showRemaining && showSpent && splitForCollapsed)
        {
            var left = CreateRoundBubble(
                CreateEffortAmountContent(
                    sandAtTop: true,
                    EffortFormat.FormatLeftLabel(remaining, suffix, ceilingWhole: true)),
                effortBubble: true);
            ToolTip.SetTip(left, "Remaining effort in this stage");
            metrics.Children.Add(left);

            var done = CreateRoundBubble(
                CreateEffortAmountContent(
                    sandAtTop: false,
                    EffortFormat.FormatDoneLabel(spent, suffix, ceilingWhole: true)),
                effortBubble: true);
            ToolTip.SetTip(done, "Spent effort in this stage");
            metrics.Children.Add(done);
            return;
        }

        var bubble = CreateEffortSummaryBubble(
            remaining,
            spent,
            suffix,
            showRemaining,
            showSpent,
            elevateOnCard: false,
            remainingTip: "Remaining effort in this stage",
            spentTip: "Spent effort in this stage",
            combinedTip: "Remaining and spent effort in this stage",
            ceilingWhole: splitForCollapsed);
        if (bubble is not null)
        {
            metrics.Children.Add(bubble);
        }
    }

    private Control? CreateBucketEffortCluster(CardRecord bucket)
    {
        if (_state is null
            || !ShouldShowEffortBubbles(EffortAggregates.BucketHasAnyEffortSet(_state, _workFile, bucket.Id)))
        {
            return null;
        }

        return CreateEffortSummaryBubble(
            EffortAggregates.BucketRemaining(_state, _workFile, bucket.Id),
            EffortAggregates.BucketSpent(_state, _workFile, bucket.Id),
            _state.EffortSuffix,
            _state.Features.ShowsRemainingEffort,
            _state.Features.ShowsSpentEffort,
            elevateOnCard: true,
            remainingTip: "Remaining effort in this bucket",
            spentTip: "Spent effort in this bucket",
            combinedTip: "Remaining and spent effort in this bucket");
    }

    private Border? CreateEffortSummaryBubble(
        decimal remaining,
        decimal spent,
        string? suffix,
        bool showRemaining,
        bool showSpent,
        bool elevateOnCard,
        string remainingTip,
        string spentTip,
        string combinedTip,
        bool ceilingWhole = false)
    {
        if (showRemaining && showSpent)
        {
            var bubble = CreateRoundBubble(
                CreateCombinedEffortContent(
                    EffortFormat.FormatLeftLabel(remaining, suffix, ceilingWhole),
                    EffortFormat.FormatDoneLabel(spent, suffix, ceilingWhole)),
                elevateOnCard,
                effortBubble: true);
            ToolTip.SetTip(bubble, combinedTip);
            return bubble;
        }

        if (showRemaining)
        {
            var bubble = CreateRoundBubble(
                CreateEffortAmountContent(
                    sandAtTop: true,
                    EffortFormat.FormatLeftLabel(remaining, suffix, ceilingWhole)),
                elevateOnCard,
                effortBubble: true);
            ToolTip.SetTip(bubble, remainingTip);
            return bubble;
        }

        if (showSpent)
        {
            var bubble = CreateRoundBubble(
                CreateEffortAmountContent(
                    sandAtTop: false,
                    EffortFormat.FormatDoneLabel(spent, suffix, ceilingWhole)),
                elevateOnCard,
                effortBubble: true);
            ToolTip.SetTip(bubble, spentTip);
            return bubble;
        }

        return null;
    }

    private void OpenBucket(string bucketId, KeyModifiers modifiers = KeyModifiers.None)
    {
        ApplyOpenBucketSelection(bucketId, modifiers);
        _openBucketId = bucketId;
        RenderBoardAfterPointer();
    }

    /// <summary>
    /// Open a closed bucket from its face click / keyboard activate.
    /// Plain click replaces the selection; Ctrl/Cmd toggles; Shift range-selects.
    /// </summary>
    private void OpenBucketFromFace(CardRecord bucket, KeyModifiers modifiers)
    {
        ApplyOpenBucketSelection(bucket.Id, modifiers);
        if (FindCardControl(bucket.Id) is { } card)
        {
            card.Focus();
        }

        _openBucketId = bucket.Id;
        RenderBoardAfterPointer();
    }

    private void ApplyOpenBucketSelection(string bucketId, KeyModifiers modifiers)
    {
        if (IsRangeSelectModifier(modifiers) || IsMultiSelectModifier(modifiers))
        {
            if (TryGetLiveCard(bucketId, out var card) && card is not null)
            {
                ApplyCardSelectionModifiers(card, modifiers);
            }

            return;
        }

        SelectCardExclusive(bucketId);
    }

    private bool IsBucketOpen(string bucketId) =>
        !string.IsNullOrWhiteSpace(_openBucketId)
        && string.Equals(_openBucketId, bucketId, StringComparison.OrdinalIgnoreCase);

    private void CloseOpenBucket()
    {
        if (_openBucketId is null)
        {
            return;
        }

        _openBucketId = null;
        RenderBoardAfterPointer();
    }

    /// <summary>
    /// Rebuild after the current pointer event finishes so a layout shift from
    /// opening the split cannot deliver the same click onto another card.
    /// </summary>
    private void RenderBoardAfterPointer()
    {
        Dispatcher.UIThread.Post(RenderBoard, DispatcherPriority.Background);
    }

    private void PruneOpenBucket()
    {
        if (_state is null || string.IsNullOrWhiteSpace(_openBucketId))
        {
            _openBucketId = null;
            return;
        }

        var bucket = _state.Cards.FirstOrDefault(card =>
            string.Equals(card.Id, _openBucketId, StringComparison.OrdinalIgnoreCase));
        if (bucket is null || bucket.IsArchived || !DodaluBoardRules.IsBucket(bucket))
        {
            _openBucketId = null;
        }
    }

    private Control CreateStageCardsHost(
        StageDefinition stage,
        IReadOnlyList<CardRecord> cards,
        int widthUnits,
        Control? trailingGhost = null) =>
        CreatePackedCardsHost(
            stage,
            cards,
            widthUnits,
            control => AttachCardDropHandlers(control, stage.Id),
            trailingGhost: trailingGhost);

    private Control CreatePackedCardsHost(
        StageDefinition stage,
        IReadOnlyList<CardRecord> cards,
        int widthUnits,
        Action<Control> attachDrops,
        Thickness? contentMargin = null,
        Control? emptyTrailing = null,
        IBrush? emptyForeground = null,
        Control? trailingGhost = null)
    {
        var margin = contentMargin ?? new Thickness(0, 0, 12, 0);
        // Keep card content inset from the scrollbar, but let the ScrollViewer (and its
        // bar) reach the column's right edge instead of sitting inside outer padding.
        if (cards.Count == 0 && trailingGhost is null)
        {
            return CreateEmptyCardsHost(stage, margin, attachDrops, emptyTrailing, emptyForeground);
        }

        if (widthUnits <= 1)
        {
            var stack = new StackPanel
            {
                Spacing = 10,
                Margin = margin
            };
            attachDrops(stack);
            if (cards.Count == 0)
            {
                stack.Children.Add(CreateEmptyCardsLine(stage, emptyTrailing, emptyForeground));
            }

            foreach (var card in cards)
            {
                stack.Children.Add(CreateCard(card));
            }

            if (trailingGhost is not null)
            {
                stack.Children.Add(trailingGhost);
            }

            return stack;
        }

        // Pack into the currently shortest stack so earlier cards stay higher and
        // uneven card heights do not force a scrollbar while another stack has room.
        var columns = string.Join(",", Enumerable.Repeat("*", widthUnits));
        var host = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions(columns),
            ColumnSpacing = ColumnStackSpacing,
            Margin = margin
        };
        var stacks = new StackPanel[widthUnits];
        for (var index = 0; index < widthUnits; index++)
        {
            var stack = new StackPanel { Spacing = 10 };
            attachDrops(stack);
            stacks[index] = stack;
            host.Children.Add(stack.WithGridColumn(index));
        }

        if (cards.Count == 0)
        {
            stacks[0].Children.Add(CreateEmptyCardsLine(stage, emptyTrailing, emptyForeground));
        }

        var cardControls = cards.Select(CreateCard).ToList();
        var measureSize = new Size(ColumnStackInnerWidth, double.PositiveInfinity);
        var heights = new double[cardControls.Count];
        for (var index = 0; index < cardControls.Count; index++)
        {
            cardControls[index].Measure(measureSize);
            heights[index] = cardControls[index].DesiredSize.Height;
        }

        var assignments = AssignCardsToStacks(heights, widthUnits, stackSpacing: 10);
        for (var index = 0; index < cardControls.Count; index++)
        {
            stacks[assignments[index]].Children.Add(cardControls[index]);
        }

        if (trailingGhost is not null)
        {
            stacks[IndexOfShortestStack(stacks)].Children.Add(trailingGhost);
        }

        return host;
    }

    private Control CreateEmptyCardsHost(
        StageDefinition stage,
        Thickness margin,
        Action<Control> attachDrops,
        Control? emptyTrailing,
        IBrush? emptyForeground)
    {
        var empty = new StackPanel
        {
            Spacing = 10,
            Margin = margin
        };
        attachDrops(empty);
        empty.Children.Add(CreateEmptyCardsLine(stage, emptyTrailing, emptyForeground));
        return empty;
    }

    private Control CreateEmptyCardsLine(
        StageDefinition stage,
        Control? emptyTrailing,
        IBrush? emptyForeground)
    {
        var emptyInk = emptyForeground ?? ColumnInk(stage.BackgroundColor);
        var emptyLine = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0)
        };
        emptyLine.Children.Add(new TextBlock
        {
            Text = "No cards",
            // Full-contrast ink against the opacity-blended column face (muted washes out
            // on bright custom stage colors).
            Foreground = emptyInk,
            Opacity = 0.85,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (emptyTrailing is not null)
        {
            emptyLine.Children.Add(emptyTrailing);
        }

        return emptyLine;
    }

    private static int IndexOfShortestStack(IReadOnlyList<StackPanel> stacks)
    {
        var best = 0;
        var bestHeight = double.PositiveInfinity;
        var measureSize = new Size(ColumnStackInnerWidth, double.PositiveInfinity);
        for (var index = 0; index < stacks.Count; index++)
        {
            stacks[index].Measure(measureSize);
            var height = stacks[index].DesiredSize.Height;
            if (height < bestHeight)
            {
                bestHeight = height;
                best = index;
            }
        }

        return best;
    }

    internal static double ResolveStageColumnPixelWidth(int widthUnits)
    {
        var stacks = DodaluBoardRules.NormalizeStageWidth(widthUnits);
        return 12
            + (stacks * ColumnStackInnerWidth)
            + ((stacks - 1) * ColumnStackSpacing)
            + 12;
    }

    internal static int SnapStageWidthUnits(double pixelWidth)
    {
        var best = StageDefinition.MinWidth;
        var bestDistance = double.MaxValue;
        for (var width = StageDefinition.MinWidth; width <= StageDefinition.MaxWidth; width++)
        {
            var distance = Math.Abs(ResolveStageColumnPixelWidth(width) - pixelWidth);
            if (distance >= bestDistance)
            {
                continue;
            }

            bestDistance = distance;
            best = width;
        }

        return best;
    }

    internal static int PreviewStageWidthUnits(int startWidthUnits, double deltaPixels)
    {
        var startPixels = ResolveStageColumnPixelWidth(startWidthUnits);
        return SnapStageWidthUnits(startPixels + deltaPixels);
    }

    /// <summary>
    /// Assigns each card (in order) to the shortest stack. Ties prefer the leftmost
    /// stack, which matches across-then-down when all card heights are equal.
    /// </summary>
    internal static IReadOnlyList<int> AssignCardsToStacks(
        IReadOnlyList<double> cardHeights,
        int widthUnits,
        double stackSpacing = 10)
    {
        var stacks = DodaluBoardRules.NormalizeStageWidth(widthUnits);
        if (cardHeights.Count == 0)
        {
            return [];
        }

        var stackHeights = new double[stacks];
        var assignments = new int[cardHeights.Count];
        for (var index = 0; index < cardHeights.Count; index++)
        {
            var target = 0;
            for (var stack = 1; stack < stacks; stack++)
            {
                if (stackHeights[stack] < stackHeights[target])
                {
                    target = stack;
                }
            }

            assignments[index] = target;
            var cardHeight = Math.Max(0, cardHeights[index]);
            stackHeights[target] += stackHeights[target] > 0 ? stackSpacing + cardHeight : cardHeight;
        }

        return assignments;
    }

    internal static IReadOnlyList<int> AssignCardsToStacks(int cardCount, int widthUnits)
    {
        // Equal heights → leftmost-shortest packing equals across-then-down.
        return AssignCardsToStacks(
            Enumerable.Repeat(1.0, Math.Max(0, cardCount)).ToArray(),
            widthUnits);
    }

    private int ResolveStageWidthUnits(StageDefinition stage)
    {
        if (_columnResizeStageId is not null
            && string.Equals(_columnResizeStageId, stage.Id, StringComparison.OrdinalIgnoreCase))
        {
            return DodaluBoardRules.NormalizeStageWidth(_columnResizePreviewWidth);
        }

        return DodaluBoardRules.NormalizeStageWidth(stage.Width);
    }

    private Control WrapColumnWithWidthResizeGrips(Control column, StageDefinition stage, double pixelWidth)
    {
        var host = new Panel
        {
            Width = pixelWidth,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        host.Children.Add(column);
        host.Children.Add(CreateColumnWidthResizeGrip(stage, isRightEdge: false));
        host.Children.Add(CreateColumnWidthResizeGrip(stage, isRightEdge: true));
        return host;
    }

    private Border CreateColumnWidthResizeGrip(StageDefinition stage, bool isRightEdge)
    {
        var grip = new Border
        {
            Width = 8,
            Background = Brushes.Transparent,
            Cursor = ColumnResizeCursor,
            HorizontalAlignment = isRightEdge ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch,
            ZIndex = 20
        };
        ToolTip.SetTip(grip, "Drag to resize stage width");

        grip.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
            {
                return;
            }

            BeginColumnWidthResize(stage, isRightEdge, args.GetPosition(_board).X);
            args.Pointer.Capture(this);
            args.Handled = true;
        };

        return grip;
    }

    private void BeginColumnWidthResize(StageDefinition stage, bool isRightEdge, double startX)
    {
        _columnResizeStageId = stage.Id;
        _columnResizeRightEdge = isRightEdge;
        _columnResizeStartX = startX;
        _columnResizeStartWidth = DodaluBoardRules.NormalizeStageWidth(stage.Width);
        _columnResizePreviewWidth = _columnResizeStartWidth;
        // Capture is on the dashboard, so keep the splitter cursor on this control
        // for the whole gesture (including mid-drag board re-renders).
        Cursor = ColumnResizeCursor;
    }

    private void OnColumnWidthResizePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_columnResizeStageId is null)
        {
            return;
        }

        var delta = e.GetPosition(_board).X - _columnResizeStartX;
        if (!_columnResizeRightEdge)
        {
            delta = -delta;
        }

        var snapped = PreviewStageWidthUnits(_columnResizeStartWidth, delta);
        if (snapped == _columnResizePreviewWidth)
        {
            e.Handled = true;
            return;
        }

        _columnResizePreviewWidth = snapped;
        RenderBoard();
        Cursor = ColumnResizeCursor;
        e.Handled = true;
    }

    private void OnColumnWidthResizePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_columnResizeStageId is null)
        {
            return;
        }

        if (ReferenceEquals(e.Pointer.Captured, this))
        {
            e.Pointer.Capture(null);
        }

        FinishColumnWidthResize();
        e.Handled = true;
    }

    private void OnColumnWidthResizePointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        FinishColumnWidthResize();
    }

    private void FinishColumnWidthResize()
    {
        if (_columnResizeStageId is null)
        {
            return;
        }

        var stageId = _columnResizeStageId;
        var width = DodaluBoardRules.NormalizeStageWidth(_columnResizePreviewWidth);
        _columnResizeStageId = null;
        Cursor = Cursor.Default;

        var persisted = _state?.Stages
            .FirstOrDefault(stage => string.Equals(stage.Id, stageId, StringComparison.OrdinalIgnoreCase));
        var current = DodaluBoardRules.NormalizeStageWidth(persisted?.Width ?? StageDefinition.MinWidth);
        if (width != current)
        {
            ColumnWidthChangedRequested?.Invoke(this, new StageWidthChangedRequest(stageId, width));
            return;
        }

        RenderBoard();
    }

    private bool IsStageCollapsed(string stageId)
    {
        return !_isBoardEditing && _collapsedStageIds.Contains(stageId);
    }

    private void ToggleStageCollapsed(string stageId)
    {
        if (_isBoardEditing || string.IsNullOrWhiteSpace(stageId))
        {
            return;
        }

        if (!_collapsedStageIds.Remove(stageId))
        {
            _collapsedStageIds.Add(stageId);
        }

        CollapsedStagesChanged?.Invoke(this, CollapsedStageIds);
        RenderBoard();
    }

    private void PruneCollapsedStages()
    {
        if (_state is null || _collapsedStageIds.Count == 0)
        {
            return;
        }

        var known = _state.Stages
            .Select(stage => stage.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _collapsedStageIds.RemoveWhere(id => !known.Contains(id));
    }

    private void PruneStageTagFilters()
    {
        if (_state is null || _stageTagFilters.Count == 0)
        {
            return;
        }

        var known = _state.Stages
            .Select(stage => stage.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var stageId in _stageTagFilters.Keys.ToList())
        {
            if (!known.Contains(stageId))
            {
                _stageTagFilters.Remove(stageId);
            }
        }
    }

    internal static double CollapsedColumnPixelWidth => CollapsedColumnWidth;

    private Control CreateColumnDragHandle(StageDefinition stage, Control columnGhost)
    {
        var ordered = _state?.Stages.OrderBy(item => item.Index).Select(item => item.Id).ToList() ?? [];
        var index = ordered.FindIndex(id => string.Equals(id, stage.Id, StringComparison.OrdinalIgnoreCase));
        var canMoveLeft = index > 0;
        var canMoveRight = index >= 0 && index < ordered.Count - 1;
        var ink = ColumnInk(stage.BackgroundColor);
        var muted = ColumnMutedInk(stage.BackgroundColor);

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 4
        };

        if (canMoveLeft)
        {
            var moveLeft = CreateIconButton(ChevronLeftIconPath, "Move stage left", 28, ink);
            moveLeft.Click += (_, _) => MoveColumnLeftRequested?.Invoke(this, stage.Id);
            row.Children.Add(moveLeft);
        }

        var grip = new Border
        {
            Height = 14,
            MinWidth = 80,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            Child = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(GripBarIconPath),
                Fill = muted,
                Width = 56,
                Height = 10,
                Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        ToolTip.SetTip(grip, "Drag to reorder stage");
        WireDragSource(grip, ColumnDragPrefix + stage.Id, columnGhost);
        row.Children.Add(grip.WithGridColumn(1));

        if (canMoveRight)
        {
            var moveRight = CreateIconButton(ChevronRightIconPath, "Move stage right", 28, ink);
            moveRight.Click += (_, _) => MoveColumnRightRequested?.Invoke(this, stage.Id);
            row.Children.Add(moveRight.WithGridColumn(2));
        }

        return row;
    }

    private Control CreateStageHeader(
        StageDefinition stage,
        IReadOnlyList<CardRecord> cards,
        IReadOnlyList<CardRecord> visibleCards,
        out Control[] hoverActions)
    {
        var titleHost = new ContentControl
        {
            Content = CreateTitleDisplay(stage),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ClipToBounds = true,
            Tag = stage.Id,
            Classes = { "dodalu-stage-title-host" }
        };

        // Title hit-target alone (collapse / rename); count sits beside it, not inside.
        var titleArea = new Border
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            BorderBrush = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ClipToBounds = true,
            Child = titleHost
        };

        if (_isBoardEditing)
        {
            titleArea.PointerPressed += (_, args) =>
            {
                if (titleHost.Content is TextBox)
                {
                    return;
                }

                if (!args.GetCurrentPoint(titleArea).Properties.IsLeftButtonPressed)
                {
                    return;
                }

                BeginInlineTitleEdit(stage, titleHost);
                args.Handled = true;
            };
            titleArea.Tag = stage.Id;
            WireStageKeyboardTarget(titleArea, stage.Id, () =>
            {
                if (titleHost.Content is not TextBox)
                {
                    BeginInlineTitleEdit(stage, titleHost);
                }
            });
            titleArea.ContextMenu = CreateColumnContextMenu(stage, titleArea);
        }
        else
        {
            titleArea.Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(titleArea, "Collapse stage");
            titleArea.PointerPressed += (_, args) =>
            {
                if (!args.GetCurrentPoint(titleArea).Properties.IsLeftButtonPressed)
                {
                    return;
                }

                _keyboardFocusStageId = stage.Id;
                _keyboardFocusCardId = null;
                ToggleStageCollapsed(stage.Id);
                args.Handled = true;
            };
            titleArea.Tag = stage.Id;
            WireStageKeyboardTarget(titleArea, stage.Id, () => ToggleStageCollapsed(stage.Id));
            titleArea.ContextMenu = CreateColumnContextMenu(stage, titleArea);
        }

        var showTagFilters = _state?.Features.ShowsStageTagFilters != false;
        var columnTags = showTagFilters ? CollectColumnTags(cards, _state?.Tags ?? []) : [];
        var hasUntaggedCards = showTagFilters && cards.Any(IsUntaggedCard);
        var filterChips = showTagFilters
            ? CreateStageFilterChips(stage.Id, columnTags, hasUntaggedCards)
            : null;

        Control? countBubble = null;
        var showCardCounts = _state?.Features.ShowsStageCardCounts != false;
        if (showCardCounts)
        {
            var workCount = CountWorkCardsInStageList(visibleCards);
            var totalWorkCount = CountWorkCardsInStageList(cards);
            countBubble = CreateCardCountBubble(workCount);
            ToolTip.SetTip(
                countBubble,
                workCount == totalWorkCount
                    ? $"{workCount} work cards in {BoardColorPalette.DisplayStageTitle(stage.Title)}"
                    : $"{workCount} of {totalWorkCount} work cards in {BoardColorPalette.DisplayStageTitle(stage.Title)}");
        }

        var centerTitles = _state?.Features.CentersStageTitles == true;

        var titleRow = new Grid
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        if (centerTitles)
        {
            // Overlay: count stays top-left; title centers across the full column width.
            titleRow.ColumnDefinitions = new ColumnDefinitions("*");
            if (countBubble is not null)
            {
                countBubble.HorizontalAlignment = HorizontalAlignment.Left;
                countBubble.VerticalAlignment = VerticalAlignment.Center;
                countBubble.ZIndex = 1;
                titleRow.Children.Add(countBubble);
            }

            titleArea.HorizontalAlignment = HorizontalAlignment.Stretch;
            titleRow.Children.Add(titleArea);
        }
        else
        {
            titleRow.ColumnDefinitions = new ColumnDefinitions(countBubble is null ? "*" : "Auto,*");
            titleRow.ColumnSpacing = 8;
            if (countBubble is not null)
            {
                countBubble.VerticalAlignment = VerticalAlignment.Center;
                titleRow.Children.Add(countBubble);
                Grid.SetColumn(titleArea, 1);
            }

            titleRow.Children.Add(titleArea);
        }

        var metrics = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        AppendStageEffortBubbles(metrics, stage, splitForCollapsed: false);

        if (filterChips is not null)
        {
            filterChips.VerticalAlignment = VerticalAlignment.Center;
            metrics.Children.Add(filterChips);
        }

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var headerInk = ColumnInk(stage.BackgroundColor);
        var hover = new List<Control>();
        if (showTagFilters && (columnTags.Count > 0 || hasUntaggedCards))
        {
            var filterButton = CreateIconButton(TagIconPath, "Filter by tags", 28, headerInk);
            // Filtering is inert while editing structure, but the setting lives in the Board
            // panel — keep the button on the header (disabled) so the choice stays visible.
            filterButton.IsEnabled = !_isBoardEditing;
            filterButton.Click += (_, args) =>
            {
                var filter = GetOrCreateStageTagFilter(stage.Id, columnTags, hasUntaggedCards);
                ShowTagFilterPopup(
                    filterButton,
                    filter,
                    columnTags,
                    hasUntaggedCards,
                    onPersist: () =>
                    {
                        var availableIds = columnTags
                            .Select(tag => tag.Id)
                            .ToHashSet(StringComparer.OrdinalIgnoreCase);
                        if (ShouldPersistStageFilter(filter, availableIds, hasUntaggedCards))
                        {
                            _stageTagFilters[stage.Id] = filter;
                        }
                        else
                        {
                            _stageTagFilters.Remove(stage.Id);
                        }
                    });
                args.Handled = true;
            };
            // Keep the filter button visible when a column override (or narrowed filter) is active.
            if (_stageTagFilters.ContainsKey(stage.Id)
                || IsTagFilterNarrowed(
                    stage.Id,
                    columnTags.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase),
                    hasUntaggedCards))
            {
                filterButton.IsVisible = true;
            }
            else
            {
                hover.Add(filterButton);
            }

            actions.Children.Add(filterButton);
        }

        var showHeaderCardOps = _state?.Features.UsesColumnHeaderCardOps != false;
        if (showHeaderCardOps && visibleCards.Count > 0)
        {
            if (_state is not null
                && _state.Stages.Any(candidate =>
                    !string.Equals(candidate.Id, stage.Id, StringComparison.OrdinalIgnoreCase)))
            {
                var moveAll = CreateIconButton(MoveAllIconPath, "Move all visible cards", 28, headerInk);
                moveAll.Click += (_, args) =>
                {
                    ShowMoveAllFlyout(moveAll, stage.Id);
                    args.Handled = true;
                };
                actions.Children.Add(moveAll);
                hover.Add(moveAll);
            }

            var useArchive = _state?.Features.UsesCardArchive != false;
            var deleteAll = CreateIconButton(
                useArchive ? DeleteAllIconPath : CloseIconPath,
                useArchive ? "Archive all visible cards" : "Delete all visible cards",
                28,
                headerInk);
            deleteAll.Click += (_, args) =>
            {
                RequestDeleteVisibleCards(stage, deleteAll);
                args.Handled = true;
            };
            actions.Children.Add(deleteAll);
            hover.Add(deleteAll);
        }

        if (_isBoardEditing)
        {
            var edit = CreateIconButton(EditIconPath, "Edit stage", 28, headerInk);
            edit.Click += (_, _) => UpdateColumnRequested?.Invoke(this, new ColumnEditLaunchRequest(stage, edit));
            actions.Children.Add(edit);
        }

        hoverActions = hover.ToArray();

        const double headerActionSize = 28;
        var titleOnOwnRow = _state?.Features.PutsStageTitleOnOwnRow != false;
        var hasMetrics = metrics.Children.Count > 0;
        var hasActions = actions.Children.Count > 0;

        Control headerBody;
        if (titleOnOwnRow)
        {
            // Always reserve the actions row height so hover show/hide does not jump cards.
            var actionsRow = new Grid
            {
                MinHeight = headerActionSize,
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                ColumnSpacing = 8,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            Grid.SetColumn(metrics, 0);
            Grid.SetColumn(actions, 1);
            actionsRow.Children.Add(metrics);
            actionsRow.Children.Add(actions);

            headerBody = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    titleRow,
                    actionsRow
                }
            };
        }
        else
        {
            // Compact: count | truncating title | actions on one row; metrics below when present.
            titleArea.MinWidth = 0;
            titleHost.MinWidth = 0;
            titleRow.MinHeight = hasActions ? headerActionSize : 0;
            if (centerTitles)
            {
                // Overlay title centered across the column; count left, actions right.
                titleRow.ColumnDefinitions = new ColumnDefinitions("*");
                titleRow.ColumnSpacing = 0;
                titleArea.HorizontalAlignment = HorizontalAlignment.Stretch;
                Grid.SetColumn(titleArea, 0);
                if (countBubble is not null)
                {
                    countBubble.HorizontalAlignment = HorizontalAlignment.Left;
                    countBubble.VerticalAlignment = VerticalAlignment.Center;
                    countBubble.ZIndex = 1;
                    Grid.SetColumn(countBubble, 0);
                }

                actions.HorizontalAlignment = HorizontalAlignment.Right;
                actions.ZIndex = 1;
                Grid.SetColumn(actions, 0);
                titleRow.Children.Add(actions);
            }
            else
            {
                var titleCols = countBubble is null ? "*,Auto" : "Auto,*,Auto";
                titleRow.ColumnDefinitions = new ColumnDefinitions(titleCols);
                titleRow.ColumnSpacing = 8;
                if (countBubble is not null)
                {
                    Grid.SetColumn(titleArea, 1);
                    Grid.SetColumn(actions, 2);
                }
                else
                {
                    Grid.SetColumn(titleArea, 0);
                    Grid.SetColumn(actions, 1);
                }

                titleRow.Children.Add(actions);
            }

            headerBody = hasMetrics
                ? new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        titleRow,
                        metrics
                    }
                }
                : titleRow;
        }

        headerBody.Classes.Add("dodalu-column-header");
        return headerBody;
    }

    private Control CreateGhostAddCard(string tooltip, Action<Control> onLaunch)
    {
        var ink = MutedBrush();
        // Near-opaque fill so the whole dashed box hit-tests (Transparent Fluent
        // Button chrome only receives clicks on the + icon content).
        var fill = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128));
        var outline = new Avalonia.Controls.Shapes.Rectangle
        {
            Stroke = ink,
            StrokeThickness = 1.5,
            StrokeDashArray = new AvaloniaList<double> { 4, 3 },
            RadiusX = 8,
            RadiusY = 8,
            Fill = Brushes.Transparent,
            IsHitTestVisible = false
        };
        var plus = new PathIcon
        {
            Data = Geometry.Parse(PlusIconPath),
            Width = 18,
            Height = 18,
            Foreground = ink,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        var host = new Border
        {
            MinHeight = 52,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = fill,
            CornerRadius = new CornerRadius(8),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Panel
            {
                Children = { outline, plus }
            }
        };
        host.Classes.Add("dodalu-ghost-add");
        ToolTip.SetTip(host, tooltip);

        void ApplyGhostFocus(bool focused)
        {
            outline.Stroke = focused ? DodaluBrand.AccentYellowBrush : ink;
            outline.StrokeThickness = focused ? 2.5 : 1.5;
            outline.StrokeDashArray = focused ? null : new AvaloniaList<double> { 4, 3 };
            plus.Foreground = focused ? DodaluBrand.AccentYellowBrush : ink;
        }

        void Launch() => onLaunch(host);

        host.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(host).Properties.IsLeftButtonPressed)
            {
                return;
            }

            args.Handled = true;
            Launch();
        };
        host.GotFocus += (_, _) => ApplyGhostFocus(focused: true);
        host.LostFocus += (_, _) => ApplyGhostFocus(focused: false);
        host.Focusable = true;
        KeyboardFocusNavigation.MarkTarget(host, Launch);
        return host;
    }

    private int CountWorkCardsInStageList(IReadOnlyList<CardRecord> stageItems)
    {
        if (_state is null)
        {
            return stageItems.Count(card => !DodaluBoardRules.IsBucket(card));
        }

        var count = 0;
        foreach (var item in stageItems)
        {
            if (DodaluBoardRules.IsBucket(item))
            {
                count += DodaluBoardRules.ActiveChildren(_state, item.Id)
                    .Count(child => !DodaluBoardRules.IsBucket(child));
            }
            else
            {
                count++;
            }
        }

        return count;
    }

    internal static string? VisibleStageTitle(string? title, bool isBoardEditing)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return isBoardEditing ? BoardColorPalette.DisplayStageTitle(title) : null;
        }

        return title.Trim();
    }

    private Control CreateTitleDisplay(StageDefinition stage)
    {
        var text = VisibleStageTitle(stage.Title, _isBoardEditing);
        if (text is null)
        {
            return new TextBlock
            {
                IsVisible = false
            };
        }

        var untitled = string.IsNullOrWhiteSpace(stage.Title);
        var block = new TextBlock
        {
            Text = text,
            FontSize = 17,
            FontWeight = untitled ? FontWeight.Normal : FontWeight.Bold,
            Foreground = untitled
                ? ColumnMutedInk(stage.BackgroundColor)
                : ColumnInk(stage.BackgroundColor),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1
        };
        ApplyCenteredStageTitle(block, _state?.Features.CentersStageTitles == true);
        return block;
    }

    internal static void ApplyCenteredStageTitle(TextBlock text, bool center)
    {
        if (!center)
        {
            return;
        }

        text.TextAlignment = TextAlignment.Center;
        text.HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    /// <summary>
    /// Centered titles paint across the column with the count and actions overlaid.
    /// An inline editor needs a real middle column so the box sits between those icons.
    /// Returns an action that puts the overlay back, or null when the row is not an overlay.
    /// </summary>
    internal static Action? ReserveCenteredTitleEditorSlot(Control titleHost)
    {
        if (titleHost.Parent is not Border titleArea || titleArea.Parent is not Grid titleRow)
        {
            return null;
        }

        if (titleRow.ColumnDefinitions.Count != 1)
        {
            return null;
        }

        Control? left = null;
        Control? right = null;
        foreach (var child in titleRow.Children.OfType<Control>())
        {
            if (ReferenceEquals(child, titleArea))
            {
                continue;
            }

            if (child.HorizontalAlignment == HorizontalAlignment.Left && left is null)
            {
                left = child;
            }
            else if (child.HorizontalAlignment == HorizontalAlignment.Right && right is null)
            {
                right = child;
            }
        }

        if (left is null && right is null)
        {
            return null;
        }

        var previousColumns = titleRow.ColumnDefinitions;
        var previousSpacing = titleRow.ColumnSpacing;
        var previous = titleRow.Children.OfType<Control>()
            .Select(child => (
                child,
                Column: Grid.GetColumn(child),
                child.ZIndex,
                child.HorizontalAlignment))
            .ToList();

        var columns = left is not null && right is not null
            ? "Auto,*,Auto"
            : left is not null
                ? "Auto,*"
                : "*,Auto";
        titleRow.ColumnDefinitions = new ColumnDefinitions(columns);
        titleRow.ColumnSpacing = 8;

        var column = 0;
        if (left is not null)
        {
            left.ZIndex = 0;
            Grid.SetColumn(left, column++);
        }

        titleArea.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(titleArea, column++);

        if (right is not null)
        {
            right.ZIndex = 0;
            Grid.SetColumn(right, column);
        }

        return () =>
        {
            if (!ReferenceEquals(titleArea.Parent, titleRow))
            {
                return;
            }

            titleRow.ColumnDefinitions = previousColumns;
            titleRow.ColumnSpacing = previousSpacing;
            foreach (var (child, childColumn, zIndex, alignment) in previous)
            {
                if (!titleRow.Children.Contains(child))
                {
                    continue;
                }

                child.ZIndex = zIndex;
                child.HorizontalAlignment = alignment;
                Grid.SetColumn(child, childColumn);
            }
        };
    }

    private void BeginInlineTitleEdit(StageDefinition stage, ContentControl host)
    {
        _commitInlineTitleEdit?.Invoke();

        var centerTitles = _state?.Features.CentersStageTitles == true;
        var box = new TextBox
        {
            Text = stage.Title ?? "",
            FontSize = 17,
            FontWeight = FontWeight.Bold,
            MinHeight = 32,
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            TextAlignment = centerTitles ? TextAlignment.Center : TextAlignment.Left
        };
        var restoreEditorSlot = ReserveCenteredTitleEditorSlot(host);

        var committed = false;
        void Commit()
        {
            if (committed)
            {
                return;
            }

            committed = true;
            if (ReferenceEquals(_inlineTitleEditBox, box))
            {
                ClearInlineTitleEditTracking();
            }

            restoreEditorSlot?.Invoke();
            restoreEditorSlot = null;

            var next = box.Text?.Trim() ?? "";
            var preview = new StageDefinition
            {
                Id = stage.Id,
                Title = next,
                Index = stage.Index,
                BackgroundColor = stage.BackgroundColor,
                Width = stage.Width
            };
            host.Content = CreateTitleDisplay(preview);
            if (!string.Equals(next, stage.Title ?? "", StringComparison.Ordinal))
            {
                ColumnTitleChangedRequested?.Invoke(this, new StageTitleChangedRequest(stage.Id, next));
            }
        }

        void Cancel()
        {
            if (committed)
            {
                return;
            }

            committed = true;
            if (ReferenceEquals(_inlineTitleEditBox, box))
            {
                ClearInlineTitleEditTracking();
            }

            restoreEditorSlot?.Invoke();
            restoreEditorSlot = null;
            host.Content = CreateTitleDisplay(stage);
        }

        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                Commit();
                args.Handled = true;
            }
            else if (args.Key == Key.Escape)
            {
                Cancel();
                args.Handled = true;
            }
        };

        _inlineTitleEditBox = box;
        _commitInlineTitleEdit = Commit;
        host.Content = box;
        Dispatcher.UIThread.Post(
            () =>
            {
                if (committed || !ReferenceEquals(_inlineTitleEditBox, box))
                {
                    return;
                }

                box.Focus();
                box.SelectAll();
            },
            DispatcherPriority.Input);
    }

    private void OnInlineTitleEditPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_commitInlineTitleEdit is null || _inlineTitleEditBox is null)
        {
            return;
        }

        if (e.Source is Visual source
            && (ReferenceEquals(source, _inlineTitleEditBox)
                || _inlineTitleEditBox.IsVisualAncestorOf(source)))
        {
            return;
        }

        _commitInlineTitleEdit.Invoke();
    }

    private void MaybeAppendCardCoverImage(
        StackPanel content,
        CardRecord card,
        string slot,
        BoardFeatures features)
    {
        if (!string.Equals(features.CoverImagePositionMode, slot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        AppendCardCoverImage(content, card);
    }

    private void AppendCardCoverImage(StackPanel content, CardRecord card)
    {
        var cover = card.Attachments?.FirstOrDefault(a => a.ShowOnFace);
        if (cover is null || string.IsNullOrWhiteSpace(_projectRoot))
        {
            return;
        }

        var absolute = Path.GetFullPath(
            Path.Combine(_projectRoot, cover.Path.Replace('/', Path.DirectorySeparatorChar)));
        if (!File.Exists(absolute) || !CardAttachmentService.IsImagePath(cover.Path))
        {
            return;
        }

        try
        {
            content.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true,
                MaxHeight = 96,
                Child = new Image
                {
                    Source = new Bitmap(absolute),
                    Stretch = Stretch.UniformToFill,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    MaxHeight = 96
                }
            });
        }
        catch
        {
            // Corrupt/unreadable image — skip cover chrome.
        }
    }

    private void AppendCardAttachmentCount(StackPanel content, CardRecord card, BoardFeatures features)
    {
        if (!features.ShowsAttachmentCount)
        {
            return;
        }

        // Face image is shown on the card; do not count it toward the paperclip bubble.
        var count = card.Attachments?.Count(a => !a.ShowOnFace) ?? 0;
        if (count <= 0)
        {
            return;
        }

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(CreatePaperclipIcon());
        row.Children.Add(CreateBubbleText(count.ToString()));
        content.Children.Add(CreateRoundBubble(row, elevateOnCard: true));
    }

    private Control CreatePaperclipIcon()
    {
        const double size = 9;
        var ink = MutedBrush();
        return new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Avalonia.Controls.Shapes.Path
            {
                Width = 24,
                Height = 24,
                Stretch = Stretch.Uniform,
                Fill = ink,
                Data = Geometry.Parse(PaperclipIconPath)
            }
        };
    }

    private void ClearInlineTitleEditTracking()
    {
        _inlineTitleEditBox = null;
        _commitInlineTitleEdit = null;
    }

    private Control CreateCard(CardRecord card)
    {
        if (DodaluBoardRules.IsBucket(card))
        {
            return CreateBucketFace(card);
        }

        var expanded = IsCardReadExpanded(card.Id);
        var content = new StackPanel { Spacing = 6 };
        var features = _state?.Features ?? BoardFeatures.CreateDefault();
        var hasNumber = features.UsesNumbers;
        var tags = features.ShowsTagsOnCards ? CreateCardTagChips(card) : null;
        var hasTags = tags is not null;
        var hasDocument = features.UsesSpecs
            && BackingDocumentConventions.IsVersionedMarkdownPath(card.BackingDoc);
        var effort = CreateCardEffortCluster(card);
        var hasEffort = effort is not null;
        var hasLeadingMeta = hasNumber || hasTags || hasEffort;

        Action<bool>? setActionsExpanded = null;
        Control? actions = CreateCardFaceActions(
            card,
            showEdit: expanded,
            showDocument: hasDocument,
            interactive: !_isBoardEditing,
            out setActionsExpanded);
        if (actions is not null)
        {
            actions.Margin = new Thickness(4, 0, -2, 0);
        }

        if (hasLeadingMeta)
        {
            var meta = CreateCardMetaRow(card, hasNumber, effort, tags, actions);
            if (meta is not null)
            {
                content.Children.Add(meta);
            }

            MaybeAppendCardCoverImage(content, card, BoardCoverImagePosition.AboveTitle, features);
            content.Children.Add(CreateCardTitleBlock(card));
        }
        else if (actions is not null)
        {
            // No number/tags/effort: keep actions on the title row so we don't
            // reserve an empty meta strip. Hover growth overlays (fixed slot).
            MaybeAppendCardCoverImage(content, card, BoardCoverImagePosition.AboveTitle, features);
            var titleRow = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                ClipToBounds = false
            };
            var title = CreateCardTitleBlock(card);
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = new Thickness(0, 0, 4, 0);
            Grid.SetColumn(title, 0);
            actions.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(actions, 1);
            titleRow.Children.Add(title);
            titleRow.Children.Add(actions);
            content.Children.Add(titleRow);
        }
        else
        {
            MaybeAppendCardCoverImage(content, card, BoardCoverImagePosition.AboveTitle, features);
            content.Children.Add(CreateCardTitleBlock(card));
        }

        MaybeAppendCardCoverImage(content, card, BoardCoverImagePosition.BetweenTitleAndSummary, features);

        if (!string.IsNullOrWhiteSpace(card.Summary))
        {
            content.Children.Add(CreateCardSummaryControl(card.Summary, expanded));
        }

        MaybeAppendCardCoverImage(content, card, BoardCoverImagePosition.BelowSummary, features);

        if (expanded)
        {
            AppendExpandedCardNotes(content, card);
            AppendExpandedCardAttachments(content, card);
        }
        else
        {
            AppendCardAttachmentCount(content, card, features);
        }

        var body = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(10),
            ClipToBounds = false,
            Child = content,
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        var selected = IsCardSelected(card.Id);
        var border = new Border
        {
            Background = SurfaceBrush(),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = false,
            Child = body,
            Tag = card.Id
        };
        border.ContextMenu = CreateCardContextMenuHost(card, border);
        border.Classes.Add("dodalu-card");
        if (expanded)
        {
            border.Classes.Add("dodalu-card-expanded");
        }

        ApplyCardChrome(border, selected);
        WireCardKeyboard(border, card, archived: false);

        if (!_isBoardEditing && setActionsExpanded is not null)
        {
            border.PointerEntered += (_, _) => setActionsExpanded(true);
            border.PointerExited += (_, _) => setActionsExpanded(false);
        }

        if (card.Parent is { } parent
            && string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            AttachParentDropHandlers(border, parent);
        }
        else
        {
            AttachCardDropHandlers(border, card.StageId);
        }

        WireDragSource(
            body,
            CardDragPrefix + card.Id,
            border,
            onClick: modifiers => HandleCardClick(card, border, modifiers));

        return border;
    }

    private Control CreateBucketFace(CardRecord bucket)
    {
        if (IsBucketOpen(bucket.Id))
        {
            return CreateOpenBucketGhostFace(bucket);
        }

        Control? actions = null;
        var showEdit = !_isBoardEditing && IsSoleSelectedCard(bucket.Id);
        if (showEdit)
        {
            actions = CreateCardFaceActions(
                bucket,
                showEdit: true,
                showDocument: false,
                interactive: true,
                out _);
            if (actions is not null)
            {
                actions.Margin = new Thickness(4, 0, -2, 0);
            }
        }

        var content = new StackPanel { Spacing = 6 };
        var identity = CreateBucketIdentityContent(bucket, interactiveMeta: true, actions);
        if (identity is not null)
        {
            content.Children.Add(identity);
            content.Children.Add(CreateCardTitleBlock(bucket));
        }
        else
        {
            content.Children.Add(CreateBucketTitleRow(bucket, actions));
        }

        var body = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(10),
            ClipToBounds = false,
            Child = content,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var selected = IsCardSelected(bucket.Id);
        var border = new Border
        {
            Background = BucketSurfaceBrush(),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = false,
            Child = body,
            Tag = bucket.Id
        };
        border.ContextMenu = CreateCardContextMenuHost(bucket, border);
        border.Classes.Add("dodalu-card");
        border.Classes.Add("dodalu-bucket");
        ApplyCardChrome(border, selected);
        WireCardKeyboard(border, bucket, archived: false);
        AttachCardDropHandlers(border, bucket.StageId);
        WireDragSource(
            body,
            CardDragPrefix + bucket.Id,
            border,
            onClick: modifiers => HandleCardClick(bucket, border, modifiers));
        return border;
    }

    /// <summary>
    /// Title row used only when a bucket has no meta row, so the pencil still sits top-right.
    /// </summary>
    private Control CreateBucketTitleRow(CardRecord bucket, Control? actions)
    {
        if (actions is null)
        {
            return CreateCardTitleBlock(bucket);
        }

        var titleRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ClipToBounds = false
        };
        var title = CreateCardTitleBlock(bucket);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(0, 0, 4, 0);
        Grid.SetColumn(title, 0);
        actions.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(actions, 1);
        titleRow.Children.Add(title);
        titleRow.Children.Add(actions);
        return titleRow;
    }

    /// <summary>
    /// Card left in the stage while the bucket split is open. Painted with the
    /// open-bucket colors. Edit pencil shows when sole-selected.
    /// </summary>
    private Control CreateOpenBucketGhostFace(CardRecord bucket)
    {
        Control? actions = null;
        if (!_isBoardEditing && IsSoleSelectedCard(bucket.Id))
        {
            actions = CreateCardFaceActions(
                bucket,
                showEdit: true,
                showDocument: false,
                interactive: true,
                out _);
            if (actions is not null)
            {
                actions.Margin = new Thickness(4, 0, -2, 0);
            }
        }

        var content = new StackPanel { Spacing = 6 };
        var identity = CreateBucketIdentityContent(bucket, interactiveMeta: false, actions);
        if (identity is not null)
        {
            content.Children.Add(identity);
            content.Children.Add(CreateCardTitleBlock(bucket));
        }
        else
        {
            content.Children.Add(CreateBucketTitleRow(bucket, actions));
        }

        var body = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(10),
            ClipToBounds = false,
            Child = content,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var selected = IsCardSelected(bucket.Id);
        var border = new Border
        {
            Background = OpenBucketSurfaceBrush(),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = false,
            Child = body,
            Tag = bucket.Id
        };
        border.ContextMenu = CreateCardContextMenuHost(bucket, border);
        border.Classes.Add("dodalu-card");
        border.Classes.Add("dodalu-bucket");
        border.Classes.Add("dodalu-bucket-ghost");
        ApplyCardChrome(border, selected);
        // Focusable for keyboard nav / Tab order, but Enter does not open the editor.
        KeyboardFocusNavigation.MarkTarget(border);
        border.GotFocus += (_, _) =>
        {
            _keyboardFocusCardId = bucket.Id;
            _keyboardFocusStageId = null;
            ApplyCardChrome(border, IsCardSelected(bucket.Id));
        };
        border.LostFocus += (_, _) => ApplyCardChrome(border, IsCardSelected(bucket.Id));
        AttachCardDropHandlers(border, bucket.StageId);
        WireDragSource(
            body,
            CardDragPrefix + bucket.Id,
            border,
            onClick: modifiers => SelectOpenBucketGhost(bucket, modifiers));
        return border;
    }

    /// <summary>
    /// Clicking the stage card of an already-open bucket selects it again
    /// without closing the split.
    /// </summary>
    private void SelectOpenBucketGhost(CardRecord bucket, KeyModifiers modifiers)
    {
        ApplyOpenBucketSelection(bucket.Id, modifiers);
        if (FindCardControl(bucket.Id) is { } card)
        {
            card.Focus();
        }
    }

    private void HandleCardClick(CardRecord card, Control launcher, KeyModifiers modifiers)
    {
        if (DodaluBoardRules.IsBucket(card))
        {
            if (_isBoardEditing)
            {
                return;
            }

            // Face click opens the bucket. Edit is the pencil on the closed face.
            _ = launcher;
            OpenBucketFromFace(card, modifiers);
            return;
        }

        // Work cards: click selects (and expands when sole-selected). Edit is the pencil.
        ApplyCardSelectionModifiers(card, modifiers);
    }

    private void HandleArchivedCardClick(string cardId, KeyModifiers modifiers)
    {
        // Shift-range is live-column only; Ctrl/plain click still adjust selection.
        if (IsMultiSelectModifier(modifiers))
        {
            ToggleCardSelection(cardId);
            return;
        }

        SelectCardExclusive(cardId);
    }

    /// <summary>
    /// Applies Ctrl/Shift selection. Returns true when the click was selection-only
    /// (range or toggle) and the primary card action should be skipped.
    /// </summary>
    private bool ApplyCardSelectionModifiers(CardRecord card, KeyModifiers modifiers)
    {
        if (IsRangeSelectModifier(modifiers))
        {
            SelectCardRangeTo(card);
            return true;
        }

        if (IsMultiSelectModifier(modifiers))
        {
            ToggleCardSelection(card.Id);
            return true;
        }

        SelectCardExclusive(card.Id);
        return false;
    }

    public bool HasCardSelection => _selectedCardIds.Count > 0;

    public IReadOnlyList<string> SelectedCardIds => _selectedCardIds;

    public string? LastSelectedCardId => _lastSelectedCardId;

    public void ClearCardSelection()
    {
        if (_selectedCardIds.Count == 0)
        {
            _lastSelectedCardId = null;
            return;
        }

        var previous = _selectedCardIds.ToList();
        _selectedCardIds.Clear();
        _lastSelectedCardId = null;
        foreach (var id in previous)
        {
            ApplyCardSelectionChrome(id, selected: false);
        }

        RaiseCardSelectionChanged();
    }

    /// <summary>
    /// Replaces the in-memory selection without raising
    /// <see cref="CardSelectionChanged"/>.
    /// </summary>
    public void RestoreCardSelection(IEnumerable<string>? cardIds, string? lastSelectedCardId)
    {
        var previous = _selectedCardIds.ToList();
        var next = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in cardIds ?? [])
        {
            if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
            {
                continue;
            }

            next.Add(id);
        }

        _selectedCardIds.Clear();
        _selectedCardIds.AddRange(next);

        if (!string.IsNullOrWhiteSpace(lastSelectedCardId)
            && next.Exists(id =>
                string.Equals(id, lastSelectedCardId, StringComparison.OrdinalIgnoreCase)))
        {
            _lastSelectedCardId = lastSelectedCardId.Trim();
        }
        else
        {
            _lastSelectedCardId = next.Count > 0 ? next[^1] : null;
        }

        foreach (var id in previous)
        {
            if (!seen.Contains(id))
            {
                ApplyCardSelectionChrome(id, selected: false);
            }
        }

        foreach (var id in next)
        {
            ApplyCardSelectionChrome(id, selected: true);
        }

        SyncExpandedCardFaces();
    }

    /// <summary>
    /// Plain left-clicks on the board itself (columns, empty space, archive dock)
    /// clear card selection and keyboard focus. Header chrome, buttons, and overlay
    /// menus do not — a button press must not rebuild the card under the pointer
    /// before its click completes. Clicks on cards leave focus/selection to the card.
    /// </summary>
    private void OnBoardPointerPressedClearSelection(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || IsMultiSelectModifier(e.KeyModifiers)
            || IsRangeSelectModifier(e.KeyModifiers)
            || IsDodaluCardVisual(e.Source as Visual)
            || IsPointerFocusTarget(e.Source as Visual))
        {
            return;
        }

        if (FindContainingStageColumn(e.Source as Visual) is { } column
            && column.Tag is string stageId
            && !column.Classes.Contains("dodalu-archived-column"))
        {
            FocusStage(stageId);
            return;
        }

        if (HasCardSelection)
        {
            ClearCardSelection();
        }

        TryClearBoardKeyboardFocus();
    }

    private void FocusStage(string stageId)
    {
        if (string.IsNullOrWhiteSpace(stageId))
        {
            return;
        }

        _keyboardFocusStageId = stageId;
        _keyboardFocusCardId = null;
        if (FindKeyboardStageTarget(stageId) is { } target)
        {
            // Do not BringIntoView — a 1px scroll looks like the board dropped.
            target.Focus();
        }
    }

    /// <summary>
    /// Sole-selects a newly created work card so its expanded face is visible.
    /// </summary>
    public void SelectCreatedCard(string cardId)
    {
        if (string.IsNullOrWhiteSpace(cardId) || _state is null)
        {
            return;
        }

        var card = _state.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, cardId, StringComparison.OrdinalIgnoreCase));
        if (card is null || card.IsArchived || DodaluBoardRules.IsBucket(card))
        {
            return;
        }

        SelectCardExclusive(card.Id);
        if (FindCardControl(card.Id) is { } control)
        {
            control.Focus();
            control.BringIntoView();
        }
    }

    private static bool IsPointerFocusTarget(Visual? visual)
    {
        for (var current = visual; current is not null; current = current.GetVisualParent())
        {
            switch (current)
            {
                case ToggleButton:
                case Button:
                case TextBox:
                case ComboBox:
                case MenuItem:
                    return true;
                case InputElement { Focusable: true } input
                    when KeyboardNavigation.GetIsTabStop(input)
                         && current is not ScrollViewer
                         && current is not DashboardView:
                    return true;
            }
        }

        return false;
    }

    private static bool IsDodaluCardVisual(Visual? visual)
    {
        for (var current = visual; current is not null; current = current.GetVisualParent())
        {
            if (current is StyledElement { Classes: { } classes }
                && classes.Contains("dodalu-card"))
            {
                return true;
            }
        }

        return false;
    }

    private void PruneCardSelection()
    {
        if (_state is null)
        {
            _selectedCardIds.Clear();
            _lastSelectedCardId = null;
            return;
        }

        if (_selectedCardIds.Count == 0)
        {
            _lastSelectedCardId = null;
            return;
        }

        var existing = _state.Cards
            .Select(card => card.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _selectedCardIds.RemoveAll(id => !existing.Contains(id));
        if (_lastSelectedCardId is not null && !existing.Contains(_lastSelectedCardId))
        {
            _lastSelectedCardId = _selectedCardIds.Count > 0
                ? _selectedCardIds[^1]
                : null;
        }
    }

    private bool IsCardSelected(string cardId) =>
        !string.IsNullOrWhiteSpace(cardId)
        && _selectedCardIds.Exists(id =>
            string.Equals(id, cardId, StringComparison.OrdinalIgnoreCase));

    private static bool IsMultiSelectModifier(KeyModifiers modifiers) =>
        modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta);

    private static bool IsRangeSelectModifier(KeyModifiers modifiers) =>
        modifiers.HasFlag(KeyModifiers.Shift);

    private void ToggleCardSelection(string cardId)
    {
        if (string.IsNullOrWhiteSpace(cardId))
        {
            return;
        }

        var index = _selectedCardIds.FindIndex(id =>
            string.Equals(id, cardId, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            _selectedCardIds.RemoveAt(index);
            ApplyCardSelectionChrome(cardId, selected: false);
            if (string.Equals(_lastSelectedCardId, cardId, StringComparison.OrdinalIgnoreCase))
            {
                MoveLastSelected(_selectedCardIds.Count > 0 ? _selectedCardIds[^1] : null);
            }

            RaiseCardSelectionChanged();
            return;
        }

        _selectedCardIds.Add(cardId);
        MoveLastSelected(cardId);
        RaiseCardSelectionChanged();
    }

    private void SelectCardExclusive(string cardId)
    {
        if (string.IsNullOrWhiteSpace(cardId))
        {
            return;
        }

        if (_selectedCardIds.Count == 1
            && string.Equals(_selectedCardIds[0], cardId, StringComparison.OrdinalIgnoreCase))
        {
            MoveLastSelected(cardId);
            RaiseCardSelectionChanged();
            return;
        }

        ReplaceCardSelection([cardId]);
        MoveLastSelected(cardId);
    }

    private void SelectCardRangeTo(CardRecord target)
    {
        if (_state is null || string.IsNullOrWhiteSpace(target.Id))
        {
            return;
        }

        // Shift-click never removes from the selection. Clicking an already-selected
        // card only moves the range anchor ("last card clicked").
        if (IsCardSelected(target.Id))
        {
            MoveLastSelected(target.Id);
            RaiseCardSelectionChanged();
            return;
        }

        var anchorId = _lastSelectedCardId;
        if (string.IsNullOrWhiteSpace(anchorId)
            || !TryGetLiveCard(anchorId, out var anchor)
            || anchor is null
            || anchor.Parent?.EqualsParent(target.Parent) != true)
        {
            AddCardsToSelection([target.Id]);
            MoveLastSelected(target.Id);
            RaiseCardSelectionChanged();
            return;
        }

        var orderedIds = SiblingIdsForRange(target);
        var start = IndexOfCardId(orderedIds, anchorId);
        var end = IndexOfCardId(orderedIds, target.Id);
        if (start < 0 || end < 0)
        {
            AddCardsToSelection([target.Id]);
            MoveLastSelected(target.Id);
            RaiseCardSelectionChanged();
            return;
        }

        var range = new List<string>();
        if (start <= end)
        {
            for (var i = start; i <= end; i++)
            {
                range.Add(orderedIds[i]);
            }
        }
        else
        {
            for (var i = start; i >= end; i--)
            {
                range.Add(orderedIds[i]);
            }
        }

        AddCardsToSelection(range);
        MoveLastSelected(target.Id);
        RaiseCardSelectionChanged();
    }

    private void AddCardsToSelection(IReadOnlyList<string> cardIds)
    {
        var changed = false;
        foreach (var id in cardIds)
        {
            if (string.IsNullOrWhiteSpace(id) || IsCardSelected(id))
            {
                continue;
            }

            _selectedCardIds.Add(id);
            ApplyCardSelectionChrome(id, selected: true);
            changed = true;
        }

        if (changed)
        {
            RaiseCardSelectionChanged();
        }
    }

    private bool TryGetLiveCard(string cardId, out CardRecord? card)
    {
        card = _state?.Cards.FirstOrDefault(candidate =>
            !candidate.IsArchived
            && string.Equals(candidate.Id, cardId, StringComparison.OrdinalIgnoreCase));
        return card is not null;
    }

    private static int IndexOfCardId(IReadOnlyList<string> cardIds, string cardId)
    {
        for (var i = 0; i < cardIds.Count; i++)
        {
            if (string.Equals(cardIds[i], cardId, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private void ReplaceCardSelection(IReadOnlyList<string> cardIds)
    {
        var previous = _selectedCardIds.ToList();
        var next = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in cardIds)
        {
            if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
            {
                continue;
            }

            next.Add(id);
        }

        _selectedCardIds.Clear();
        _selectedCardIds.AddRange(next);

        foreach (var id in previous)
        {
            if (!seen.Contains(id))
            {
                ApplyCardSelectionChrome(id, selected: false);
            }
        }

        foreach (var id in next)
        {
            ApplyCardSelectionChrome(id, selected: true);
        }

        RaiseCardSelectionChanged();
    }

    private void RaiseCardSelectionChanged()
    {
        SyncExpandedCardFaces();
        CardSelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Sole selected work card (not a bucket) outside board-edit mode — full summary + attachments.
    /// </summary>
    private bool IsCardReadExpanded(string cardId) =>
        string.Equals(SoleSelectedExpandableCardId(), cardId, StringComparison.OrdinalIgnoreCase);

    private bool IsSoleSelectedCard(string cardId) =>
        string.Equals(SoleSelectedLiveCardId(), cardId, StringComparison.OrdinalIgnoreCase);

    private string? SoleSelectedLiveCardId()
    {
        if (_isBoardEditing || _selectedCardIds.Count != 1 || _state is null)
        {
            return null;
        }

        var id = _selectedCardIds[0];
        var card = _state.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));
        if (card is null || card.IsArchived)
        {
            return null;
        }

        return card.Id;
    }

    private string? SoleSelectedExpandableCardId()
    {
        var id = SoleSelectedLiveCardId();
        if (id is null || _state is null)
        {
            return null;
        }

        var card = _state.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));
        if (card is null || DodaluBoardRules.IsBucket(card))
        {
            return null;
        }

        return card.Id;
    }

    private void SyncExpandedCardFaces()
    {
        // Rebuild when sole selection changes so work cards expand/collapse and
        // bucket faces show/hide the edit pencil.
        var next = SoleSelectedLiveCardId();
        if (string.Equals(_renderedExpandedCardId, next, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var previous = _renderedExpandedCardId;
        _renderedExpandedCardId = next;
        if (!string.IsNullOrWhiteSpace(previous))
        {
            RebuildCardFace(previous);
        }

        if (!string.IsNullOrWhiteSpace(next)
            && !string.Equals(previous, next, StringComparison.OrdinalIgnoreCase))
        {
            RebuildCardFace(next);
        }
    }

    private void RebuildCardFace(string cardId)
    {
        if (_state is null || FindCardControl(cardId) is not Border old)
        {
            return;
        }

        var card = _state.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, cardId, StringComparison.OrdinalIgnoreCase));
        if (card is null)
        {
            return;
        }

        if (old.Parent is not Panel parent)
        {
            return;
        }

        var index = parent.Children.IndexOf(old);
        if (index < 0)
        {
            return;
        }

        var focused = old.IsKeyboardFocusWithin;
        var rebuilt = CreateCard(card);
        parent.Children[index] = rebuilt;
        if (focused && rebuilt is InputElement focusable)
        {
            Dispatcher.UIThread.Post(() => focusable.Focus(), DispatcherPriority.Input);
        }
    }

    private void RebuildWorkCardFace(string cardId) => RebuildCardFace(cardId);

    /// <summary>
    /// When dragging a selected card with a multi-selection, move the whole selection
    /// in selection order; otherwise move only the dragged card.
    /// </summary>
    private IReadOnlyList<string> GetDragMoveOrderedCardIds(string draggedCardId)
    {
        if (!IsCardSelected(draggedCardId) || _selectedCardIds.Count <= 1)
        {
            return [draggedCardId];
        }

        return _selectedCardIds.ToList();
    }

    private void ApplyCardSelectionChrome(string? cardId, bool selected)
    {
        if (string.IsNullOrWhiteSpace(cardId))
        {
            return;
        }

        var control = FindCardControl(cardId);
        if (control is not Border border)
        {
            return;
        }

        ApplyCardChrome(border, selected);
    }

    private void WireCardKeyboard(Border border, CardRecord card, bool archived)
    {
        KeyboardFocusNavigation.MarkTarget(
            border,
            () =>
            {
                if (archived)
                {
                    HandleArchivedCardClick(card.Id, KeyModifiers.None);
                    return;
                }

                HandleCardClick(card, border, KeyModifiers.None);
            });
        border.GotFocus += (_, _) =>
        {
            _keyboardFocusCardId = card.Id;
            _keyboardFocusStageId = null;
            ApplyCardChrome(border, IsCardSelected(card.Id));
        };
        border.LostFocus += (_, _) => ApplyCardChrome(border, IsCardSelected(card.Id));
    }

    private void ApplyCardChrome(Border border, bool selected)
    {
        var bucket = border.Classes.Contains("dodalu-bucket");
        var openBucketFace = border.Classes.Contains("dodalu-bucket-ghost");
        var fill = selected && UsesSelectionFill;
        border.Background = fill
            ? SelectionFillBrush()
            : openBucketFace ? OpenBucketSurfaceBrush()
            : bucket ? BucketSurfaceBrush()
            : CardSurfaceBrush();
        if (selected && !fill)
        {
            border.BorderBrush = SelectionBorderBrush();
            border.BorderThickness = new Thickness(2);
        }
        else
        {
            border.BorderBrush = DividerBrush();
            border.BorderThickness = new Thickness(1);
        }

        ApplyCardInk(border, selected, bucket, openBucketFace);
    }

    private void ApplyCardInk(Control root, bool selected, bool bucket, bool openBucketFace = false)
    {
        var primary = selected && UsesSelectionFill
            ? SelectionForegroundBrush()
            : openBucketFace ? OpenBucketForegroundBrush()
            : CardForegroundBrush(bucket);
        var muted = FadeInk(primary);
        ApplyCardInkRecursive(root, primary, muted);
    }

    private static void ApplyCardInkRecursive(Control root, IBrush primary, IBrush muted)
    {
        if (root.Classes.Contains("dodalu-fixed-ink"))
        {
            return;
        }

        if (root.Classes.Contains("dodalu-card-ink"))
        {
            SetControlForeground(root, primary);
        }
        else if (root.Classes.Contains("dodalu-card-muted"))
        {
            SetControlForeground(root, muted);
        }

        if (root is Panel panel)
        {
            foreach (var child in panel.Children.OfType<Control>())
            {
                ApplyCardInkRecursive(child, primary, muted);
            }
        }
        else if (root is Decorator decorator && decorator.Child is Control decorated)
        {
            ApplyCardInkRecursive(decorated, primary, muted);
        }
        else if (root is ContentControl content && content.Content is Control nested)
        {
            ApplyCardInkRecursive(nested, primary, muted);
        }
    }

    private static void SetControlForeground(Control control, IBrush brush)
    {
        switch (control)
        {
            case TextBlock text:
                text.Foreground = brush;
                break;
            case PathIcon icon:
                icon.Foreground = brush;
                break;
        }
    }

    private void WireStageKeyboardTarget(Control control, string stageId, Action activate)
    {
        KeyboardFocusNavigation.MarkTarget(control, activate);
        control.GotFocus += (_, e) =>
        {
            _keyboardFocusStageId = stageId;
            _keyboardFocusCardId = null;
            if (e is FocusChangedEventArgs focus)
            {
                if (focus.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional)
                {
                    _stageFocusChromeFromKeyboard = true;
                }
                else if (focus.NavigationMethod == NavigationMethod.Pointer)
                {
                    _stageFocusChromeFromKeyboard = false;
                }
            }

            ApplyStageFocusChrome(control, focused: _stageFocusChromeFromKeyboard);
        };
        control.LostFocus += (_, _) => ApplyStageFocusChrome(control, focused: false);
    }

    private void ApplyStageFocusChrome(Control control, bool focused)
    {
        if (control is not Border border)
        {
            return;
        }

        // Never change thickness. Title hit targets are 0px; columns are 1px.
        // Growing 0→1 or 1→2 shoved the column (and the board) down a pixel.
        if (border.Classes.Contains("dodalu-column")
            || border.Classes.Contains("dodalu-archived-column"))
        {
            border.BorderBrush = focused ? DodaluBrand.AccentYellowBrush : DividerBrush();
            border.BorderThickness = new Thickness(1);
            return;
        }

        border.BorderBrush = Brushes.Transparent;
        border.BorderThickness = new Thickness(0);
    }

    private bool UsesSelectionFill => EffectiveAppearance.ChangeSelectedCardColors;

    private IBrush CardSurfaceBrush() =>
        BoardColorPalette.BrushOrFallback(
            EffectiveCardBackgroundColor(),
            IsDark ? BoardAppearance.DefaultCardBackgroundDark : BoardAppearance.DefaultCardBackgroundLight);

    private IBrush SelectionFillBrush() =>
        BoardColorPalette.BrushOrFallback(
            EffectiveSelectionColor(),
            BoardAppearance.DefaultSelectionColor);

    private IBrush SelectionBorderBrush() =>
        BoardColorPalette.BrushOrFallback(
            EffectiveSelectionColor(),
            BoardAppearance.DefaultSelectionColor);

    private IBrush CardForegroundBrush(bool bucket)
    {
        if (bucket)
        {
            return BoardColorPalette.BrushOrFallback(
                EffectiveBucketCardForegroundColor(),
                DefaultCardForegroundHex());
        }

        return BoardColorPalette.BrushOrFallback(
            EffectiveCardForegroundColor(),
            DefaultCardForegroundHex());
    }

    private IBrush SelectionForegroundBrush()
    {
        if (!string.IsNullOrWhiteSpace(EffectiveAppearance.SelectionForegroundColor))
        {
            return BoardColorPalette.BrushOrFallback(
                EffectiveAppearance.SelectionForegroundColor,
                DefaultCardForegroundHex());
        }

        return BoardColorPalette.ContrastingInk(
            EffectiveSelectionColor(),
            BoardAppearance.DefaultSelectionColor);
    }

    private static IBrush FadeInk(IBrush primary)
    {
        if (primary is SolidColorBrush solid)
        {
            var color = solid.Color;
            return new SolidColorBrush(Color.FromArgb(0xA8, color.R, color.G, color.B));
        }

        return primary;
    }

    private string EffectiveSelectionColor() =>
        DodaluBoardRules.NormalizeColor(
            EffectiveAppearance.SelectionColor,
            BoardAppearance.DefaultSelectionColor);

    private string EffectiveCardBackgroundColor() =>
        string.IsNullOrWhiteSpace(EffectiveAppearance.CardBackgroundColor)
            ? (IsDark ? BoardAppearance.DefaultCardBackgroundDark : BoardAppearance.DefaultCardBackgroundLight)
            : DodaluBoardRules.NormalizeColor(
                EffectiveAppearance.CardBackgroundColor,
                IsDark ? BoardAppearance.DefaultCardBackgroundDark : BoardAppearance.DefaultCardBackgroundLight);

    private string EffectiveCardForegroundColor() =>
        string.IsNullOrWhiteSpace(EffectiveAppearance.CardForegroundColor)
            ? DefaultCardForegroundHex()
            : DodaluBoardRules.NormalizeColor(
                EffectiveAppearance.CardForegroundColor,
                DefaultCardForegroundHex());

    private string DefaultCardForegroundHex() =>
        IsDark ? BoardAppearance.DefaultCardForegroundDark : BoardAppearance.DefaultCardForegroundLight;

    private string EffectiveBucketColor() =>
        string.IsNullOrWhiteSpace(EffectiveAppearance.BucketColor)
            ? (IsDark ? BoardAppearance.DefaultBucketColorDark : BoardAppearance.DefaultBucketColorLight)
            : DodaluBoardRules.NormalizeColor(
                EffectiveAppearance.BucketColor,
                IsDark ? BoardAppearance.DefaultBucketColorDark : BoardAppearance.DefaultBucketColorLight);

    private string EffectiveBucketCardColor()
    {
        if (!string.IsNullOrWhiteSpace(EffectiveAppearance.BucketCardColor))
        {
            return DodaluBoardRules.NormalizeColor(
                EffectiveAppearance.BucketCardColor,
                EffectiveCardBackgroundColor());
        }

        // Legacy boards tinted closed bucket faces with open-bucket color.
        if (!string.IsNullOrWhiteSpace(EffectiveAppearance.BucketColor))
        {
            return DodaluBoardRules.NormalizeColor(
                EffectiveAppearance.BucketColor,
                IsDark ? BoardAppearance.DefaultBucketColorDark : BoardAppearance.DefaultBucketColorLight);
        }

        return EffectiveCardBackgroundColor();
    }

    private string EffectiveBucketCardForegroundColor()
    {
        if (!string.IsNullOrWhiteSpace(EffectiveAppearance.BucketCardForegroundColor))
        {
            return DodaluBoardRules.NormalizeColor(
                EffectiveAppearance.BucketCardForegroundColor,
                DefaultCardForegroundHex());
        }

        if (!string.IsNullOrWhiteSpace(EffectiveAppearance.BucketForegroundColor))
        {
            return DodaluBoardRules.NormalizeColor(
                EffectiveAppearance.BucketForegroundColor,
                DefaultCardForegroundHex());
        }

        return EffectiveCardForegroundColor();
    }

    private IBrush OpenBucketSurfaceBrush() =>
        BoardColorPalette.BrushOrFallback(
            EffectiveBucketColor(),
            IsDark ? BoardAppearance.DefaultBucketColorDark : BoardAppearance.DefaultBucketColorLight);

    private IBrush OpenBucketForegroundBrush()
    {
        if (!string.IsNullOrWhiteSpace(EffectiveAppearance.BucketForegroundColor))
        {
            return BoardColorPalette.BrushOrFallback(
                EffectiveAppearance.BucketForegroundColor,
                DefaultCardForegroundHex());
        }

        return BoardColorPalette.BrushOrFallback(
            EffectiveCardForegroundColor(),
            DefaultCardForegroundHex());
    }

    private bool IsLastSelectedCard(string cardId) =>
        string.Equals(_lastSelectedCardId, cardId, StringComparison.OrdinalIgnoreCase);

    private void MoveLastSelected(string? cardId)
    {
        var previous = _lastSelectedCardId;
        var next = string.IsNullOrWhiteSpace(cardId) ? null : cardId;
        if (string.Equals(previous, next, StringComparison.OrdinalIgnoreCase))
        {
            if (next is not null)
            {
                ApplyCardSelectionChrome(next, IsCardSelected(next));
            }

            return;
        }

        _lastSelectedCardId = next;
        if (previous is not null)
        {
            ApplyCardSelectionChrome(previous, IsCardSelected(previous));
        }

        if (next is not null)
        {
            ApplyCardSelectionChrome(next, IsCardSelected(next));
        }
    }

    private TextBlock CreateCardTitleBlock(CardRecord card) =>
        new()
        {
            Text = DisplayCardTitle(card),
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            Foreground = PrimaryBrush(),
            TextWrapping = TextWrapping.Wrap,
            Classes = { "dodalu-card-ink" }
        };

    private Control? CreateCardEffortCluster(CardRecord card)
    {
        if (_state?.Features.UsesEffort != true || DodaluBoardRules.IsBucket(card))
        {
            return null;
        }

        _workFile.Cards.TryGetValue(card.Id, out var log);
        if (!ShouldShowEffortBubbles(CardWorkRules.HasEffortSet(log)))
        {
            return null;
        }

        var snapshot = CardWorkRules.Snapshot(card.Id, log);
        var bubble = CreateEffortSummaryBubble(
            snapshot.Remaining,
            snapshot.SpentTotal,
            _state.EffortSuffix,
            _state.Features.ShowsRemainingEffort,
            _state.Features.ShowsSpentEffort,
            elevateOnCard: true,
            remainingTip: BuildCardRemainingEffortTooltip(snapshot, _state.EffortSuffix),
            spentTip: BuildCardSpentEffortTooltip(snapshot, _state.EffortSuffix),
            combinedTip: BuildCardCombinedEffortTooltip(snapshot, _state.EffortSuffix));
        if (bubble is null)
        {
            return null;
        }

        WireCardEffortBubbleClick(bubble, card);
        return bubble;
    }

    private void WireCardEffortBubbleClick(Control bubble, CardRecord card)
    {
        if (_isBoardEditing)
        {
            bubble.IsHitTestVisible = false;
            return;
        }

        bubble.Cursor = new Cursor(StandardCursorType.Hand);
        bubble.AddHandler(
            InputElement.PointerPressedEvent,
            (EventHandler<PointerPressedEventArgs>)((_, args) =>
            {
                if (!args.GetCurrentPoint(bubble).Properties.IsLeftButtonPressed)
                {
                    return;
                }

                args.Handled = true;
                AddWorkRequested?.Invoke(this, new AddWorkLaunchRequest(card, bubble));
            }),
            RoutingStrategies.Tunnel);
    }

    private static string BuildCardRemainingEffortTooltip(CardEffortSnapshot snapshot, string? suffix)
    {
        var remaining = EffortFormat.FormatWithSuffix(snapshot.Remaining, suffix);
        var last = FormatLastWorkRelative(snapshot);
        var body = $"Remaining effort {remaining}";
        return last is null ? body : $"{body}\nLast work {last}";
    }

    private static string BuildCardSpentEffortTooltip(CardEffortSnapshot snapshot, string? suffix)
    {
        var spent = EffortFormat.FormatWithSuffix(snapshot.SpentTotal, suffix);
        var last = FormatLastWorkRelative(snapshot);
        var body = $"Spent effort {spent}";
        return last is null ? body : $"{body}\nLast work {last}";
    }

    private static string BuildCardCombinedEffortTooltip(CardEffortSnapshot snapshot, string? suffix)
    {
        var remaining = EffortFormat.FormatWithSuffix(snapshot.Remaining, suffix);
        var spent = EffortFormat.FormatWithSuffix(snapshot.SpentTotal, suffix);
        var last = FormatLastWorkRelative(snapshot);
        var body = $"Remaining effort {remaining}\nSpent effort {spent}";
        return last is null ? body : $"{body}\nLast work {last}";
    }

    private static string? FormatLastWorkRelative(CardEffortSnapshot snapshot)
    {
        if (snapshot.LastWorkDate is not { } date)
        {
            return null;
        }

        var time = snapshot.LastWorkHasTime && snapshot.LastWorkTime is { } t
            ? t
            : TimeOnly.MinValue;
        var local = new DateTime(date, time, DateTimeKind.Local);
        return local.ToRelativeTime();
    }

    private Control? CreateCardMetaRow(
        CardRecord card,
        bool hasNumber,
        Control? effort,
        Control? tags,
        Control? document,
        Control? leading = null)
    {
        // Without effort: number + tags share one WrapPanel so chips start on the
        // number row and wrap when the card is narrow. With effort: keep tags on the
        // line below so the wide effort bubble does not starve the chip column.
        if (effort is null)
        {
            return CreateCardMetaRowWithoutEffort(card, hasNumber, tags, document, leading);
        }

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"),
            ColumnSpacing = 6,
            MinHeight = CardTagChipHeight,
            ClipToBounds = false
        };

        var head = CreateMetaLeadingCluster(card, hasNumber, leading);
        if (head is not null)
        {
            row.Children.Add(head);
        }

        effort.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(effort, 1);
        row.Children.Add(effort);

        if (document is not null)
        {
            document.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(document, 3);
            row.Children.Add(document);
        }

        if (tags is null)
        {
            return row;
        }

        tags.HorizontalAlignment = HorizontalAlignment.Stretch;
        return new StackPanel
        {
            Spacing = 4,
            Children = { row, tags }
        };
    }

    private Control? CreateMetaLeadingCluster(CardRecord card, bool hasNumber, Control? leading)
    {
        if (leading is null && !hasNumber)
        {
            return null;
        }

        if (leading is null)
        {
            return CreateCardNumberControl(card);
        }

        if (!hasNumber)
        {
            leading.VerticalAlignment = VerticalAlignment.Center;
            return leading;
        }

        leading.VerticalAlignment = VerticalAlignment.Center;
        var number = CreateCardNumberControl(card);
        number.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { leading, number }
        };
    }

    private Control? CreateCardMetaRowWithoutEffort(
        CardRecord card,
        bool hasNumber,
        Control? tags,
        Control? document,
        Control? leading = null)
    {
        var wrap = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            MinHeight = CardTagChipHeight
        };

        if (leading is not null)
        {
            leading.Margin = new Thickness(0, 0, 6, 4);
            leading.VerticalAlignment = VerticalAlignment.Center;
            wrap.Children.Add(leading);
        }

        if (hasNumber)
        {
            var number = CreateCardNumberControl(card);
            number.Margin = new Thickness(0, 0, 6, 4);
            number.VerticalAlignment = VerticalAlignment.Center;
            wrap.Children.Add(number);
        }

        if (tags is Panel tagPanel)
        {
            foreach (var chip in tagPanel.Children.ToList())
            {
                tagPanel.Children.Remove(chip);
                wrap.Children.Add(chip);
            }
        }
        else if (tags is not null)
        {
            wrap.Children.Add(tags);
        }

        if (wrap.Children.Count == 0 && document is null)
        {
            return null;
        }

        if (document is null)
        {
            return new FiniteWidthWrapHost { Child = wrap };
        }

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 4,
            ClipToBounds = false
        };
        var host = new FiniteWidthWrapHost { Child = wrap };
        row.Children.Add(host);
        document.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(document, 1);
        row.Children.Add(document);
        return row;
    }

    /// <summary>
    /// Forces <see cref="WrapPanel"/> to measure with a finite width so chips wrap
    /// instead of staying on one clipped line inside a Grid * column.
    /// </summary>
    private sealed class FiniteWidthWrapHost : Decorator
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            if (Child is null)
            {
                return default;
            }

            var width = availableSize.Width;
            if ((double.IsInfinity(width) || double.IsNaN(width)) && Bounds.Width > 0)
            {
                width = Bounds.Width;
            }

            Child.Measure(new Size(width, availableSize.Height));
            return Child.DesiredSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (Child is null)
            {
                return finalSize;
            }

            // Remeasure with the real arranged width so WrapPanel can wrap.
            Child.Measure(finalSize);
            Child.Arrange(new Rect(finalSize));
            return finalSize;
        }
    }

    private Control CreateCardNumberControl(CardRecord card)
    {
        var reference = FormatCardReference(card.Id);
        var label = new TextBlock
        {
            Text = reference,
            FontSize = CardSummaryFontSize,
            Foreground = MutedBrush(),
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "dodalu-card-muted" }
        };
        if (_isBoardEditing)
        {
            // Let clicks fall through to the card so edit-mode selection works.
            label.IsHitTestVisible = false;
            return label;
        }

        var button = new Button
        {
            Content = label,
            Padding = new Thickness(0),
            MinWidth = 0,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        button.Classes.Add("dodalu-ghost-icon");
        KeyboardNavigation.SetIsTabStop(button, false);
        ToolTip.SetTip(button, $"Copy card reference ({reference})");
        var clickModifiers = KeyModifiers.None;
        button.PointerPressed += (_, args) => clickModifiers = args.KeyModifiers;
        button.Click += async (_, args) =>
        {
            args.Handled = true;
            if (ApplyCardSelectionModifiers(card, clickModifiers))
            {
                return;
            }

            await CopyCardReferenceAsync(button, card.Id);
        };
        return button;
    }

    private Control? CreateCardTagChips(CardRecord card)
    {
        if (_state is null || card.Tags is not { Count: > 0 })
        {
            return null;
        }

        var selected = card.Tags
            .Where(tagId => !string.IsNullOrWhiteSpace(tagId))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (selected.Count == 0)
        {
            return null;
        }

        var panel = new WrapPanel
        {
            Orientation = Orientation.Horizontal
        };

        // Chip order follows the board tag catalog, not the card's tags[] membership order.
        foreach (var tag in _state.Tags)
        {
            if (!selected.Contains(tag.Id)
                || string.IsNullOrWhiteSpace(tag.Title)
                || !tag.ShowsOnCards)
            {
                continue;
            }

            panel.Children.Add(new Border
            {
                Background = BoardColorPalette.BrushOrFallback(tag.Color, TagColorPalette.Default),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6, 1),
                Margin = new Thickness(0, 0, 4, 4),
                Height = CardTagChipHeight,
                Child = new TextBlock
                {
                    Text = tag.Title,
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = BoardColorPalette.ContrastingInk(tag.Color),
                    VerticalAlignment = VerticalAlignment.Center
                }
            });
        }

        return panel.Children.Count == 0 ? null : panel;
    }

    private Control? CreateCardFaceActions(
        CardRecord card,
        bool showEdit,
        bool showDocument,
        bool interactive,
        out Action<bool>? setExpanded)
    {
        setExpanded = null;
        if (!showEdit && !showDocument)
        {
            return null;
        }

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Top,
            ClipToBounds = false
        };

        Action<bool>? setEditExpanded = null;
        Action<bool>? setDocumentExpanded = null;
        if (showEdit)
        {
            row.Children.Add(CreateCardEditButton(
                card,
                interactive,
                forceExpanded: true,
                out setEditExpanded));
        }

        if (showDocument)
        {
            row.Children.Add(CreateCardDocumentButton(
                card,
                interactive,
                out setDocumentExpanded));
        }

        if (setEditExpanded is null && setDocumentExpanded is null)
        {
            return row;
        }

        setExpanded = expanded =>
        {
            setEditExpanded?.Invoke(expanded);
            setDocumentExpanded?.Invoke(expanded);
        };
        return row;
    }

    private Control CreateCardEditButton(
        CardRecord card,
        bool interactive,
        bool forceExpanded,
        out Action<bool>? setExpanded)
    {
        var icon = new PathIcon
        {
            Data = Geometry.Parse(EditIconPath),
            Width = forceExpanded ? CardDocumentIconHoverGlyph : CardDocumentIconRestGlyph,
            Height = forceExpanded ? CardDocumentIconHoverGlyph : CardDocumentIconRestGlyph,
            Foreground = PrimaryBrush(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "dodalu-card-ink" }
        };

        var overlayInset = (CardDocumentIconHoverSize - CardTagChipHeight) / 2;
        var slot = new Panel
        {
            Width = interactive ? CardDocumentIconHoverSize : CardTagChipHeight,
            Height = interactive ? CardDocumentIconHoverSize : CardTagChipHeight,
            Margin = interactive ? new Thickness(-overlayInset) : default,
            ClipToBounds = false,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (!interactive)
        {
            setExpanded = null;
            icon.IsHitTestVisible = false;
            slot.Children.Add(icon);
            return slot;
        }

        var button = new Button
        {
            Width = CardDocumentIconHoverSize,
            MinWidth = CardDocumentIconHoverSize,
            Height = CardDocumentIconHoverSize,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = Brushes.Transparent,
            Content = icon,
            Cursor = new Cursor(StandardCursorType.Hand),
            ZIndex = 20
        };
        button.Classes.Add("dodalu-ghost-icon");
        KeyboardNavigation.SetIsTabStop(button, false);
        ToolTip.SetTip(button, DodaluBoardRules.IsBucket(card) ? "Edit bucket" : "Edit card");

        var armed = false;
        button.AddHandler(
            InputElement.PointerPressedEvent,
            (EventHandler<PointerPressedEventArgs>)((_, args) =>
            {
                if (!args.GetCurrentPoint(button).Properties.IsLeftButtonPressed)
                {
                    return;
                }

                armed = true;
                args.Pointer.Capture(button);
                args.Handled = true;
            }),
            RoutingStrategies.Tunnel);

        button.AddHandler(
            InputElement.PointerReleasedEvent,
            (EventHandler<PointerReleasedEventArgs>)((_, args) =>
            {
                if (!armed || args.InitialPressMouseButton != MouseButton.Left)
                {
                    return;
                }

                armed = false;
                args.Pointer.Capture(null);
                args.Handled = true;
                if (ApplyCardSelectionModifiers(card, args.KeyModifiers))
                {
                    return;
                }

                // Anchor to the card Border (survives PatchLiveCardFace), not this button —
                // autosave rebuilds the face and would otherwise detach PlacementTarget and
                // close the soft-modal after the persist debounce.
                var cardLauncher = FindCardControl(card.Id) ?? button;
                EditCardRequested?.Invoke(this, new CardEditLaunchRequest(card, cardLauncher));
            }),
            RoutingStrategies.Tunnel);

        button.PointerCaptureLost += (_, _) => armed = false;
        slot.Children.Add(button);

        setExpanded = forceExpanded
            ? null
            : expanded =>
            {
                icon.Width = expanded ? CardDocumentIconHoverGlyph : CardDocumentIconRestGlyph;
                icon.Height = expanded ? CardDocumentIconHoverGlyph : CardDocumentIconRestGlyph;
            };
        return slot;
    }

    private void AppendExpandedCardAttachments(StackPanel content, CardRecord card)
    {
        if (card.Attachments is not { Count: > 0 } || string.IsNullOrWhiteSpace(_projectRoot))
        {
            return;
        }

        var thumbs = new WrapPanel
        {
            Orientation = Orientation.Horizontal
        };
        var links = new StackPanel { Spacing = 2 };

        foreach (var attachment in card.Attachments)
        {
            if (string.IsNullOrWhiteSpace(attachment.Path) || attachment.ShowOnFace)
            {
                continue;
            }

            var absolute = Path.GetFullPath(
                Path.Combine(_projectRoot, attachment.Path.Replace('/', Path.DirectorySeparatorChar)));
            var isDir = Directory.Exists(absolute);
            var missing = !File.Exists(absolute) && !isDir;
            var fileName = Path.GetFileName(attachment.Path.TrimEnd('/', '\\'));
            if (string.IsNullOrWhiteSpace(fileName))
            {
                fileName = attachment.Path;
            }

            if (!missing && !isDir && CardAttachmentService.IsImagePath(attachment.Path))
            {
                try
                {
                    var thumb = CreateExpandedAttachmentThumb(absolute, fileName, absolute);
                    thumbs.Children.Add(thumb);
                    continue;
                }
                catch
                {
                    // Fall through to a link row.
                }
            }

            links.Children.Add(CreateExpandedAttachmentLink(
                fileName,
                absolute,
                isDir,
                missing));
        }

        if (thumbs.Children.Count > 0)
        {
            content.Children.Add(thumbs);
        }

        if (links.Children.Count > 0)
        {
            content.Children.Add(links);
        }
    }

    private void AppendExpandedCardNotes(StackPanel content, CardRecord card)
    {
        if (_isBoardEditing || AddCardNoteAsync is null)
        {
            return;
        }

        _notesByCardId.TryGetValue(card.Id, out var notes);
        var section = new CardNotesSection
        {
            Margin = new Thickness(0, 8, 0, 0)
        };
        section.Configure(
            notes,
            async text =>
            {
                var updated = await AddCardNoteAsync(card.Id, text);
                _notesByCardId = new Dictionary<string, IReadOnlyList<CardNote>>(_notesByCardId, StringComparer.OrdinalIgnoreCase)
                {
                    [card.Id] = updated
                };
                return updated;
            },
            cardFaceMode: true);
        content.Children.Add(section);
    }

    private Control CreateExpandedAttachmentThumb(string absolutePath, string tip, string openPath)
    {
        var image = new Image
        {
            Source = new Bitmap(absolutePath),
            Stretch = Stretch.UniformToFill,
            Width = 72,
            Height = 72
        };
        var border = new Border
        {
            Width = 72,
            Height = 72,
            Margin = new Thickness(0, 0, 6, 6),
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = image
        };
        ToolTip.SetTip(border, tip);
        WireExpandedAttachmentOpen(border, openPath, isDirectory: false);
        return border;
    }

    private Control CreateExpandedAttachmentLink(
        string fileName,
        string absolutePath,
        bool isDirectory,
        bool missing)
    {
        var label = missing ? $"{fileName} (missing)" : fileName;
        var text = new TextBlock
        {
            Text = label,
            FontSize = 12,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = missing
                ? MutedBrush()
                : new SolidColorBrush(Color.Parse(IsDark ? "#9ec1ff" : "#2458c9")),
            Classes = { missing ? "dodalu-card-muted" : "dodalu-card-ink" }
        };
        var row = new Border
        {
            Background = Brushes.Transparent,
            Cursor = missing ? Cursor.Default : new Cursor(StandardCursorType.Hand),
            Padding = new Thickness(0, 1),
            Child = text
        };
        ToolTip.SetTip(row, missing ? "File is missing" : absolutePath);
        if (!missing)
        {
            WireExpandedAttachmentOpen(row, absolutePath, isDirectory);
        }

        return row;
    }

    private void WireExpandedAttachmentOpen(Control host, string absolutePath, bool isDirectory)
    {
        var armed = false;
        host.AddHandler(
            InputElement.PointerPressedEvent,
            (EventHandler<PointerPressedEventArgs>)((_, args) =>
            {
                if (!args.GetCurrentPoint(host).Properties.IsLeftButtonPressed)
                {
                    return;
                }

                armed = true;
                args.Pointer.Capture(host);
                args.Handled = true;
            }),
            RoutingStrategies.Tunnel);

        host.AddHandler(
            InputElement.PointerReleasedEvent,
            (EventHandler<PointerReleasedEventArgs>)((_, args) =>
            {
                if (!armed || args.InitialPressMouseButton != MouseButton.Left)
                {
                    return;
                }

                armed = false;
                args.Pointer.Capture(null);
                args.Handled = true;
                if (isDirectory)
                {
                    FolderReveal.TryOpen(absolutePath);
                }
                else
                {
                    FileShell.TryOpen(absolutePath);
                }
            }),
            RoutingStrategies.Tunnel);

        host.PointerCaptureLost += (_, _) => armed = false;
    }

    private Control CreateCardDocumentButton(
        CardRecord card,
        bool interactive,
        out Action<bool>? setExpanded)
    {
        var icon = new PathIcon
        {
            Data = Geometry.Parse(DocumentIconPath),
            Width = CardDocumentIconRestGlyph,
            Height = CardDocumentIconRestGlyph,
            Foreground = PrimaryBrush(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "dodalu-card-ink" }
        };

        // Hover overlay is larger than the chip row. Size the slot to the overlay
        // and pull it back with negative margin so layout stays chip-height —
        // otherwise clicks on the grown glyph miss the 18px box and hit the card.
        var overlayInset = (CardDocumentIconHoverSize - CardTagChipHeight) / 2;
        var slot = new Panel
        {
            Width = interactive ? CardDocumentIconHoverSize : CardTagChipHeight,
            Height = interactive ? CardDocumentIconHoverSize : CardTagChipHeight,
            Margin = interactive ? new Thickness(-overlayInset) : default,
            ClipToBounds = false,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (!interactive)
        {
            setExpanded = null;
            icon.IsHitTestVisible = false;
            slot.Children.Add(icon);
            return slot;
        }

        var button = new Button
        {
            Width = CardDocumentIconHoverSize,
            MinWidth = CardDocumentIconHoverSize,
            Height = CardDocumentIconHoverSize,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = Brushes.Transparent,
            Content = icon,
            Cursor = new Cursor(StandardCursorType.Hand),
            ZIndex = 20
        };
        button.Classes.Add("dodalu-ghost-icon");
        KeyboardNavigation.SetIsTabStop(button, false);
        ToolTip.SetTip(button, "Open Spec");

        // Tunnel + capture so the card WireDragSource does not steal the click
        // the way the old bucket open control did.
        var armed = false;
        button.AddHandler(
            InputElement.PointerPressedEvent,
            (EventHandler<PointerPressedEventArgs>)((_, args) =>
            {
                if (!args.GetCurrentPoint(button).Properties.IsLeftButtonPressed)
                {
                    return;
                }

                armed = true;
                args.Pointer.Capture(button);
                args.Handled = true;
            }),
            RoutingStrategies.Tunnel);

        button.AddHandler(
            InputElement.PointerReleasedEvent,
            (EventHandler<PointerReleasedEventArgs>)((_, args) =>
            {
                if (!armed || args.InitialPressMouseButton != MouseButton.Left)
                {
                    return;
                }

                armed = false;
                args.Pointer.Capture(null);
                args.Handled = true;
                if (ApplyCardSelectionModifiers(card, args.KeyModifiers))
                {
                    return;
                }

                CardRequested?.Invoke(this, card);
            }),
            RoutingStrategies.Tunnel);

        button.PointerCaptureLost += (_, _) => armed = false;

        setExpanded = expanded =>
        {
            icon.Width = expanded ? CardDocumentIconHoverGlyph : CardDocumentIconRestGlyph;
            icon.Height = expanded ? CardDocumentIconHoverGlyph : CardDocumentIconRestGlyph;
        };

        slot.Children.Add(button);
        return slot;
    }

    private async Task CopyCardReferenceAsync(Control host, string cardId)
    {
        var reference = FormatCardReference(cardId);
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        await clipboard.SetTextAsync(reference);
        ToolTip.SetTip(host, "Copied!");
        ToolTip.SetIsOpen(host, true);
        await Task.Delay(1200);
        ToolTip.SetIsOpen(host, false);
        ToolTip.SetTip(host, $"Copy card reference ({reference})");
    }

    private async Task CopySelectedCardNumbersAsync(Control host, IReadOnlyList<string> cardIds)
    {
        if (cardIds.Count == 0)
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        var text = string.Join(", ", cardIds.Select(FormatCardReference));
        await clipboard.SetTextAsync(text);
        ToolTip.SetTip(host, "Copied!");
        ToolTip.SetIsOpen(host, true);
        await Task.Delay(1200);
        ToolTip.SetIsOpen(host, false);
        ToolTip.SetTip(host, null);
    }

    internal static string FormatCardReference(string cardId)
    {
        var id = (cardId ?? "").Trim().TrimStart('#');
        return string.IsNullOrWhiteSpace(id) ? "#" : $"#{id}";
    }

    private IReadOnlyList<CardRecord> FilterStageCards(string stageId, IReadOnlyList<CardRecord> cards)
    {
        if (_state is null || _isBoardEditing)
        {
            return cards;
        }

        var afterTags = FilterCardsByTags(stageId, cards);
        return FilterCardsByTextSearch(afterTags);
    }

    private IReadOnlyList<CardRecord> FilterCardsByTextSearch(IReadOnlyList<CardRecord> cards)
    {
        if (!HasTextSearch)
        {
            return cards;
        }

        return cards
            .Where(card =>
            {
                if (BoardTextSearch.CardMatches(
                    card,
                    _textSearchQuery,
                    _textSearchIncludeDocs,
                    _textSearchDocMatches))
                {
                    return true;
                }

                return _state is not null
                    && DodaluBoardRules.IsBucket(card)
                    && DodaluBoardRules.ActiveChildren(_state, card.Id).Any(child =>
                        BoardTextSearch.CardMatches(
                            child,
                            _textSearchQuery,
                            _textSearchIncludeDocs,
                            _textSearchDocMatches));
            })
            .ToList();
    }

    private IReadOnlyList<CardRecord> FilterCardsByTags(string stageId, IReadOnlyList<CardRecord> cards)
    {
        if (_state is null)
        {
            return cards;
        }

        var boardTags = CollectBoardTags(_state);
        var boardTagIds = boardTags.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var boardHasUntagged = _state.Cards.Any(IsUntaggedCard);
        var hasStageOverride = _stageTagFilters.TryGetValue(stageId, out var stageOverride);

        // Column override replaces the board baseline for that column (does not AND with it).
        var effective = ResolveEffectiveTagFilter(
            stageOverride,
            hasStageOverride,
            _boardTagFilter,
            boardTagIds,
            boardHasUntagged);

        if (effective is null || IsTagFilterCleared(effective))
        {
            return cards;
        }

        if (!hasStageOverride && !IsTagFilterNarrowed(boardTagIds, boardHasUntagged, effective))
        {
            return cards;
        }

        return cards
            .Where(card => CardMatchesTagFilter(card, effective.SelectedTagIds, effective.IncludeUntagged))
            .ToList();
    }

    /// <summary>
    /// Column override wins when present; otherwise the board baseline applies.
    /// Null means show all cards.
    /// </summary>
    internal static StageTagFilter? ResolveEffectiveTagFilter(
        StageTagFilter? stageOverride,
        bool hasStageOverride,
        StageTagFilter? boardFilter,
        IReadOnlyCollection<string> boardTagIds,
        bool boardHasUntaggedCards)
    {
        if (hasStageOverride && stageOverride is not null)
        {
            return stageOverride;
        }

        if (boardFilter is not null
            && IsTagFilterNarrowed(boardTagIds, boardHasUntaggedCards, boardFilter))
        {
            return boardFilter;
        }

        return null;
    }

    private static bool CardPassesFilter(
        CardRecord card,
        StageTagFilter? filter,
        IReadOnlyList<TagDefinition> availableTags,
        bool hasUntaggedCards)
    {
        var availableIds = availableTags.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!IsTagFilterNarrowed(availableIds, hasUntaggedCards, filter))
        {
            return true;
        }

        return CardMatchesTagFilter(card, filter!.SelectedTagIds, filter.IncludeUntagged);
    }

    internal static bool CardMatchesTagFilter(
        CardRecord card,
        IReadOnlyCollection<string> selectedTagIds,
        bool includeUntagged)
    {
        if (selectedTagIds.Count == 0 && !includeUntagged)
        {
            return true;
        }

        if (IsUntaggedCard(card))
        {
            return includeUntagged;
        }

        return card.Tags.Any(tagId =>
            selectedTagIds.Contains(tagId, StringComparer.OrdinalIgnoreCase));
    }

    internal static bool IsUntaggedCard(CardRecord card) =>
        card.Tags is not { Count: > 0 };

    internal static bool IsTagFilterCleared(StageTagFilter? filter) =>
        filter is null || (!filter.IncludeUntagged && filter.SelectedTagIds.Count == 0);

    internal static bool IsTagFilterNarrowed(
        IReadOnlyCollection<string> availableTagIds,
        bool hasUntaggedCards,
        StageTagFilter? filter)
    {
        // Nothing selected means "no filter" (show all), including after Select none.
        if (IsTagFilterCleared(filter))
        {
            return false;
        }

        if (hasUntaggedCards && !filter!.IncludeUntagged)
        {
            return true;
        }

        if (!hasUntaggedCards && filter!.IncludeUntagged)
        {
            return true;
        }

        if (filter!.SelectedTagIds.Count != availableTagIds.Count)
        {
            return true;
        }

        return availableTagIds.Any(tagId => !filter.SelectedTagIds.Contains(tagId));
    }

    public void ShowBoardTagFilter(Control launcher)
    {
        if (_state is null || _isBoardEditing || !_state.Features.ShowsBoardTagFilter)
        {
            return;
        }

        var tags = CollectBoardTags(_state);
        var hasUntagged = _state.Cards.Any(IsUntaggedCard);
        if (tags.Count == 0 && !hasUntagged)
        {
            ManageTagsRequested?.Invoke(this, launcher);
            return;
        }

        var previousBoard = TryGetActiveBoardFilter(out var activeBoard)
            ? CloneTagFilter(activeBoard)
            : null;
        var filter = GetOrCreateBoardTagFilter(tags, hasUntagged);
        ShowTagFilterPopup(
            launcher,
            filter,
            tags,
            hasUntagged,
            onPersist: () =>
            {
                var availableIds = tags.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var narrowed = IsTagFilterNarrowed(availableIds, hasUntagged, filter);
                var next = narrowed ? filter : null;
                var changed = previousBoard is null
                    ? next is not null
                    : next is null || !TagFiltersEqual(previousBoard, next);
                _boardTagFilter = next;
                if (changed)
                {
                    // New/changed board baseline replaces prior column tweaks.
                    _stageTagFilters.Clear();
                }

                BoardTagFilterChanged?.Invoke(this, EventArgs.Empty);
            });
    }

    public Control? CreateBoardFilterChips()
    {
        if (_state is null || _boardTagFilter is null || _isBoardEditing)
        {
            return null;
        }

        var tags = CollectBoardTags(_state);
        var hasUntagged = _state.Cards.Any(IsUntaggedCard);
        var availableIds = tags.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!IsTagFilterNarrowed(availableIds, hasUntagged, _boardTagFilter))
        {
            return null;
        }

        return CreateFilterChips(_boardTagFilter, tags, hasUntagged);
    }

    private static IReadOnlyList<TagDefinition> CollectBoardTags(DodaluState state) =>
        state.Tags.ToList();

    private bool IsTagFilterNarrowed(
        string stageId,
        IReadOnlyCollection<string> availableTagIds,
        bool hasUntaggedCards)
    {
        _stageTagFilters.TryGetValue(stageId, out var filter);
        return IsTagFilterNarrowed(availableTagIds, hasUntaggedCards, filter);
    }

    internal static IReadOnlyList<TagDefinition> CollectColumnTags(
        IReadOnlyList<CardRecord> cards,
        IEnumerable<TagDefinition> projectTags)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in cards)
        {
            foreach (var tagId in card.Tags ?? [])
            {
                if (!string.IsNullOrWhiteSpace(tagId))
                {
                    used.Add(tagId.Trim());
                }
            }
        }

        return projectTags
            .Where(tag => used.Contains(tag.Id))
            .ToList();
    }

    private void SyncBoardTagFilter()
    {
        if (_state is null || _boardTagFilter is null)
        {
            return;
        }

        var available = CollectBoardTags(_state);
        var availableIds = available.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hasUntagged = _state.Cards.Any(IsUntaggedCard);
        SyncFilterAgainstAvailable(_boardTagFilter, availableIds, hasUntagged);
        if (!IsTagFilterNarrowed(availableIds, hasUntagged, _boardTagFilter))
        {
            _boardTagFilter = null;
            BoardTagFilterChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void SyncStageTagFilter(string stageId, IReadOnlyList<CardRecord> cards)
    {
        if (!_stageTagFilters.TryGetValue(stageId, out var filter))
        {
            return;
        }

        var available = CollectColumnTags(cards, _state?.Tags ?? []);
        var availableIds = available.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hasUntagged = cards.Any(IsUntaggedCard);
        SyncFilterAgainstAvailable(filter, availableIds, hasUntagged);
        if (!ShouldPersistStageFilter(filter, availableIds, hasUntagged))
        {
            _stageTagFilters.Remove(stageId);
        }
    }

    private static void SyncFilterAgainstAvailable(
        StageTagFilter filter,
        HashSet<string> availableIds,
        bool hasUntagged)
    {
        var wasEverything = !IsTagFilterNarrowed(availableIds, hasUntagged, filter);
        filter.SelectedTagIds.RemoveWhere(tagId => !availableIds.Contains(tagId));
        if (wasEverything)
        {
            filter.SelectedTagIds.Clear();
            foreach (var tagId in availableIds)
            {
                filter.SelectedTagIds.Add(tagId);
            }

            filter.IncludeUntagged = hasUntagged;
        }
        else if (!hasUntagged)
        {
            filter.IncludeUntagged = false;
        }
    }

    private StageTagFilter GetOrCreateStageTagFilter(
        string stageId,
        IReadOnlyList<TagDefinition> columnTags,
        bool hasUntaggedCards)
    {
        if (_stageTagFilters.TryGetValue(stageId, out var existing))
        {
            return existing;
        }

        // Seed from the board baseline so column edits are include/exclude relative to it.
        // Do not store until the flyout persists a column-specific override.
        return TryGetActiveBoardFilter(out var boardFilter)
            ? ProjectBoardFilterOntoColumn(
                boardFilter,
                columnTags.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase),
                hasUntaggedCards)
            : CreateFullySelectedFilter(columnTags, hasUntaggedCards);
    }

    private bool TryGetActiveBoardFilter(out StageTagFilter boardFilter)
    {
        boardFilter = _boardTagFilter!;
        if (_state is null || _boardTagFilter is null)
        {
            return false;
        }

        var tags = CollectBoardTags(_state);
        var availableIds = tags.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hasUntagged = _state.Cards.Any(IsUntaggedCard);
        return IsTagFilterNarrowed(availableIds, hasUntagged, _boardTagFilter);
    }

    private bool ShouldPersistStageFilter(
        StageTagFilter filter,
        IReadOnlyCollection<string> columnTagIds,
        bool columnHasUntagged)
    {
        if (!TryGetActiveBoardFilter(out var boardFilter))
        {
            // No board baseline: persist only when the column filter is narrowed.
            return IsTagFilterNarrowed(columnTagIds, columnHasUntagged, filter);
        }

        // Cleared (Select none) means show-all override while a board filter is active.
        if (IsTagFilterCleared(filter))
        {
            return true;
        }

        var baseline = ProjectBoardFilterOntoColumn(boardFilter, columnTagIds, columnHasUntagged);
        return !TagFiltersEqual(filter, baseline);
    }

    internal static StageTagFilter ProjectBoardFilterOntoColumn(
        StageTagFilter boardFilter,
        IReadOnlyCollection<string> columnTagIds,
        bool columnHasUntagged)
    {
        var projected = new StageTagFilter
        {
            IncludeUntagged = columnHasUntagged && boardFilter.IncludeUntagged
        };
        foreach (var tagId in columnTagIds)
        {
            if (boardFilter.SelectedTagIds.Contains(tagId, StringComparer.OrdinalIgnoreCase))
            {
                projected.SelectedTagIds.Add(tagId);
            }
        }

        return projected;
    }

    internal static bool TagFiltersEqual(StageTagFilter left, StageTagFilter right)
    {
        if (left.IncludeUntagged != right.IncludeUntagged)
        {
            return false;
        }

        if (left.SelectedTagIds.Count != right.SelectedTagIds.Count)
        {
            return false;
        }

        return left.SelectedTagIds.All(tagId =>
            right.SelectedTagIds.Contains(tagId, StringComparer.OrdinalIgnoreCase));
    }

    private StageTagFilter GetOrCreateBoardTagFilter(
        IReadOnlyList<TagDefinition> boardTags,
        bool hasUntaggedCards)
    {
        if (_boardTagFilter is not null)
        {
            return _boardTagFilter;
        }

        // Do not store until the flyout persists a narrowed selection.
        return CreateFullySelectedFilter(boardTags, hasUntaggedCards);
    }

    private static StageTagFilter CreateFullySelectedFilter(
        IReadOnlyList<TagDefinition> tags,
        bool hasUntaggedCards)
    {
        var created = new StageTagFilter
        {
            IncludeUntagged = hasUntaggedCards
        };
        foreach (var tag in tags)
        {
            created.SelectedTagIds.Add(tag.Id);
        }

        return created;
    }

    private static StageTagFilter CloneTagFilter(StageTagFilter source)
    {
        var clone = new StageTagFilter
        {
            IncludeUntagged = source.IncludeUntagged
        };
        foreach (var tagId in source.SelectedTagIds)
        {
            clone.SelectedTagIds.Add(tagId);
        }

        return clone;
    }

    private Control? CreateStageFilterChips(
        string stageId,
        IReadOnlyList<TagDefinition> columnTags,
        bool hasUntaggedCards)
    {
        if (!_stageTagFilters.TryGetValue(stageId, out var filter))
        {
            return null;
        }

        var availableIds = columnTags.Select(tag => tag.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Show chips only for a visible narrowed selection (not show-all overrides).
        if (IsTagFilterCleared(filter)
            || !IsTagFilterNarrowed(availableIds, hasUntaggedCards, filter))
        {
            return null;
        }

        return CreateFilterChips(filter, columnTags, hasUntaggedCards);
    }

    private Control? CreateFilterChips(
        StageTagFilter filter,
        IReadOnlyList<TagDefinition> tags,
        bool hasUntaggedCards)
    {
        var panel = new WrapPanel { Orientation = Orientation.Horizontal };
        if (hasUntaggedCards && filter.IncludeUntagged)
        {
            panel.Children.Add(CreateFilterChip("Untagged", "#90a4ae"));
        }

        foreach (var tag in tags.Where(tag => filter.SelectedTagIds.Contains(tag.Id)))
        {
            panel.Children.Add(CreateFilterChip(tag.Title, tag.Color));
        }

        return panel.Children.Count == 0 ? null : panel;
    }

    private Border CreateFilterChip(string title, string color)
    {
        return new Border
        {
            Background = BoardColorPalette.BrushOrFallback(color, TagColorPalette.Default),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 1),
            Margin = new Thickness(0, 0, 4, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = title,
                FontSize = 10,
                FontWeight = FontWeight.SemiBold,
                Foreground = BoardColorPalette.ContrastingInk(color),
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    private void ShowTagFilterPopup(
        Control launcher,
        StageTagFilter filter,
        IReadOnlyList<TagDefinition> availableTags,
        bool hasUntaggedCards,
        Action onPersist)
    {
        if (_tagFilterPopup is { IsOpen: true })
        {
            _tagFilterPopup.Close();
        }

        var owner = TopLevel.GetTopLevel(this) as Window
                    ?? this.FindAncestorOfType<Window>();
        if (owner is null)
        {
            return;
        }

        Popup? hostPopup = null;
        var content = BuildTagFilterPopupContent(
            filter,
            availableTags,
            hasUntaggedCards,
            onPersist,
            dismiss: () => hostPopup?.Close(),
            // Gear lives inside this popup — use the outer launcher (header/column
            // button) so Board Tags can open after the filter closes.
            manageTagsLauncher: launcher);
        // Cap width so chip WrapPanels wrap instead of stretching one long row.
        content.MaxWidth = Math.Min(420, Math.Max(280, owner.Bounds.Width - (LightDismissPopupHelper.EdgeMargin * 2)));

        hostPopup = LightDismissPopupHelper.ShowNear(
            owner,
            launcher,
            content,
            minWidth: 280,
            minHeight: 120,
            onClosed: () =>
            {
                if (ReferenceEquals(_tagFilterPopup, hostPopup))
                {
                    _tagFilterPopup = null;
                }

                onPersist();
                if (!_tagFilterRenderPending)
                {
                    return;
                }

                _tagFilterRenderPending = false;
                RenderBoard();
            });
        _tagFilterPopup = hostPopup;
        Dispatcher.UIThread.Post(
            () => content.GetVisualDescendants().OfType<Button>().FirstOrDefault()?.Focus(),
            DispatcherPriority.Input);
    }

    private Control BuildTagFilterPopupContent(
        StageTagFilter filter,
        IReadOnlyList<TagDefinition> availableTags,
        bool hasUntaggedCards,
        Action onPersist,
        Action dismiss,
        Control? manageTagsLauncher)
    {
        var panel = new StackPanel
        {
            Spacing = 12
        };

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        var actionChips = new WrapPanel
        {
            Orientation = Orientation.Horizontal
        };
        var selectAll = CreateTextActionChip("Select all");
        var selectNone = CreateTextActionChip("Select none");
        actionChips.Children.Add(selectAll);
        actionChips.Children.Add(selectNone);
        header.Children.Add(actionChips);

        var gear = CreateIconButton(GearIconPath, "Board tags", 28);
        gear.Click += (_, args) =>
        {
            args.Handled = true;
            // Close filter first — Board Tags opens the docked Board panel;
            // placement must not depend on gear, which is destroyed with this popup.
            dismiss();
            ManageTagsRequested?.Invoke(this, manageTagsLauncher);
        };
        header.Children.Add(gear.WithGridColumn(1));
        panel.Children.Add(header);

        var tagChips = new WrapPanel { Orientation = Orientation.Horizontal };
        Button? untaggedChip = null;
        var tagChipMap = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);

        void MarkDirty()
        {
            _tagFilterRenderPending = true;
            onPersist();
        }

        void RefreshChipLooks()
        {
            if (untaggedChip is not null)
            {
                ApplyToggleChipLook(untaggedChip, "Untagged", "#90a4ae", filter.IncludeUntagged);
            }

            foreach (var tag in availableTags)
            {
                if (tagChipMap.TryGetValue(tag.Id, out var chip))
                {
                    ApplyToggleChipLook(
                        chip,
                        tag.Title,
                        tag.Color,
                        filter.SelectedTagIds.Contains(tag.Id));
                }
            }
        }

        if (hasUntaggedCards)
        {
            untaggedChip = CreateToggleChip("Untagged", "#90a4ae", filter.IncludeUntagged);
            untaggedChip.Click += (_, _) =>
            {
                filter.IncludeUntagged = !filter.IncludeUntagged;
                RefreshChipLooks();
                MarkDirty();
            };
            tagChips.Children.Add(untaggedChip);
        }

        foreach (var tag in availableTags)
        {
            var selected = filter.SelectedTagIds.Contains(tag.Id);
            var chip = CreateToggleChip(tag.Title, tag.Color, selected);
            chip.Click += (_, _) =>
            {
                if (!filter.SelectedTagIds.Remove(tag.Id))
                {
                    filter.SelectedTagIds.Add(tag.Id);
                }

                RefreshChipLooks();
                MarkDirty();
            };
            tagChipMap[tag.Id] = chip;
            tagChips.Children.Add(chip);
        }

        panel.Children.Add(tagChips);

        selectAll.Click += (_, _) =>
        {
            filter.IncludeUntagged = hasUntaggedCards;
            filter.SelectedTagIds.Clear();
            foreach (var tag in availableTags)
            {
                filter.SelectedTagIds.Add(tag.Id);
            }

            RefreshChipLooks();
            MarkDirty();
        };

        selectNone.Click += (_, _) =>
        {
            filter.IncludeUntagged = false;
            filter.SelectedTagIds.Clear();
            RefreshChipLooks();
            MarkDirty();
        };

        return new Border
        {
            Background = new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff")),
            BorderBrush = new SolidColorBrush(Color.Parse(IsDark ? "#566173" : "#d8dee8")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16),
            Child = panel
        };
    }

    private Button CreateTextActionChip(string title)
    {
        var chip = new Button
        {
            Content = title,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 4),
            Margin = new Thickness(0, 0, 6, 4),
            MinHeight = 0,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = MutedBrush(),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            FocusAdorner = null
        };
        WireChipFocusChrome(chip, Brushes.Transparent, new Thickness(0));
        return chip;
    }

    private Button CreateToggleChip(string title, string color, bool selected)
    {
        var chip = new Button
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 3),
            Margin = new Thickness(0, 0, 6, 6),
            MinHeight = 0,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            FocusAdorner = null,
            Content = new TextBlock
            {
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        WireChipFocusChrome(chip, Brushes.Transparent, new Thickness(0));
        ApplyToggleChipLook(chip, title, color, selected);
        return chip;
    }

    private static void WireChipFocusChrome(Button chip, IBrush restBorder, Thickness restThickness)
    {
        chip.GotFocus += (_, _) =>
        {
            chip.BorderBrush = DodaluBrand.AccentYellowBrush;
            chip.BorderThickness = new Thickness(1.5);
        };
        chip.LostFocus += (_, _) =>
        {
            chip.BorderBrush = restBorder;
            chip.BorderThickness = restThickness;
        };
    }

    private void ApplyToggleChipLook(Button chip, string title, string color, bool selected)
    {
        if (chip.Content is not TextBlock label)
        {
            return;
        }

        label.Text = title;
        chip.Opacity = selected ? 1 : 0.45;
        chip.Background = BoardColorPalette.BrushOrFallback(color, TagColorPalette.Default);
        label.Foreground = BoardColorPalette.ContrastingInk(color);
        if (chip.IsFocused)
        {
            chip.BorderBrush = DodaluBrand.AccentYellowBrush;
            chip.BorderThickness = new Thickness(1.5);
        }
        else
        {
            chip.BorderBrush = Brushes.Transparent;
            chip.BorderThickness = new Thickness(0);
        }
    }

    private void WireHoverReveal(Control host, params Control[] reveals) =>
        WireHoverReveal(host, reveals, preserveSpace: false);

    private void WireHoverReveal(Control host, Control[] reveals, bool preserveSpace)
    {
        if (reveals.Length == 0)
        {
            return;
        }

        // Stage headers keep action-row height (opacity) so cards do not jump.
        // Card chrome still collapses hidden controls so title/tags keep width.
        if (_isBoardEditing)
        {
            foreach (var reveal in reveals)
            {
                SetHoverReveal(reveal, visible: true, preserveSpace);
            }

            return;
        }

        foreach (var reveal in reveals)
        {
            SetHoverReveal(reveal, visible: false, preserveSpace);
        }

        // Pointer focus (click card, dismiss dialog → column) must not pin buttons open.
        // Only Tab / arrow keyboard navigation counts as "focused for reveal".
        var keyboardFocusShows = false;

        void RefreshReveals()
        {
            var show = host.IsPointerOver || keyboardFocusShows;
            foreach (var reveal in reveals)
            {
                SetHoverReveal(reveal, visible: show, preserveSpace);
            }
        }

        host.PointerEntered += (_, _) => RefreshReveals();
        host.PointerExited += (_, _) => RefreshReveals();
        host.AddHandler(
            InputElement.GotFocusEvent,
            (_, args) =>
            {
                if (args is FocusChangedEventArgs focus
                    && (focus.NavigationMethod == NavigationMethod.Tab
                        || focus.NavigationMethod == NavigationMethod.Directional))
                {
                    keyboardFocusShows = true;
                }

                RefreshReveals();
            },
            RoutingStrategies.Bubble,
            handledEventsToo: true);
        host.AddHandler(
            InputElement.LostFocusEvent,
            (_, _) =>
            {
                Dispatcher.UIThread.Post(
                    () =>
                    {
                        var focused = TopLevel.GetTopLevel(host)?.FocusManager?.GetFocusedElement() as Visual;
                        if (focused is null
                            || (!ReferenceEquals(focused, host) && !host.IsVisualAncestorOf(focused)))
                        {
                            keyboardFocusShows = false;
                        }

                        RefreshReveals();
                    },
                    DispatcherPriority.Input);
            },
            RoutingStrategies.Bubble,
            handledEventsToo: true);
    }

    private static void SetHoverReveal(Control reveal, bool visible, bool preserveSpace)
    {
        if (preserveSpace)
        {
            reveal.IsVisible = true;
            reveal.Opacity = visible ? 1 : 0;
            reveal.IsHitTestVisible = visible;
            return;
        }

        reveal.Opacity = 1;
        reveal.IsVisible = visible;
        reveal.IsHitTestVisible = visible;
    }

    private void WireDragSource(
        Control handle,
        string payload,
        Control ghostVisual,
        Action<KeyModifiers>? onClick = null)
    {
        handle.PointerPressed += (_, args) =>
        {
            if (args.Handled
                || !args.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            {
                return;
            }

            _dragStart = args.GetPosition(handle);
            _dragPayload = payload;
            _dragPressArgs = args;
            _dragSourceVisual = ghostVisual;
        };

        handle.PointerMoved += async (_, args) =>
        {
            if (_dragStart is null
                || _dragPressArgs is null
                || _dragPayload is null
                || !string.Equals(_dragPayload, payload, StringComparison.OrdinalIgnoreCase)
                || !args.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            {
                return;
            }

            var delta = args.GetPosition(handle) - _dragStart.Value;
            if (Math.Abs(delta.X) < 6 && Math.Abs(delta.Y) < 6)
            {
                return;
            }

            var pressArgs = _dragPressArgs;
            var source = _dragSourceVisual ?? handle;
            _dragStart = null;
            _dragPressArgs = null;

            ShowDragGhost(source, args.GetPosition(this));
            if (source is Visual visual)
            {
                _dragGhostOpacity = visual.Opacity;
                visual.Opacity = 0.35;
            }

            var (data, crossPayload) = await BuildDragDataTransferAsync(payload);
            var isCardDrag = payload.StartsWith(CardDragPrefix, StringComparison.OrdinalIgnoreCase);
            string? ghostPath = null;
            if (isCardDrag && crossPayload is not null)
            {
                ghostPath = TrySaveDragGhostPng();
                CardCrossInstanceDragBridge.Begin(crossPayload, ghostPath);
            }

            _ownCardDragActive = isCardDrag;
            try
            {
                var effects = isCardDrag
                    ? DragDropEffects.Move | DragDropEffects.Copy
                    : DragDropEffects.Move;
                var result = await DragDrop.DoDragDropAsync(pressArgs, data, effects);
                if (isCardDrag && crossPayload is not null)
                {
                    if (result == DragDropEffects.None
                        && ScreenMouse.TryGetPosition(out var screen))
                    {
                        // OS DnD rejected (typical Avalonia←Avalonia on XWayland).
                        CardCrossInstanceDragBridge.SignalReleased(screen.X, screen.Y);
                        _ = ClearOwnedDragSessionSoonAsync();
                    }
                    else
                    {
                        CardCrossInstanceDragBridge.EndIfOwned();
                    }
                }
            }
            finally
            {
                _ownCardDragActive = false;
                if (source is Visual restore)
                {
                    restore.Opacity = _dragGhostOpacity;
                }

                HideDragGhost();
                _dragPayload = null;
                _dragSourceVisual = null;
            }
        };

        handle.PointerReleased += (_, args) =>
        {
            var wasPendingClick = _dragStart is not null
                && string.Equals(_dragPayload, payload, StringComparison.OrdinalIgnoreCase);
            _dragStart = null;
            _dragPressArgs = null;
            _dragPayload = null;
            _dragSourceVisual = null;
            if (wasPendingClick && args.InitialPressMouseButton == MouseButton.Left)
            {
                onClick?.Invoke(args.KeyModifiers);
            }
        };
    }

    private void ShowDragGhost(Control source, Point position)
    {
        try
        {
            var pixelSize = new PixelSize(
                Math.Max(1, (int)Math.Ceiling(source.Bounds.Width)),
                Math.Max(1, (int)Math.Ceiling(source.Bounds.Height)));
            if (pixelSize.Width <= 1 || pixelSize.Height <= 1)
            {
                return;
            }

            var bitmap = new RenderTargetBitmap(pixelSize);
            bitmap.Render(source);
            _dragGhostImage.Source = bitmap;
            _dragGhostHost.Width = source.Bounds.Width;
            _dragGhostHost.Height = source.Bounds.Height;
            _dragGhostHost.IsVisible = true;
            MoveDragGhost(position);
        }
        catch
        {
            HideDragGhost();
        }
    }

    private string? TrySaveDragGhostPng()
    {
        try
        {
            if (_dragGhostImage.Source is not Bitmap bitmap)
            {
                return null;
            }

            Directory.CreateDirectory(CardCrossInstanceDragBridge.GhostDirectory);
            var path = Path.Combine(
                CardCrossInstanceDragBridge.GhostDirectory,
                $"{Environment.ProcessId}-{Guid.NewGuid():N}.png");
            bitmap.Save(path, PngBitmapEncoderOptions.Default);
            return path;
        }
        catch
        {
            return null;
        }
    }

    private void MoveDragGhost(Point position)
    {
        if (_dragGhostImage.Source is null)
        {
            return;
        }

        _dragGhostHost.IsVisible = true;
        Canvas.SetLeft(_dragGhostHost, position.X - 16);
        Canvas.SetTop(_dragGhostHost, position.Y - 16);
    }

    private void HideDragGhost()
    {
        _dragGhostHost.IsVisible = false;
        var previous = _dragGhostImage.Source;
        _dragGhostImage.Source = null;
        _foreignGhostPathLoaded = null;
        if (previous is IDisposable disposable)
        {
            try
            {
                disposable.Dispose();
            }
            catch
            {
                // Ignore.
            }
        }

        ClearCardDropIndicator();
    }

    private void SuppressDragGhostVisual()
    {
        _dragGhostHost.IsVisible = false;
    }

    private void RevealDragGhostAt(Point position)
    {
        if (_dragGhostImage.Source is null)
        {
            return;
        }

        _dragGhostHost.IsVisible = true;
        MoveDragGhost(position);
    }

    private void ClearCardDropIndicator()
    {
        _cardDropIndicator.IsVisible = false;
        _cardDropStageId = null;
        _cardDropBeforeCardId = null;
        _cardDropBucketId = null;
    }

    private void ShowCardDropIndicator(Control relativeTo, bool insertAbove)
    {
        try
        {
            var topLeft = relativeTo.TranslatePoint(new Point(0, 0), _dragGhostLayer);
            if (topLeft is null)
            {
                return;
            }

            var y = insertAbove
                ? topLeft.Value.Y - 2
                : topLeft.Value.Y + relativeTo.Bounds.Height - 1;
            Canvas.SetLeft(_cardDropIndicator, topLeft.Value.X);
            Canvas.SetTop(_cardDropIndicator, y);
            _cardDropIndicator.Width = Math.Max(40, relativeTo.Bounds.Width);
            _cardDropIndicator.IsVisible = true;
        }
        catch
        {
            _cardDropIndicator.IsVisible = false;
        }
    }

    private async Task<(DataTransfer Data, CardClipboardPayload? Payload)> BuildDragDataTransferAsync(
        string payload)
    {
        var data = new DataTransfer();
        if (!payload.StartsWith(CardDragPrefix, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(_projectRoot))
        {
            data.Add(DataTransferItem.CreateText(payload));
            return (data, null);
        }

        var cardId = payload[CardDragPrefix.Length..];
        var orderedIds = GetDragMoveOrderedCardIds(cardId);
        try
        {
            var clipboardPayload = await _cardClipboardUi.Operations.BuildPayloadAsync(
                _projectRoot,
                orderedIds,
                "copy");
            CardClipboardUiService.PackPayload(data, clipboardPayload, localCardDragText: payload);
            return (data, clipboardPayload);
        }
        catch
        {
            data.Add(DataTransferItem.CreateText(payload));
            return (data, null);
        }
    }

    private static async Task ClearOwnedDragSessionSoonAsync()
    {
        try
        {
            await Task.Delay(2500);
            CardCrossInstanceDragBridge.EndIfOwned();
        }
        catch
        {
            // Ignore.
        }
    }

    private void PollForeignCardDrag()
    {
        UpdateOwnDragGhostForPointer();
        UpdateForeignDragGhost();
    }

    private void UpdateOwnDragGhostForPointer()
    {
        if (!_ownCardDragActive || _dragGhostImage.Source is null)
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null || !ScreenMouse.IsPointerOverTopLevel(topLevel))
        {
            SuppressDragGhostVisual();
            return;
        }

        if (!ScreenMouse.TryGetPosition(out var screen)
            || !TryMapScreenToDashboard(topLevel, screen, out var local))
        {
            SuppressDragGhostVisual();
            return;
        }

        RevealDragGhostAt(local);
    }

    private void UpdateForeignDragGhost()
    {
        if (_ownCardDragActive)
        {
            return;
        }

        if (_state is null || _isBoardEditing)
        {
            HideForeignDragChrome();
            return;
        }

        if (!CardCrossInstanceDragBridge.TryGetForeignSession(out var payload, out var info)
            || payload is null)
        {
            HideForeignDragChrome();
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            HideForeignDragChrome();
            return;
        }

        var over = ScreenMouse.IsPointerOverTopLevel(topLevel);
        if (!info.Released && over
            && ScreenMouse.TryGetPosition(out var screen)
            && TryMapScreenToDashboard(topLevel, screen, out var local))
        {
            EnsureForeignGhostImage(info.GhostPngPath, payload);
            RevealDragGhostAt(local);
        }
        else if (!info.Released)
        {
            SuppressDragGhostVisual();
        }

        if (!info.Released || !over)
        {
            if (info.Released)
            {
                HideForeignDragChrome();
            }

            return;
        }

        if (!CardCrossInstanceDragBridge.TryClaimReleased(out var claimed, out var releaseScreen)
            || claimed is null)
        {
            return;
        }

        HideForeignDragChrome();
        CardClipboardPasteTarget target;
        try
        {
            if (TryMapScreenToDashboard(topLevel, releaseScreen, out var dropLocal))
            {
                target = ResolveDropTargetAt(dropLocal);
            }
            else
            {
                target = ResolvePasteTarget(preferSelectionParent: false, allowPointerFallback: false);
            }
        }
        catch
        {
            target = ResolvePasteTarget(preferSelectionParent: false, allowPointerFallback: false);
        }

        CardClipboardDropRequested?.Invoke(
            this,
            new CardClipboardDropRequest(claimed, target.Parent, target.BeforeCardId, this));
    }

    private void EnsureForeignGhostImage(string? ghostPngPath, CardClipboardPayload payload)
    {
        var key = ghostPngPath ?? "";
        if (string.Equals(_foreignGhostPathLoaded, key, StringComparison.Ordinal)
            && _dragGhostImage.Source is not null)
        {
            return;
        }

        _foreignGhostPathLoaded = key;
        var previous = _dragGhostImage.Source;
        _dragGhostImage.Source = null;
        if (previous is IDisposable disposable)
        {
            try
            {
                disposable.Dispose();
            }
            catch
            {
                // Ignore.
            }
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(ghostPngPath) && File.Exists(ghostPngPath))
            {
                var bitmap = new Bitmap(ghostPngPath);
                _dragGhostImage.Source = bitmap;
                _dragGhostHost.Width = bitmap.Size.Width;
                _dragGhostHost.Height = bitmap.Size.Height;
                return;
            }
        }
        catch
        {
            // Fall through to synthetic ghost.
        }

        _dragGhostImage.Source = RenderSyntheticCardGhost(payload);
    }

    private Bitmap? RenderSyntheticCardGhost(CardClipboardPayload payload)
    {
        try
        {
            var title = payload.Items.FirstOrDefault()?.Title ?? "Card";
            if (payload.Items.Count > 1)
            {
                title = $"{payload.Items.Count} cards";
            }

            var face = new Border
            {
                Width = 220,
                MinHeight = 56,
                Padding = new Thickness(12, 10),
                Background = new SolidColorBrush(Color.Parse("#F5F7FA")),
                BorderBrush = new SolidColorBrush(Color.Parse("#CBD5E1")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = new TextBlock
                {
                    Text = title,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 13,
                    Foreground = new SolidColorBrush(Color.Parse("#0F172A"))
                }
            };
            face.Measure(new Size(220, 200));
            face.Arrange(new Rect(face.DesiredSize));
            var size = new PixelSize(
                Math.Max(1, (int)Math.Ceiling(face.Bounds.Width)),
                Math.Max(1, (int)Math.Ceiling(face.Bounds.Height)));
            var bitmap = new RenderTargetBitmap(size);
            bitmap.Render(face);
            _dragGhostHost.Width = face.Bounds.Width;
            _dragGhostHost.Height = face.Bounds.Height;
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private void HideForeignDragChrome()
    {
        if (!_ownCardDragActive)
        {
            HideDragGhost();
        }
    }

    private bool TryMapScreenToDashboard(TopLevel topLevel, PixelPoint screen, out Point local)
    {
        local = default;
        try
        {
            var inTop = topLevel.PointToClient(screen);
            var translated = topLevel.TranslatePoint(inTop, this);
            if (translated is null)
            {
                return false;
            }

            local = translated.Value;
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Maps a board-local point to a paste parent (stage or bucket).</summary>
    public CardClipboardPasteTarget ResolveDropTargetAt(Point point)
    {
        if (_state is null)
        {
            return ResolvePasteTarget(preferSelectionParent: false, allowPointerFallback: false);
        }

        if (TryHitTaggedPasteTarget(point, out var hitTarget))
        {
            return hitTarget;
        }

        if (!string.IsNullOrWhiteSpace(_openBucketId))
        {
            return new CardClipboardPasteTarget { Parent = CardParent.ForBucket(_openBucketId) };
        }

        return ResolvePasteTarget(preferSelectionParent: false, allowPointerFallback: false);
    }

    private void OnBoardDragOver(object? sender, DragEventArgs e)
    {
        MoveDragGhost(e.GetPosition(this));

        var payload = e.DataTransfer?.TryGetText();
        if (!string.IsNullOrWhiteSpace(payload)
            && payload.StartsWith(ColumnDragPrefix, StringComparison.OrdinalIgnoreCase))
        {
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
            return;
        }

        if (CardClipboardUiService.TryGetLocalCardDragText(e.DataTransfer) is not null
            || CardClipboardUiService.CanAcceptCardClipboardDrag(e.DataTransfer))
        {
            e.DragEffects = DragDropEffects.Move | DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnBoardDragLeave(object? sender, DragEventArgs e)
    {
        // Ghost cleanup is also handled in finally of DoDragDropAsync.
    }

    private void OnBoardDrop(object? sender, DragEventArgs e)
    {
        if (e.Handled || _state is null || _isBoardEditing)
        {
            HideDragGhost();
            return;
        }

        // Fallback when a stage/card handler did not consume the drop (e.g. empty chrome).
        if (TryGetLiveCardFromDataTransfer(e.DataTransfer, out _))
        {
            return;
        }

        var clipboardPayload = CardClipboardUiService.TryReadFromDataTransfer(e.DataTransfer);
        HideDragGhost();
        if (clipboardPayload is null)
        {
            return;
        }

        var target = ResolveDropTargetAt(e.GetPosition(this));
        CardClipboardDropRequested?.Invoke(
            this,
            new CardClipboardDropRequest(clipboardPayload, target.Parent, target.BeforeCardId, this));
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void AttachCardDropHandlers(Control target, string stageId)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            MoveDragGhost(e.GetPosition(this));
            if (TryGetAttachmentDropCardId(target, e.DataTransfer, out string _))
            {
                e.DragEffects = DragDropEffects.Copy;
                e.Handled = true;
                return;
            }

            if (TryGetLiveCardFromDataTransfer(e.DataTransfer, out CardRecord? liveCard)
                && liveCard is not null)
            {
                e.DragEffects = DragDropEffects.Move;
                UpdateCardDropTarget(stageId, e);
                e.Handled = true;
                return;
            }

            if (CardClipboardUiService.CanAcceptCardClipboardDrag(e.DataTransfer))
            {
                e.DragEffects = DragDropEffects.Copy;
                UpdateCardDropTarget(stageId, e);
                e.Handled = true;
                return;
            }

            // Do not mark Handled — let board/window handlers accept text drops.
            e.DragEffects = DragDropEffects.None;
        });
        target.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (_state is null)
            {
                HideDragGhost();
                return;
            }

            // Card clipboard text takes priority over file/attachment heuristics when present.
            var clipboardPayload = CardClipboardUiService.TryReadFromDataTransfer(e.DataTransfer);
            if (clipboardPayload is not null)
            {
                UpdateCardDropTarget(stageId, e);
                var beforeCardId = _cardDropBeforeCardId;
                var targetStage = _cardDropStageId ?? stageId;
                var targetBucketId = _cardDropBucketId;
                HideDragGhost();

                if (!string.IsNullOrWhiteSpace(_projectRoot)
                    && clipboardPayload.IsSameProject(_projectRoot)
                    && TryResolveLocalCardsFromClipboard(clipboardPayload, out var localCard, out var localOrdered)
                    && localCard is not null)
                {
                    if (targetBucketId is not null
                        && localOrdered.Any(id =>
                            _state.Cards.Any(candidate =>
                                string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase)
                                && DodaluBoardRules.IsBucket(candidate))))
                    {
                        e.Handled = true;
                        return;
                    }

                    MoveCardStageRequested?.Invoke(
                        this,
                        new CardStageMoveRequest(
                            localCard,
                            targetStage,
                            beforeCardId,
                            InsertAtPosition: true,
                            OrderedCardIds: localOrdered.Count > 1 ? localOrdered : null,
                            TargetBucketId: targetBucketId));
                    e.Handled = true;
                    return;
                }

                var parent = !string.IsNullOrWhiteSpace(targetBucketId)
                    ? CardParent.ForBucket(targetBucketId)
                    : CardParent.ForStage(targetStage);
                CardClipboardDropRequested?.Invoke(
                    this,
                    new CardClipboardDropRequest(clipboardPayload, parent, beforeCardId, target));
                e.DragEffects = DragDropEffects.Copy;
                e.Handled = true;
                return;
            }

            if (TryGetAttachmentDropCardId(target, e.DataTransfer, out var attachmentCardId))
            {
                HideDragGhost();
                var paths = AttachmentInputPaths.FromDataTransfer(e.DataTransfer);
                if (paths.Count > 0)
                {
                    e.DragEffects = DragDropEffects.Copy;
                    CardFilesDropped?.Invoke(this, new CardFilesDropRequest(attachmentCardId, paths));
                }

                e.Handled = true;
                return;
            }

            UpdateCardDropTarget(stageId, e);
            var moveBeforeCardId = _cardDropBeforeCardId;
            var moveTargetStage = _cardDropStageId ?? stageId;
            var moveTargetBucketId = _cardDropBucketId;

            if (TryGetLiveCardFromDataTransfer(e.DataTransfer, out var card) && card is not null)
            {
                var orderedCardIds = GetDragMoveOrderedCardIds(card.Id);
                HideDragGhost();

                if (moveTargetBucketId is not null
                    && orderedCardIds.Any(id =>
                        _state.Cards.Any(candidate =>
                            string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase)
                            && DodaluBoardRules.IsBucket(candidate))))
                {
                    e.Handled = true;
                    return;
                }

                MoveCardStageRequested?.Invoke(
                    this,
                    new CardStageMoveRequest(
                        card,
                        moveTargetStage,
                        moveBeforeCardId,
                        InsertAtPosition: true,
                        OrderedCardIds: orderedCardIds.Count > 1 ? orderedCardIds : null,
                        TargetBucketId: moveTargetBucketId));
                e.Handled = true;
                return;
            }

            HideDragGhost();
        });
    }

    private bool TryGetAttachmentDropCardId(
        Control target,
        IDataTransfer? dataTransfer,
        out string cardId)
    {
        cardId = "";
        if (_state is null
            || target.Tag is not string candidateId
            || string.IsNullOrWhiteSpace(candidateId))
        {
            return false;
        }

        var card = _state.Cards.FirstOrDefault(c =>
            string.Equals(c.Id, candidateId, StringComparison.OrdinalIgnoreCase));
        if (card is null || DodaluBoardRules.IsBucket(card))
        {
            return false;
        }

        if (AttachmentInputPaths.FromDataTransfer(dataTransfer).Count > 0
            || dataTransfer?.Contains(DataFormat.File) == true)
        {
            cardId = candidateId;
            return true;
        }

        return false;
    }

    private void AttachParentDropHandlers(Control target, CardParent parent)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            MoveDragGhost(e.GetPosition(this));
            if (TryGetAttachmentDropCardId(target, e.DataTransfer, out string _))
            {
                e.DragEffects = DragDropEffects.Copy;
                e.Handled = true;
                return;
            }

            if (TryGetLiveCardFromDataTransfer(e.DataTransfer, out var dragged)
                && dragged is not null
                && !DodaluBoardRules.IsBucket(dragged))
            {
                e.DragEffects = DragDropEffects.Move;
                UpdateParentDropTarget(parent, e);
                e.Handled = true;
                return;
            }

            if (CardClipboardUiService.CanAcceptCardClipboardDrag(e.DataTransfer)
                && !ClipboardPayloadContainsBucket(e.DataTransfer))
            {
                e.DragEffects = DragDropEffects.Copy;
                UpdateParentDropTarget(parent, e);
                e.Handled = true;
                return;
            }

            e.DragEffects = DragDropEffects.None;
        });
        target.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (_state is null)
            {
                HideDragGhost();
                return;
            }

            var clipboardPayload = CardClipboardUiService.TryReadFromDataTransfer(e.DataTransfer);
            if (clipboardPayload is not null && !ClipboardPayloadContainsBucket(clipboardPayload))
            {
                UpdateParentDropTarget(parent, e);
                var beforeCardId = _cardDropBeforeCardId;
                HideDragGhost();

                if (!string.IsNullOrWhiteSpace(_projectRoot)
                    && clipboardPayload.IsSameProject(_projectRoot)
                    && TryResolveLocalCardsFromClipboard(clipboardPayload, out var localCard, out var localOrdered)
                    && localCard is not null)
                {
                    if (localOrdered.Any(id =>
                            _state.Cards.Any(candidate =>
                                string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase)
                                && DodaluBoardRules.IsBucket(candidate))))
                    {
                        e.Handled = true;
                        return;
                    }

                    MoveCardStageRequested?.Invoke(
                        this,
                        new CardStageMoveRequest(
                            localCard,
                            TargetStage: "",
                            BeforeCardId: beforeCardId,
                            InsertAtPosition: true,
                            OrderedCardIds: localOrdered.Count > 1 ? localOrdered : null,
                            TargetBucketId: parent.Id));
                    e.Handled = true;
                    return;
                }

                CardClipboardDropRequested?.Invoke(
                    this,
                    new CardClipboardDropRequest(clipboardPayload, parent, beforeCardId, target));
                e.DragEffects = DragDropEffects.Copy;
                e.Handled = true;
                return;
            }

            if (TryGetAttachmentDropCardId(target, e.DataTransfer, out var attachmentCardId))
            {
                HideDragGhost();
                var paths = AttachmentInputPaths.FromDataTransfer(e.DataTransfer);
                if (paths.Count > 0)
                {
                    e.DragEffects = DragDropEffects.Copy;
                    CardFilesDropped?.Invoke(this, new CardFilesDropRequest(attachmentCardId, paths));
                }

                e.Handled = true;
                return;
            }

            UpdateParentDropTarget(parent, e);
            var moveBefore = _cardDropBeforeCardId;

            if (TryGetLiveCardFromDataTransfer(e.DataTransfer, out var card) && card is not null)
            {
                var orderedCardIds = GetDragMoveOrderedCardIds(card.Id);
                HideDragGhost();
                if (orderedCardIds.Any(id =>
                        _state.Cards.Any(candidate =>
                            string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase)
                            && DodaluBoardRules.IsBucket(candidate))))
                {
                    e.Handled = true;
                    return;
                }

                MoveCardStageRequested?.Invoke(
                    this,
                    new CardStageMoveRequest(
                        card,
                        TargetStage: "",
                        BeforeCardId: moveBefore,
                        InsertAtPosition: true,
                        OrderedCardIds: orderedCardIds.Count > 1 ? orderedCardIds : null,
                        TargetBucketId: parent.Id));
                e.Handled = true;
                return;
            }

            HideDragGhost();
        });
    }

    private void UpdateParentDropTarget(CardParent parent, DragEventArgs e)
    {
        if (_state is null)
        {
            ClearCardDropIndicator();
            return;
        }

        _cardDropStageId = null;
        _cardDropBucketId = parent.Id;
        var cardBorder = FindCardBorder(e.Source as Visual)
                         ?? FindNearestCardBorder(e.Source as Visual, e);
        if (cardBorder?.Tag is string targetCardId
            && !string.IsNullOrWhiteSpace(targetCardId))
        {
            var localY = e.GetPosition(cardBorder).Y;
            var insertAbove = localY < cardBorder.Bounds.Height / 2.0;
            if (insertAbove)
            {
                _cardDropBeforeCardId = targetCardId;
                ShowCardDropIndicator(cardBorder, insertAbove: true);
            }
            else
            {
                _cardDropBeforeCardId = DodaluBoardRules.FindNextCardIdAmongSiblings(
                    _state,
                    parent,
                    targetCardId);
                ShowCardDropIndicator(cardBorder, insertAbove: false);
            }

            return;
        }

        _cardDropBeforeCardId = null;
        _cardDropIndicator.IsVisible = false;
    }

    private void AttachArchivedColumnDropHandlers(Control target)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            MoveDragGhost(e.GetPosition(this));
            if (!TryGetLiveCardFromDataTransfer(e.DataTransfer, out CardRecord? liveCard)
                || liveCard is null)
            {
                e.DragEffects = DragDropEffects.None;
                e.Handled = true;
                return;
            }

            ClearCardDropIndicator();
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
        });
        target.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            var live = TryGetLiveCardFromDataTransfer(e.DataTransfer, out var card);
            HideDragGhost();
            if (!live || card is null)
            {
                return;
            }

            // Same path as trash / context Archive — soft-archive, no confirm.
            RemoveCardRequested?.Invoke(this, card);
            e.Handled = true;
        });
    }

    private bool TryGetLiveCardFromDataTransfer(IDataTransfer? dataTransfer, out CardRecord? card)
    {
        card = null;
        var local = CardClipboardUiService.TryGetLocalCardDragText(dataTransfer);
        if (local is null)
        {
            return false;
        }

        return TryGetLiveCardFromDragPayload(local, out card);
    }

    private bool TryResolveLocalCardsFromClipboard(
        CardClipboardPayload payload,
        out CardRecord? primary,
        out List<string> orderedIds)
    {
        primary = null;
        orderedIds = [];
        if (_state is null || payload.Items.Count == 0)
        {
            return false;
        }

        foreach (var item in payload.Items)
        {
            var card = _state.Cards.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, item.SourceId, StringComparison.OrdinalIgnoreCase)
                && !candidate.IsArchived);
            if (card is null)
            {
                orderedIds.Clear();
                return false;
            }

            orderedIds.Add(card.Id);
            primary ??= card;
        }

        return primary is not null;
    }

    private static bool ClipboardPayloadContainsBucket(IDataTransfer? dataTransfer)
    {
        var payload = CardClipboardUiService.TryReadFromDataTransfer(dataTransfer);
        return ClipboardPayloadContainsBucket(payload);
    }

    private static bool ClipboardPayloadContainsBucket(CardClipboardPayload? payload)
    {
        if (payload is null)
        {
            return false;
        }

        return payload.Items.Any(item =>
            string.Equals(item.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase));
    }

    private bool TryGetLiveCardFromDragPayload(string payload, out CardRecord? card)
    {
        card = null;
        if (_state is null
            || !payload.StartsWith(CardDragPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var cardId = payload[CardDragPrefix.Length..];
        card = _state.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, cardId, StringComparison.OrdinalIgnoreCase));
        return card is { IsArchived: false };
    }

    private void UpdateCardDropTarget(string stageId, DragEventArgs e)
    {
        if (_state is null)
        {
            ClearCardDropIndicator();
            return;
        }

        _cardDropStageId = stageId;
        _cardDropBucketId = null;

        // Dropping on the column header (or a collapsed strip) inserts at the top.
        if (IsOverColumnHeader(e.Source as Visual) || IsStageCollapsed(stageId))
        {
            ApplyInsertAtTopOfStage(stageId);
            return;
        }

        var cardBorder = FindCardBorder(e.Source as Visual)
                         ?? FindNearestCardBorder(e.Source as Visual, e);
        if (cardBorder?.Tag is string targetCardId
            && !string.IsNullOrWhiteSpace(targetCardId))
        {
            var target = _state.Cards.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, targetCardId, StringComparison.OrdinalIgnoreCase));
            if (target is not null
                && DodaluBoardRules.IsBucket(target)
                && TryGetLiveCardFromDragPayload(e.DataTransfer?.TryGetText() ?? "", out var dragged)
                && dragged is not null
                && !DodaluBoardRules.IsBucket(dragged)
                && !string.Equals(dragged.Id, target.Id, StringComparison.OrdinalIgnoreCase))
            {
                _cardDropBucketId = target.Id;
                _cardDropBeforeCardId = null;
                _cardDropIndicator.IsVisible = false;
                return;
            }
            var localY = e.GetPosition(cardBorder).Y;
            var insertAbove = localY < cardBorder.Bounds.Height / 2.0;
            if (insertAbove)
            {
                _cardDropBeforeCardId = targetCardId;
                ShowCardDropIndicator(cardBorder, insertAbove: true);
            }
            else
            {
                _cardDropBeforeCardId = DodaluBoardRules.FindNextCardIdInStage(
                    _state,
                    stageId,
                    targetCardId);
                ShowCardDropIndicator(cardBorder, insertAbove: false);
            }

            return;
        }

        // Empty column / padding area: append.
        _cardDropBeforeCardId = null;
        _cardDropIndicator.IsVisible = false;
    }

    private void ApplyInsertAtTopOfStage(string stageId)
    {
        _cardDropBeforeCardId = FindFirstCardIdInStage(stageId);
        if (_cardDropBeforeCardId is not null
            && FindCardBorderById(_cardDropBeforeCardId) is { } firstCard)
        {
            ShowCardDropIndicator(firstCard, insertAbove: true);
            return;
        }

        _cardDropIndicator.IsVisible = false;
    }

    private string? FindFirstCardIdInStage(string stageId)
    {
        if (_state is null)
        {
            return null;
        }

        return _state.Cards
            .Where(card =>
                !card.IsArchived
                && string.Equals(card.StageId, stageId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(card => card.Index)
            .ThenBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(card => card.Id, StringComparer.OrdinalIgnoreCase)
            .Select(card => card.Id)
            .FirstOrDefault();
    }

    private static bool IsOverColumnHeader(Visual? source)
    {
        for (var current = source; current is not null; current = current.GetVisualParent())
        {
            if (current is StyledElement { Classes: { } classes }
                && classes.Contains("dodalu-column-header"))
            {
                return true;
            }
        }

        return false;
    }

    private Border? FindCardBorderById(string? cardId)
    {
        if (string.IsNullOrWhiteSpace(cardId))
        {
            return null;
        }

        return this.GetVisualDescendants()
            .OfType<Border>()
            .FirstOrDefault(border =>
                border.Classes.Contains("dodalu-card")
                && border.Tag is string tag
                && string.Equals(tag, cardId, StringComparison.OrdinalIgnoreCase));
    }

    private static Border? FindCardBorder(Visual? source)
    {
        for (var current = source; current is not null; current = current.GetVisualParent())
        {
            if (current is Border border
                && border.Classes.Contains("dodalu-card")
                && border.Tag is string tag
                && !string.IsNullOrWhiteSpace(tag))
            {
                return border;
            }
        }

        return null;
    }

    private static Border? FindNearestCardBorder(Visual? source, DragEventArgs e)
    {
        StackPanel? stack = null;
        for (var current = source; current is not null; current = current.GetVisualParent())
        {
            if (current is StackPanel panel)
            {
                stack = panel;
                break;
            }
        }

        if (stack is null)
        {
            return null;
        }

        var position = e.GetPosition(stack);
        Border? lastCard = null;
        foreach (var child in stack.Children)
        {
            if (child is not Border border
                || !border.Classes.Contains("dodalu-card")
                || border.Tag is not string)
            {
                continue;
            }

            if (position.Y < border.Bounds.Top)
            {
                return border;
            }

            if (position.Y <= border.Bounds.Bottom)
            {
                return border;
            }

            lastCard = border;
        }

        return lastCard;
    }

    private void AttachColumnDropHandlers(Control target, string targetStageId)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            MoveDragGhost(e.GetPosition(this));
            var payload = e.DataTransfer?.TryGetText();
            if (payload is not null && payload.StartsWith(ColumnDragPrefix, StringComparison.OrdinalIgnoreCase))
            {
                e.DragEffects = DragDropEffects.Move;
                e.Handled = true;
            }
        });
        target.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            HideDragGhost();
            if (_state is null)
            {
                return;
            }

            var payload = e.DataTransfer?.TryGetText();
            if (payload is null || !payload.StartsWith(ColumnDragPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var sourceId = payload[ColumnDragPrefix.Length..];
            if (string.Equals(sourceId, targetStageId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var ordered = _state.Stages.OrderBy(stage => stage.Index).ToList();
            var source = ordered.FirstOrDefault(stage =>
                string.Equals(stage.Id, sourceId, StringComparison.OrdinalIgnoreCase));
            var targetIndex = ordered.FindIndex(stage =>
                string.Equals(stage.Id, targetStageId, StringComparison.OrdinalIgnoreCase));
            if (source is null || targetIndex < 0)
            {
                return;
            }

            ordered.RemoveAll(stage => string.Equals(stage.Id, sourceId, StringComparison.OrdinalIgnoreCase));
            ordered.Insert(Math.Min(targetIndex, ordered.Count), source);
            for (var i = 0; i < ordered.Count; i++)
            {
                ordered[i] = new StageDefinition
                {
                    Id = ordered[i].Id,
                    Title = ordered[i].Title,
                    Index = (i + 1) * 10,
                    BackgroundColor = ordered[i].BackgroundColor,
                    Width = ordered[i].Width
                };
            }

            ReorderColumnsRequested?.Invoke(this, ordered);
            e.Handled = true;
        });
    }

    private void ShowMoveAllFlyout(Control launcher, string sourceStageId)
    {
        var visibleIds = GetVisibleCardIds(sourceStageId);
        if (visibleIds.Count == 0)
        {
            return;
        }

        var targets = GetMoveAllTargetStages(sourceStageId);
        if (targets.Count == 0)
        {
            return;
        }

        var panel = new StackPanel
        {
            Spacing = 2,
            MinWidth = 160,
            Margin = new Thickness(6)
        };
        Flyout? flyout = null;
        foreach (var target in targets)
        {
            var targetStage = target;
            var item = new Button
            {
                Content = StageComboHelper.CreateStageChip(targetStage),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            item.Click += (_, args) =>
            {
                flyout?.Hide();
                MoveVisibleCardsRequested?.Invoke(
                    this,
                    new MoveVisibleCardsRequest(sourceStageId, targetStage.Id, visibleIds));
                args.Handled = true;
            };
            panel.Children.Add(item);
        }

        flyout = new Flyout
        {
            Content = panel,
            Placement = PlacementMode.BottomEdgeAlignedRight
        };
        if (launcher is Button button)
        {
            button.Flyout = flyout;
        }

        flyout.ShowAt(launcher);
    }

    private IReadOnlyList<string> SiblingIdsForRange(CardRecord card)
    {
        if (_state is null)
        {
            return [];
        }

        if (card.Parent is { } parent
            && string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            return SortStageCards(DodaluBoardRules.ActiveChildren(_state, parent.Id))
                .Select(item => item.Id)
                .ToList();
        }

        return GetVisibleCardIds(card.StageId);
    }

    internal static IReadOnlyList<string> TopLevelLiveCardIds(
        IEnumerable<CardRecord> cards,
        string stageId) =>
        SortStageCards(cards.Where(card => DodaluBoardRules.IsTopLevelInStage(card, stageId)))
            .Select(card => card.Id)
            .ToList();

    private IReadOnlyList<string> GetSelectableStageCardIds(string stageId)
    {
        if (_state is null)
        {
            return [];
        }

        var topLevel = _state.Cards.Where(card =>
            DodaluBoardRules.IsTopLevelInStage(card, stageId));
        return FilterStageCards(stageId, SortStageCards(topLevel))
            .Select(card => card.Id)
            .ToList();
    }

    private bool SelectCardsInStage(string stageId, bool addToSelection)
    {
        var ids = GetSelectableStageCardIds(stageId);
        if (ids.Count == 0)
        {
            return false;
        }

        if (addToSelection)
        {
            AddCardsToSelection(ids);
        }
        else
        {
            ReplaceCardSelection(ids);
        }

        MoveLastSelected(ids[^1]);
        return true;
    }

    private IReadOnlyList<string> GetVisibleCardIds(string stageId)
    {
        if (_state is null)
        {
            return [];
        }

        var stageCards = SortStageCards(
            _state.Cards.Where(card =>
                !card.IsArchived
                && string.Equals(card.StageId, stageId, StringComparison.OrdinalIgnoreCase)));
        return FilterStageCards(stageId, stageCards)
            .Select(card => card.Id)
            .ToList();
    }

    private IReadOnlyList<StageDefinition> GetMoveAllTargetStages(string sourceStageId)
    {
        if (_state is null)
        {
            return [];
        }

        return _state.Stages
            .OrderBy(stage => stage.Index)
            .Where(stage => !string.Equals(stage.Id, sourceStageId, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void RequestDeleteVisibleCards(StageDefinition stage, Control? launcher)
    {
        var visibleIds = GetVisibleCardIds(stage.Id);
        if (visibleIds.Count == 0)
        {
            return;
        }

        DeleteVisibleCardsRequested?.Invoke(
            this,
            new DeleteVisibleCardsRequest(stage.Id, stage.Title, visibleIds, launcher));
    }

    private ContextMenu? CreateColumnContextMenu(StageDefinition stage, Control launcher)
    {
        var menu = new ContextMenu();
        if (!_isBoardEditing)
        {
            var addCard = new MenuItem { Header = "Add Card" };
            addCard.Click += (_, _) =>
                CreateCardRequested?.Invoke(this, new CreateCardLaunchRequest(stage.Id, launcher));
            menu.Items.Add(addCard);
            var addBucket = new MenuItem { Header = "Add Bucket" };
            addBucket.Click += (_, _) =>
                CreateBucketRequested?.Invoke(this, new CreateCardLaunchRequest(stage.Id, launcher));
            menu.Items.Add(addBucket);

            var paste = new MenuItem { Header = "Paste" };
            paste.Click += (_, _) => CardClipboardPasteRequested?.Invoke(
                this,
                new CardClipboardPasteRequest(
                    CardParent.ForStage(stage.Id),
                    BeforeCardId: null,
                    Launcher: launcher));
            menu.Items.Add(paste);

            if (GetSelectableStageCardIds(stage.Id).Count > 0)
            {
                var selectAll = new MenuItem { Header = "Select All Cards" };
                selectAll.Click += (_, _) => SelectCardsInStage(stage.Id, addToSelection: false);
                menu.Items.Add(selectAll);
            }
        }

        var edit = new MenuItem { Header = "Edit Stage" };
        edit.Click += (_, _) =>
            UpdateColumnRequested?.Invoke(this, new ColumnEditLaunchRequest(stage, launcher));
        menu.Items.Add(edit);

        var visibleIds = GetVisibleCardIds(stage.Id);
        var targets = GetMoveAllTargetStages(stage.Id);
        if (visibleIds.Count > 0 && targets.Count > 0)
        {
            var moveAll = new MenuItem { Header = "Move All Visible Cards" };
            foreach (var target in targets)
            {
                var targetStage = target;
                var item = CreateColoredStageMenuItem(targetStage);
                item.Click += (_, _) =>
                    MoveVisibleCardsRequested?.Invoke(
                        this,
                        new MoveVisibleCardsRequest(stage.Id, targetStage.Id, visibleIds));
                moveAll.Items.Add(item);
            }

            menu.Items.Add(moveAll);
        }

        if (visibleIds.Count > 0)
        {
            var useArchive = _state?.Features.UsesCardArchive != false;
            var removeAll = new MenuItem
            {
                Header = useArchive
                    ? "Archive All Visible Cards"
                    : "Delete All Visible Cards"
            };
            removeAll.Click += (_, _) => RequestDeleteVisibleCards(stage, launcher);
            menu.Items.Add(removeAll);
        }

        if (!_isBoardEditing && _state?.Features.ShowsStageTagFilters == true)
        {
            var stageCards = SortStageCards(
                (_state.Cards ?? []).Where(card =>
                    !card.IsArchived
                    && string.Equals(card.StageId, stage.Id, StringComparison.OrdinalIgnoreCase)));
            var columnTags = CollectColumnTags(stageCards, _state.Tags ?? []);
            var hasUntaggedCards = stageCards.Any(IsUntaggedCard);
            if (columnTags.Count > 0 || hasUntaggedCards)
            {
                var filterMenu = new MenuItem { Header = "Filter by Tag" };
                if (hasUntaggedCards)
                {
                    var untagged = new MenuItem { Header = "Untagged" };
                    untagged.Click += (_, _) => ApplyStageTagFilterSelection(
                        stage.Id,
                        selectedTagId: null,
                        includeUntaggedOnly: true,
                        columnTags,
                        hasUntaggedCards);
                    filterMenu.Items.Add(untagged);
                }

                foreach (var tag in columnTags)
                {
                    var tagItem = tag;
                    var item = CreateColoredTagMenuItem(tagItem);
                    item.Click += (_, _) => ApplyStageTagFilterSelection(
                        stage.Id,
                        tagItem.Id,
                        includeUntaggedOnly: false,
                        columnTags,
                        hasUntaggedCards);
                    filterMenu.Items.Add(item);
                }

                menu.Items.Add(filterMenu);
            }
        }

        return menu;
    }

    private ContextMenu CreateBucketPaneContextMenu(CardRecord bucket, Control launcher)
    {
        var menu = new ContextMenu();
        menu.Opening += (_, args) =>
        {
            menu.Items.Clear();
            PopulateBucketPaneContextMenu(menu, bucket, launcher);
            if (menu.Items.Count == 0)
            {
                args.Cancel = true;
            }
        };
        return menu;
    }

    private void PopulateBucketPaneContextMenu(ContextMenu menu, CardRecord bucket, Control launcher)
    {
        if (!_isBoardEditing)
        {
            var addCard = new MenuItem { Header = "Add Card" };
            addCard.Click += (_, _) =>
                CreateCardInBucketRequested?.Invoke(
                    this,
                    new CreateCardInBucketLaunchRequest(bucket.Id, launcher));
            menu.Items.Add(addCard);

            var paste = new MenuItem { Header = "Paste" };
            paste.Click += (_, _) => CardClipboardPasteRequested?.Invoke(
                this,
                new CardClipboardPasteRequest(
                    CardParent.ForBucket(bucket.Id),
                    BeforeCardId: null,
                    Launcher: launcher));
            menu.Items.Add(paste);
        }

        var edit = new MenuItem { Header = "Edit Bucket" };
        edit.Click += (_, _) =>
            EditCardRequested?.Invoke(this, new CardEditLaunchRequest(bucket, launcher));
        menu.Items.Add(edit);

        var close = new MenuItem { Header = "Close Bucket" };
        close.Click += (_, _) => CloseOpenBucket();
        menu.Items.Add(close);

        var childIds = GetVisibleBucketChildIds(bucket);
        if (childIds.Count > 0 && _state is not null && _state.Stages.Count > 0)
        {
            var moveAll = new MenuItem { Header = "Move All Bucket Cards" };
            foreach (var target in _state.Stages.OrderBy(stage => stage.Index))
            {
                var targetStage = target;
                var item = CreateColoredStageMenuItem(targetStage);
                item.Click += (_, _) =>
                    MoveVisibleCardsRequested?.Invoke(
                        this,
                        new MoveVisibleCardsRequest(bucket.StageId, targetStage.Id, childIds));
                moveAll.Items.Add(item);
            }

            if (moveAll.Items.Count > 0)
            {
                menu.Items.Add(moveAll);
            }
        }

        if (childIds.Count > 0)
        {
            var useArchive = _state?.Features.UsesCardArchive != false;
            var removeAll = new MenuItem
            {
                Header = useArchive
                    ? "Archive All Bucket Cards"
                    : "Delete All Bucket Cards"
            };
            removeAll.Click += (_, _) =>
                DeleteVisibleCardsRequested?.Invoke(
                    this,
                    new DeleteVisibleCardsRequest(
                        bucket.StageId,
                        bucket.Title,
                        childIds,
                        launcher));
            menu.Items.Add(removeAll);
        }
    }

    private IReadOnlyList<string> GetVisibleBucketChildIds(CardRecord bucket)
    {
        if (_state is null)
        {
            return [];
        }

        var children = SortStageCards(DodaluBoardRules.ActiveChildren(_state, bucket.Id));
        return FilterCardsByTextSearch(FilterCardsByTags(bucket.StageId, children))
            .Select(card => card.Id)
            .ToList();
    }

    private void ApplyStageTagFilterSelection(
        string stageId,
        string? selectedTagId,
        bool includeUntaggedOnly,
        IReadOnlyList<TagDefinition> columnTags,
        bool hasUntaggedCards)
    {
        var filter = new StageTagFilter
        {
            IncludeUntagged = includeUntaggedOnly && hasUntaggedCards
        };
        if (!includeUntaggedOnly && !string.IsNullOrWhiteSpace(selectedTagId))
        {
            filter.SelectedTagIds.Add(selectedTagId);
        }

        var availableIds = columnTags
            .Select(tag => tag.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (ShouldPersistStageFilter(filter, availableIds, hasUntaggedCards))
        {
            _stageTagFilters[stageId] = filter;
        }
        else
        {
            _stageTagFilters.Remove(stageId);
        }

        RenderBoard();
    }

    private ContextMenu CreateCardContextMenuHost(CardRecord card, Control launcher)
    {
        var menu = new ContextMenu();
        menu.Opening += (_, args) =>
        {
            menu.Items.Clear();
            if (!TryPopulateCardContextMenu(menu, card, launcher))
            {
                args.Cancel = true;
            }
        };
        return menu;
    }

    private bool TryPopulateCardContextMenu(ContextMenu menu, CardRecord card, Control launcher)
    {
        var multiSelect = IsCardSelected(card.Id) && _selectedCardIds.Count > 1;
        if (_isBoardEditing && !multiSelect)
        {
            return false;
        }

        if (multiSelect)
        {
            PopulateMultiSelectCardContextMenu(menu, card, launcher);
            return menu.Items.Count > 0;
        }

        PopulateSingleCardContextMenu(menu, card, launcher);
        return menu.Items.Count > 0;
    }

    private void PopulateMultiSelectCardContextMenu(
        ContextMenu menu,
        CardRecord card,
        Control launcher)
    {
        var selectedIds = _selectedCardIds.ToList();
        var features = _state?.Features ?? BoardFeatures.CreateDefault();
        var copyNumbers = new MenuItem { Header = "Copy Card Numbers" };
        copyNumbers.Click += async (_, _) =>
            await CopySelectedCardNumbersAsync(launcher, selectedIds);
        menu.Items.Add(copyNumbers);

        AppendClipboardMenuItems(menu, selectedIds, launcher, contextCard: card);

        var selectionHasBucket = selectedIds.Any(id =>
            _state?.Cards.Any(candidate =>
                string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase)
                && DodaluBoardRules.IsBucket(candidate)) == true);
        var putIn = new MenuItem
        {
            Header = "Put In Bucket",
            IsEnabled = !selectionHasBucket
        };
        putIn.Click += (_, _) =>
            PutCardsInBucketRequested?.Invoke(this, new PutCardsInBucketLaunchRequest(selectedIds, launcher));
        menu.Items.Add(putIn);

        var useArchive = features.UsesCardArchive;
        var removeItem = new MenuItem { Header = useArchive ? "Archive" : "Delete" };
        removeItem.Click += (_, _) =>
            DeleteVisibleCardsRequested?.Invoke(
                this,
                new DeleteVisibleCardsRequest(
                    StageId: card.StageId,
                    StageTitle: null,
                    CardIds: selectedIds,
                    Launcher: launcher));
        menu.Items.Add(removeItem);

        if (_state is not null && _state.Stages.Count > 0)
        {
            var moveMenu = new MenuItem { Header = "Move to..." };
            foreach (var stage in _state.Stages.OrderBy(stage => stage.Index))
            {
                var targetStage = stage;
                var item = CreateColoredStageMenuItem(targetStage);
                item.Click += (_, _) => MoveCardStageRequested?.Invoke(
                    this,
                    new CardStageMoveRequest(
                        card,
                        targetStage.Id,
                        BeforeCardId: null,
                        InsertAtPosition: true,
                        OrderedCardIds: selectedIds));
                moveMenu.Items.Add(item);
            }

            if (moveMenu.Items.Count > 0)
            {
                menu.Items.Add(moveMenu);
            }
        }

        AppendCardTagAdjustMenuItems(menu, selectedIds);
    }

    private void PopulateSingleCardContextMenu(ContextMenu menu, CardRecord card, Control launcher)
    {
        var isBucket = DodaluBoardRules.IsBucket(card);
        var edit = new MenuItem { Header = isBucket ? "Edit Bucket" : "Edit..." };
        edit.Click += (_, _) => EditCardRequested?.Invoke(this, new CardEditLaunchRequest(card, launcher));
        menu.Items.Add(edit);

        if (isBucket)
        {
            if (IsBucketOpen(card.Id))
            {
                var close = new MenuItem { Header = "Close Bucket" };
                close.Click += (_, _) => CloseOpenBucket();
                menu.Items.Add(close);
            }
            else
            {
                var open = new MenuItem { Header = "Open Bucket" };
                open.Click += (_, _) => OpenBucket(card.Id);
                menu.Items.Add(open);
            }
        }

        var features = _state?.Features ?? BoardFeatures.CreateDefault();
        var copyNumber = new MenuItem { Header = "Copy Card Number" };
        copyNumber.Click += async (_, _) => await CopyCardReferenceAsync(launcher, card.Id);
        menu.Items.Add(copyNumber);

        AppendClipboardMenuItems(menu, [card.Id], launcher, contextCard: card);

        if (!isBucket)
        {
            var putIn = new MenuItem { Header = "Put In Bucket" };
            putIn.Click += (_, _) =>
                PutCardsInBucketRequested?.Invoke(
                    this,
                    new PutCardsInBucketLaunchRequest([card.Id], launcher));
            menu.Items.Add(putIn);
        }

        if (BackingDocumentConventions.IsVersionedMarkdownPath(card.BackingDoc)
            && !isBucket)
        {
            var viewSpec = new MenuItem { Header = "View Spec" };
            viewSpec.Click += (_, _) => CardRequested?.Invoke(this, card);
            menu.Items.Add(viewSpec);
        }

        var useArchive = features.UsesCardArchive;
        var removeItem = new MenuItem { Header = useArchive ? "Archive" : "Delete" };
        removeItem.Click += (_, _) => RemoveCardRequested?.Invoke(this, card);
        menu.Items.Add(removeItem);

        if (_state is not null && _state.Stages.Count > 0)
        {
            var moveMenu = new MenuItem { Header = "Move to..." };
            foreach (var stage in _state.Stages.OrderBy(stage => stage.Index))
            {
                if (string.Equals(stage.Id, card.StageId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var targetStage = stage;
                var item = CreateColoredStageMenuItem(targetStage);
                item.Click += (_, _) => MoveCardStageRequested?.Invoke(
                    this,
                    new CardStageMoveRequest(card, targetStage.Id));
                moveMenu.Items.Add(item);
            }

            if (moveMenu.Items.Count > 0)
            {
                menu.Items.Add(moveMenu);
            }
        }

        AppendCardTagAdjustMenuItems(menu, [card.Id]);
    }

    private void AppendClipboardMenuItems(
        ContextMenu menu,
        IReadOnlyList<string> cardIds,
        Control launcher,
        CardRecord contextCard)
    {
        if (_isBoardEditing || cardIds.Count == 0)
        {
            return;
        }

        var cut = new MenuItem { Header = "Cut" };
        cut.Click += (_, _) => CardClipboardCutRequested?.Invoke(
            this,
            new CardClipboardRequest(cardIds, launcher));
        menu.Items.Add(cut);

        var copy = new MenuItem { Header = "Copy" };
        copy.Click += (_, _) => CardClipboardCopyRequested?.Invoke(
            this,
            new CardClipboardRequest(cardIds, launcher));
        menu.Items.Add(copy);

        var paste = new MenuItem { Header = "Paste" };
        paste.Click += (_, _) =>
        {
            var target = ResolvePasteTargetFromCard(contextCard);
            CardClipboardPasteRequested?.Invoke(
                this,
                new CardClipboardPasteRequest(target.Parent, target.BeforeCardId, launcher));
        };
        menu.Items.Add(paste);

        if (_state is null || _state.Stages.Count == 0)
        {
            return;
        }

        var copyTo = new MenuItem { Header = "Copy to…" };
        foreach (var stage in _state.Stages.OrderBy(stage => stage.Index))
        {
            var targetStage = stage;
            var item = CreateColoredStageMenuItem(targetStage);
            item.Click += (_, _) => CardClipboardCopyToRequested?.Invoke(
                this,
                new CardClipboardCopyToRequest(
                    cardIds,
                    DestinationProjectRoot: null,
                    TargetStageId: targetStage.Id,
                    Launcher: launcher));
            copyTo.Items.Add(item);
        }

        var otherBoards = new MenuItem { Header = "Other boards…" };
        otherBoards.Items.Add(new MenuItem { Header = "(loading…)", IsEnabled = false });
        // Prefill when "Copy to…" opens so nested board→stage menus already exist
        // before "Other boards…" opens (async Clear on SubmenuOpened caused flicker).
        copyTo.SubmenuOpened += (_, _) => OtherBoardsCopyToSubmenuOpening?.Invoke(
            this,
            new OtherBoardsCopyToMenuEventArgs(otherBoards, cardIds, launcher));
        copyTo.Items.Add(otherBoards);
        menu.Items.Add(copyTo);
    }

    /// <summary>Open bucket id when a bucket pane is open.</summary>
    public string? OpenBucketId => _openBucketId;

    /// <summary>
    /// Paste destination for a card/bucket context menu: the right-clicked item’s
    /// container (into a bucket, or into the card’s parent after that card).
    /// </summary>
    public CardClipboardPasteTarget ResolvePasteTargetFromCard(CardRecord card)
    {
        if (_state is null)
        {
            return new CardClipboardPasteTarget { Parent = CardParent.ForStage("to-do") };
        }

        if (DodaluBoardRules.IsBucket(card))
        {
            return new CardClipboardPasteTarget
            {
                Parent = CardParent.ForBucket(card.Id),
                BeforeCardId = null
            };
        }

        var parent = card.Parent?.Clone()
            ?? CardParent.ForStage(
                card.StageId
                ?? _state.Stages.OrderBy(s => s.Index).FirstOrDefault()?.Id
                ?? "to-do");
        return new CardClipboardPasteTarget
        {
            Parent = parent,
            BeforeCardId = ResolveBeforeCardId(parent, card.Id)
        };
    }

    /// <summary>
    /// Keyboard / non-menu paste: open bucket → selection → optional pointer hit → first stage.
    /// Pointer is only used when <paramref name="allowPointerFallback"/> is true and no
    /// stronger indicator exists.
    /// </summary>
    public CardClipboardPasteTarget ResolvePasteTarget(
        bool preferSelectionParent = false,
        bool allowPointerFallback = false)
    {
        if (_state is null)
        {
            return new CardClipboardPasteTarget { Parent = CardParent.ForStage("to-do") };
        }

        if (!string.IsNullOrWhiteSpace(_openBucketId)
            && _state.Cards.Any(c =>
                string.Equals(c.Id, _openBucketId, StringComparison.OrdinalIgnoreCase)
                && DodaluBoardRules.IsBucket(c)
                && !c.IsArchived))
        {
            var beforeInBucket = ResolveBeforeCardId(
                CardParent.ForBucket(_openBucketId),
                _lastSelectedCardId);
            return new CardClipboardPasteTarget
            {
                Parent = CardParent.ForBucket(_openBucketId),
                BeforeCardId = beforeInBucket
            };
        }

        if (preferSelectionParent
            && !string.IsNullOrWhiteSpace(_lastSelectedCardId)
            && _state.Cards.FirstOrDefault(c =>
                string.Equals(c.Id, _lastSelectedCardId, StringComparison.OrdinalIgnoreCase)) is { } focused)
        {
            if (DodaluBoardRules.IsBucket(focused) && IsBucketOpen(focused.Id))
            {
                return new CardClipboardPasteTarget
                {
                    Parent = CardParent.ForBucket(focused.Id),
                    BeforeCardId = null
                };
            }

            var parent = focused.Parent?.Clone()
                ?? CardParent.ForStage(focused.StageId ?? _state.Stages.OrderBy(s => s.Index).First().Id);
            return new CardClipboardPasteTarget
            {
                Parent = parent,
                BeforeCardId = ResolveBeforeCardId(parent, focused.Id)
            };
        }

        if (allowPointerFallback
            && TopLevel.GetTopLevel(this) is { } topLevel
            && ScreenMouse.TryGetPosition(out var screen)
            && TryMapScreenToDashboard(topLevel, screen, out var local)
            && TryHitTaggedPasteTarget(local, out var hitTarget))
        {
            return hitTarget;
        }

        var stageId = _state.Stages.OrderBy(s => s.Index).Select(s => s.Id).FirstOrDefault() ?? "to-do";
        return new CardClipboardPasteTarget
        {
            Parent = CardParent.ForStage(stageId),
            BeforeCardId = null
        };
    }

    private bool TryHitTaggedPasteTarget(Point point, out CardClipboardPasteTarget target)
    {
        target = default!;
        if (_state is null)
        {
            return false;
        }

        var hit = this.InputHitTest(point) as Visual;
        for (var visual = hit; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is not Control control
                || control.Tag is not string id
                || string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            var card = _state.Cards.FirstOrDefault(c =>
                string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)
                && !c.IsArchived);
            if (card is not null)
            {
                target = ResolvePasteTargetFromCard(card);
                return true;
            }

            if (_state.Stages.Any(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)))
            {
                target = new CardClipboardPasteTarget { Parent = CardParent.ForStage(id) };
                return true;
            }
        }

        return false;
    }

    private string? ResolveBeforeCardId(CardParent parent, string? afterCardId)
    {
        if (_state is null || string.IsNullOrWhiteSpace(afterCardId))
        {
            return null;
        }

        var siblings = _state.Cards
            .Where(c => !c.IsArchived && c.Parent is not null && c.Parent.EqualsParent(parent))
            .OrderBy(c => c.Index)
            .ThenBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
            .Select(c => c.Id)
            .ToList();
        var index = siblings.FindIndex(id =>
            string.Equals(id, afterCardId, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || index + 1 >= siblings.Count)
        {
            return null;
        }

        return siblings[index + 1];
    }

    private static MenuItem CreateColoredStageMenuItem(StageDefinition stage) =>
        new()
        {
            Header = StageComboHelper.CreateStageChip(stage),
            Padding = new Thickness(2, 2)
        };

    private static MenuItem CreateColoredTagMenuItem(TagDefinition tag) =>
        new()
        {
            Header = CreateTagMenuChip(tag),
            Padding = new Thickness(2, 2)
        };

    private static Control CreateTagMenuChip(TagDefinition tag)
    {
        var color = string.IsNullOrWhiteSpace(tag.Color) ? TagColorPalette.Default : tag.Color;
        return new Border
        {
            Background = BoardColorPalette.BrushOrFallback(color, TagColorPalette.Default),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 4),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = tag.Title,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Foreground = BoardColorPalette.ContrastingInk(color),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            }
        };
    }

    private void AppendCardTagAdjustMenuItems(ContextMenu menu, IReadOnlyList<string> cardIds)
    {
        if (_state is null || cardIds.Count == 0)
        {
            return;
        }

        var cards = cardIds
            .Select(id => _state.Cards.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase)))
            .Where(candidate => candidate is not null)
            .Cast<CardRecord>()
            .ToList();
        if (cards.Count == 0)
        {
            return;
        }

        var catalog = (_state.Tags ?? [])
            .Where(tag => !string.IsNullOrWhiteSpace(tag.Id) && !string.IsNullOrWhiteSpace(tag.Title))
            .ToList();

        var addable = catalog
            .Where(tag => cards.Any(card =>
                card.Tags is null
                || !card.Tags.Contains(tag.Id, StringComparer.OrdinalIgnoreCase)))
            .ToList();
        if (addable.Count > 0)
        {
            var addMenu = new MenuItem { Header = "Add Tag" };
            foreach (var tag in addable)
            {
                var tagItem = tag;
                var item = CreateColoredTagMenuItem(tagItem);
                item.Click += (_, _) => AdjustSelectedCardTagsRequested?.Invoke(
                    this,
                    new SelectedCardsTagAdjustRequest(cardIds, AddTagId: tagItem.Id, RemoveTagId: null));
                addMenu.Items.Add(item);
            }

            menu.Items.Add(addMenu);
        }

        var removableIds = cards
            .SelectMany(card => card.Tags ?? [])
            .Where(tagId => !string.IsNullOrWhiteSpace(tagId))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var removable = catalog
            .Where(tag => removableIds.Contains(tag.Id))
            .ToList();
        if (removable.Count > 0)
        {
            var removeMenu = new MenuItem { Header = "Remove Tag" };
            foreach (var tag in removable)
            {
                var tagItem = tag;
                var item = CreateColoredTagMenuItem(tagItem);
                item.Click += (_, _) => AdjustSelectedCardTagsRequested?.Invoke(
                    this,
                    new SelectedCardsTagAdjustRequest(cardIds, AddTagId: null, RemoveTagId: tagItem.Id));
                removeMenu.Items.Add(item);
            }

            menu.Items.Add(removeMenu);
        }
    }

    private Button CreateIconButton(string path, string tooltip, double size, IBrush? foreground = null)
    {
        var icon = new PathIcon
        {
            Data = Geometry.Parse(path),
            Width = 16,
            Height = 16,
            Foreground = foreground ?? PrimaryBrush(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var button = new Button
        {
            Width = size,
            MinWidth = size,
            Height = size,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Content = icon
        };
        ToolTip.SetTip(button, tooltip);
        return button;
    }

    internal static IReadOnlyList<CardRecord> SortStageCards(IEnumerable<CardRecord> cards)
    {
        return cards
            .OrderBy(card => card.Index)
            .ThenBy(card => card.Title)
            .ToList();
    }

    /// <summary>
    /// Archived column: newest archive first. Cards without <see cref="CardRecord.ArchivedAtUtc"/>
    /// (legacy) sort after dated ones, then by index/title.
    /// </summary>
    internal static IReadOnlyList<CardRecord> SortArchivedCards(IEnumerable<CardRecord> cards)
    {
        return cards
            .OrderByDescending(card => card.ArchivedAtUtc ?? DateTimeOffset.MinValue)
            .ThenByDescending(card => card.Index)
            .ThenBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    internal static string DisplayCardTitle(CardRecord card)
    {
        return string.IsNullOrWhiteSpace(card.Title) ? card.Id : card.Title;
    }

    private Control CreateCardSummaryControl(string? summary, bool expanded = false)
    {
        var maxLength = expanded
            ? int.MaxValue / 4
            : DodaluBoardRules.NormalizeSummaryDisplayLength(
                _state?.SummaryDisplayLength ?? DodaluState.DefaultSummaryDisplayLength);
        return CardSummaryMarkdown.Create(
            summary,
            maxLength,
            CardSummaryFontSize,
            MutedBrush(),
            inkClass: "dodalu-card-muted",
            unlimited: expanded);
    }

    internal static string? TruncateSummary(string? summary, int? maxDisplayLength = null)
    {
        if (string.IsNullOrWhiteSpace(summary))
        {
            return null;
        }

        var max = DodaluBoardRules.NormalizeSummaryDisplayLength(
            maxDisplayLength ?? DodaluState.DefaultSummaryDisplayLength);
        var plain = CardSummaryMarkdown.TruncatePlain(summary, max);
        return string.IsNullOrWhiteSpace(plain) ? null : plain;
    }

    private bool IsDark
    {
        get
        {
            var variant = ActualThemeVariant;
            if (variant == ThemeVariant.Default)
            {
                variant = Application.Current?.ActualThemeVariant ?? variant;
            }

            return variant == ThemeVariant.Dark;
        }
    }

    private IBrush PrimaryBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#f7f9fc" : "#18202b"));

    private IBrush SurfaceBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#1c2128" : "#ffffff"));

    private IBrush BucketSurfaceBrush() =>
        BoardColorPalette.BrushOrFallback(
            EffectiveBucketCardColor(),
            EffectiveCardBackgroundColor());

    private IBrush SubtleSurfaceBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#151a20" : "#f8fafc"));

    private IBrush DividerBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#343d4a" : "#d8dee8"));

    private IBrush MutedBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#a8b1bf" : "#667085"));

    private string ColumnInkFallback => IsDark ? "#202732" : "#eef2f6";

    private string BoardInkFallback =>
        IsDark ? BoardAppearance.DefaultBackgroundColorDark : BoardAppearance.DefaultBackgroundColorLight;

    private Color ResolveBoardFaceColor()
    {
        var appearance = EffectiveAppearance;
        if (!string.IsNullOrWhiteSpace(appearance.BackgroundColor)
            && Color.TryParse(appearance.BackgroundColor.Trim(), out var board))
        {
            return Color.FromRgb(board.R, board.G, board.B);
        }

        return Color.Parse(BoardInkFallback);
    }

    private Color ResolveColumnFaceColor(string? backgroundColor)
    {
        var columnFallback = Color.Parse(ColumnInkFallback);
        var column = columnFallback;
        if (!string.IsNullOrWhiteSpace(backgroundColor)
            && Color.TryParse(backgroundColor.Trim(), out var parsed))
        {
            column = Color.FromRgb(parsed.R, parsed.G, parsed.B);
        }

        return BoardColorPalette.BlendOver(column, ResolveBoardFaceColor(), EffectiveColumnOpacity);
    }

    private IBrush ColumnInk(string? backgroundColor) =>
        BoardColorPalette.ContrastingInk(ResolveColumnFaceColor(backgroundColor));

    private IBrush ColumnMutedInk(string? backgroundColor) =>
        BoardColorPalette.ContrastingMutedInk(ResolveColumnFaceColor(backgroundColor));

    private const double CardSummaryFontSize = 13;
    private const double CardTagChipHeight = 18;
    private const double CardDocumentIconHoverSize = 26;
    private const double CardDocumentIconRestGlyph = 12;
    private const double CardDocumentIconHoverGlyph = 16;

    private const string EditIconPath =
        "M3 17.25 V21 H6.75 L17.81 9.94 L14.06 6.19 L3 17.25 Z M20.71 7.04 C21.1 6.65 21.1 6.02 20.71 5.63 L18.37 3.29 C17.98 2.9 17.35 2.9 16.96 3.29 L15.13 5.12 L18.88 8.87 L20.71 7.04 Z";

    private const string DocumentIconPath =
        "M14 2 H6 C4.9 2 4 2.9 4 4 V20 C4 21.1 4.9 22 6 22 H18 C19.1 22 20 21.1 20 20 V8 L14 2 Z M18 20 H6 V4 H13 V9 H18 V20 Z";

    private const string CloseIconPath =
        "M19 6.41 L17.59 5 L12 10.59 L6.41 5 L5 6.41 L10.59 12 L5 17.59 L6.41 19 L12 13.41 L17.59 19 L19 17.59 L13.41 12 Z";

    private const string PlusIconPath =
        "M19 13 H13 V19 H11 V13 H5 V11 H11 V5 H13 V11 H19 V13 Z";

    private const string MoveAllIconPath =
        "M14 6 V4 H4 C2.9 4 2 4.9 2 6 V18 C2 19.1 2.9 20 4 20 H14 V18 H4 V6 H14 Z M20 12 L15 7 V10 H9 V14 H15 V17 Z";

    private const string DeleteAllIconPath =
        "M6 19 C6 20.1 6.9 21 8 21 H16 C17.1 21 18 20.1 18 19 V7 H6 V19 Z M19 4 H15.5 L14.5 3 H9.5 L8.5 4 H5 V6 H19 V4 Z";

    private const string TagIconPath =
        "M21.41 11.58 L12.41 2.58 C12.05 2.22 11.55 2 11 2 H4 C2.9 2 2 2.9 2 4 V11 C2 11.55 2.22 12.05 2.59 12.42 L11.58 21.41 C11.95 21.78 12.45 22 13 22 C13.55 22 14.05 21.78 14.41 21.41 L21.41 14.41 C21.78 14.05 22 13.55 22 13 C22 12.45 21.78 11.95 21.41 11.58 Z M5.5 7 C4.67 7 4 6.33 4 5.5 C4 4.67 4.67 4 5.5 4 C6.33 4 7 4.67 7 5.5 C7 6.33 6.33 7 5.5 7 Z";

    /// <summary>Card face with three text lines (24×24 viewBox).</summary>
    private const string CardCountIconPath =
        "M18 3 H6 C4.9 3 4 3.9 4 5 V19 C4 20.1 4.9 21 6 21 H18 C19.1 21 20 20.1 20 19 V5 C20 3.9 19.1 3 18 3 Z M16 8 H8 V10 H16 V8 Z M16 12 H8 V14 H16 V12 Z M14 16 H8 V18 H14 V16 Z";

    private const string PaperclipIconPath =
        "M16.5 6 V17.5 C16.5 19.71 14.71 21.5 12.5 21.5 S8.5 19.71 8.5 17.5 V5 C8.5 3.62 9.62 2.5 11 2.5 S13.5 3.62 13.5 5 V15.5 C13.5 16.05 13.05 16.5 12.5 16.5 S11.5 16.05 11.5 15.5 V6 H10 V15.5 C10 16.88 11.12 18 12.5 18 S15 16.88 15 15.5 V5 C15 2.79 13.21 1 11 1 S7 2.79 7 5 V17.5 C7 20.54 9.46 23 12.5 23 S18 20.54 18 17.5 V6 H16.5 Z";

    private const string GearIconPath =
        "M19.43 12.98 C19.47 12.66 19.5 12.34 19.5 12 C19.5 11.66 19.47 11.33 19.42 11.02 L21.54 9.37 L19.54 5.91 L17.04 6.92 C16.52 6.52 15.97 6.2 15.34 5.95 L14.96 3.29 L10.96 3.29 L10.58 5.95 C9.96 6.2 9.39 6.53 8.89 6.92 L6.38 5.91 L4.38 9.37 L6.5 11.02 C6.45 11.34 6.42 11.67 6.42 12 C6.42 12.33 6.45 12.66 6.5 12.98 L4.38 14.63 L6.38 18.09 L8.89 17.08 C9.4 17.48 9.96 17.8 10.58 18.05 L10.96 20.71 L14.96 20.71 L15.34 18.05 C15.96 17.8 16.53 17.47 17.04 17.08 L19.54 18.09 L21.54 14.63 Z M12.96 15.5 C11.03 15.5 9.46 13.93 9.46 12 C9.46 10.07 11.03 8.5 12.96 8.5 C14.89 8.5 16.46 10.07 16.46 12 C16.46 13.93 14.89 15.5 12.96 15.5 Z";

    private const string ChevronLeftIconPath =
        "M15.41 7.41 L14 6 L8 12 L14 18 L15.41 16.59 L10.83 12 Z";

    private const string ChevronUpIconPath =
        "M7.41 15.41 L12 10.83 L16.59 15.41 L18 14 L12 8 L6 14 Z";

    private const string ChevronDownIconPath =
        "M7.41 8.59 L12 13.17 L16.59 8.59 L18 10 L12 16 L6 10 Z";

    private const string ChevronRightIconPath =
        "M10 6 L8.59 7.41 L13.17 12 L8.59 16.59 L10 18 L16 12 Z";

    private const string GripBarIconPath =
        "M2 2 H22 V4 H2 Z M2 7 H22 V9 H2 Z M2 12 H22 V14 H2 Z";
}

public sealed class StageTagFilter
{
    public HashSet<string> SelectedTagIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool IncludeUntagged { get; set; }
}

public sealed record CardStageMoveRequest(
    CardRecord Card,
    string TargetStage,
    string? BeforeCardId = null,
    bool InsertAtPosition = false,
    IReadOnlyList<string>? OrderedCardIds = null,
    string? TargetBucketId = null);

public sealed record MoveVisibleCardsRequest(
    string SourceStageId,
    string TargetStageId,
    IReadOnlyList<string> CardIds);

public sealed record DeleteVisibleCardsRequest(
    string StageId,
    string? StageTitle,
    IReadOnlyList<string> CardIds,
    Control? Launcher);

public sealed record CardClipboardRequest(IReadOnlyList<string> CardIds, Control? Launcher);

public sealed record CardClipboardPasteRequest(
    CardParent Parent,
    string? BeforeCardId,
    Control? Launcher);

public sealed record CardClipboardCopyToRequest(
    IReadOnlyList<string> CardIds,
    string? DestinationProjectRoot,
    string? TargetStageId,
    Control? Launcher,
    bool OpenOtherBoardsPicker = false);

public sealed record CardClipboardDropRequest(
    CardClipboardPayload Payload,
    CardParent Parent,
    string? BeforeCardId,
    Control? Launcher);

public sealed class OtherBoardsCopyToMenuEventArgs(
    MenuItem menu,
    IReadOnlyList<string> cardIds,
    Control? launcher) : EventArgs
{
    public MenuItem Menu { get; } = menu;
    public IReadOnlyList<string> CardIds { get; } = cardIds;
    public Control? Launcher { get; } = launcher;
}

public sealed record StageTitleChangedRequest(string StageId, string Title);

public sealed record StageWidthChangedRequest(string StageId, int Width);

public sealed record ColumnEditLaunchRequest(StageDefinition Stage, Control? Launcher);

public sealed record CreateCardLaunchRequest(string StageId, Control? Launcher);

public sealed record CreateCardInBucketLaunchRequest(string BucketId, Control? Launcher);

public sealed record PutCardsInBucketLaunchRequest(IReadOnlyList<string> CardIds, Control? Launcher);

public sealed record CardEditLaunchRequest(CardRecord Card, Control? Launcher);

public sealed record AddWorkLaunchRequest(CardRecord Card, Control? Launcher);

public sealed record SelectedCardsTagAdjustRequest(
    IReadOnlyList<string> CardIds,
    string? AddTagId,
    string? RemoveTagId);

public sealed record CardFilesDropRequest(string CardId, IReadOnlyList<string> AbsolutePaths);
