using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Soft-modal popups sized to content and clamped inside the owner window.
/// Placement opens toward the window center from the launcher (e.g. bottom-left
/// → above and right). Nested popups form a stack: a press on a parent popup
/// dismisses every open child above it and leaves that parent open; a press
/// outside the whole stack dismisses soft-modals from the top down. Sticky
/// popups never light-dismiss when sticky.
/// </summary>
public static class LightDismissPopupHelper
{
    public const double EdgeMargin = 50;
    private const double LauncherGap = 8;

    private static readonly object Gate = new();
    private static readonly List<ManagedPopup> Stack = [];
    private static readonly Dictionary<Window, WindowWatch> WindowWatches = [];
    private static bool _dismissing;
    private static KeyEventArgs? _escapeDismissEvent;

    public static Popup ShowNear(
        Window owner,
        Control launcher,
        Control content,
        double minWidth = 240,
        double minHeight = 80,
        Action? onClosed = null,
        bool isLightDismissEnabled = true)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentNullException.ThrowIfNull(content);

        var plan = MeasureAndPlace(owner, launcher, content, minWidth, minHeight);
        var host = BuildSizedPopupHost(content, plan);

        var runtime = new SoftModalRuntime
        {
            Plan = plan,
            Host = host,
            Content = content,
            MinWidth = minWidth,
            MinHeight = minHeight,
            IsCentered = false,
            Launcher = launcher
        };

        // Anchor to the launcher (not the window). Absolute window offsets + FlipY
        // flipped against the full window rect and could not recover above a
        // bottom-edge button — Avalonia would keep the clipped "below" position.
        // Do not use ResizeY: it shrinks the host without scrollbars and clips content.
        var popup = new Popup
        {
            Child = host,
            PlacementTarget = launcher,
            Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = placement => ApplyLauncherPlacement(placement, runtime.Plan),
            HorizontalOffset = 0,
            VerticalOffset = 0,
            // Avalonia light-dismiss cannot see presses on sibling overlay popups.
            // Soft-modal dismiss is handled by the stack watcher below.
            IsLightDismissEnabled = false,
            PlacementConstraintAdjustment =
                PopupPositionerConstraintAdjustment.FlipX
                | PopupPositionerConstraintAdjustment.FlipY
                | PopupPositionerConstraintAdjustment.SlideX
                | PopupPositionerConstraintAdjustment.SlideY,
            WindowManagerAddShadowHint = false,
            ShouldUseOverlayLayer = true,
            Topmost = false
        };
        runtime.Popup = popup;

        Register(popup, owner, sticky: !isLightDismissEnabled, onClosed, runtime);
        ScheduleSizeCorrection(runtime);
        return popup;
    }

    /// <summary>
    /// Opens a soft-modal popup. Completes with <paramref name="resolveDismissResult"/> when
    /// closed by outside click / Escape (unless <see cref="LightDismissPopupSession{T}.Complete"/>
    /// already settled an explicit result).
    /// </summary>
    public static LightDismissPopupSession<T> ShowNearAsync<T>(
        Window owner,
        Control? launcher,
        Control content,
        Func<T> resolveDismissResult,
        double minWidth = 240,
        double minHeight = 80)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resolveDismissResult);

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var settled = false;
        var explicitComplete = false;
        var pending = default(T);
        Popup? popup = null;

        void Complete(T result)
        {
            if (settled)
            {
                return;
            }

            settled = true;
            explicitComplete = true;
            pending = result;
            popup?.Close();
        }

        void OnClosed()
        {
            if (!explicitComplete)
            {
                pending = resolveDismissResult();
            }

            tcs.TrySetResult(pending!);
        }

        popup = launcher is null || !launcher.IsAttachedToVisualTree()
            ? ShowCentered(owner, content, minWidth, minHeight, onClosed: OnClosed)
            : ShowNear(owner, launcher, content, minWidth, minHeight, onClosed: OnClosed);

        return new LightDismissPopupSession<T>(popup, tcs.Task, Complete);
    }

    /// <summary>
    /// Opens a soft-modal popup and completes with <paramref name="dismissResult"/> on outside
    /// click / Escape / close. Call the returned <c>Complete</c> action to finish with an
    /// explicit result.
    /// </summary>
    public static LightDismissPopupSession<T> ShowNearAsync<T>(
        Window owner,
        Control? launcher,
        Control content,
        T dismissResult,
        double minWidth = 240,
        double minHeight = 80)
    {
        return ShowNearAsync(
            owner,
            launcher,
            content,
            resolveDismissResult: () => dismissResult,
            minWidth,
            minHeight);
    }

    /// <summary>
    /// Point the live card/bucket/stage editor at the window so a board rebuild can
    /// destroy the previous launcher without closing the popup.
    /// </summary>
    public static void ReleaseLiveEditorLauncher(Window owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var managed = FindLiveEditor(owner);
        if (managed?.Popup is not { IsOpen: true } popup)
        {
            return;
        }

        managed.Runtime.Launcher = owner;
        popup.PlacementTarget = owner;
    }

    /// <summary>
    /// Re-anchor the live card/bucket editor to a control created after a board refresh.
    /// </summary>
    public static void ReanchorLiveEditor(Window owner, Control? launcher)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var managed = FindLiveEditor(owner);
        if (managed?.Popup is not { IsOpen: true } popup
            || launcher is null
            || !launcher.IsAttachedToVisualTree())
        {
            return;
        }

        managed.Runtime.IsCentered = false;
        managed.Runtime.Launcher = launcher;
        popup.PlacementTarget = launcher;
        popup.Placement = PlacementMode.Custom;
        RepositionManagedPopup(managed);
        RefreshOverlayWatches(owner);
    }

    private static ManagedPopup? FindLiveEditor(Window owner)
    {
        lock (Gate)
        {
            return Stack.LastOrDefault(entry =>
                ReferenceEquals(entry.Owner, owner)
                && entry.Popup.IsOpen
                && IsLiveCardEditor(entry.Content));
        }
    }

    private static bool IsLiveCardEditor(Control content) =>
        content is CardEditDialog or BucketCreateDialog or ColumnEditDialog;

    public static Popup ShowCentered(
        Window owner,
        Control content,
        double minWidth = 240,
        double minHeight = 80,
        Action? onClosed = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(content);

        var windowW = ResolveWindowWidth(owner, minWidth);
        var windowH = ResolveWindowHeight(owner, minHeight);
        var zoom = UiZoomLevels.Normalize(UiZoomLevels.Active);
        var (maxWidth, maxHeight) = LogicalPopupBudget(windowW, windowH, minWidth, minHeight, zoom);
        var plan = MeasurePopupSize(
            content,
            maxWidth,
            maxHeight,
            minWidth,
            minHeight,
            openRight: true,
            openDown: true,
            zoom);
        var host = BuildSizedPopupHost(content, plan);

        var visualW = plan.Width * plan.Zoom;
        var visualH = plan.Height * plan.Zoom;
        var x = Math.Max(EdgeMargin, (windowW - visualW) / 2);
        var y = Math.Max(EdgeMargin, (windowH - visualH) / 2);
        x = Math.Clamp(x, EdgeMargin, Math.Max(EdgeMargin, windowW - EdgeMargin - visualW));
        y = Math.Clamp(y, EdgeMargin, Math.Max(EdgeMargin, windowH - EdgeMargin - visualH));

        var runtime = new SoftModalRuntime
        {
            Plan = plan,
            Host = host,
            Content = content,
            MinWidth = minWidth,
            MinHeight = minHeight,
            IsCentered = true,
            Launcher = null,
            CenterX = x,
            CenterY = y
        };

        var popup = new Popup
        {
            Child = host,
            PlacementTarget = owner,
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = PopupAnchor.TopLeft,
            PlacementGravity = PopupGravity.BottomRight,
            HorizontalOffset = x,
            VerticalOffset = y,
            IsLightDismissEnabled = false,
            PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.None,
            WindowManagerAddShadowHint = false,
            ShouldUseOverlayLayer = true,
            Topmost = false
        };
        runtime.Popup = popup;

        Register(popup, owner, sticky: false, onClosed, runtime);
        ScheduleSizeCorrection(runtime);
        return popup;
    }

    /// <summary>
    /// Thin brand-yellow stroke around popup chrome. Clears any existing root
    /// border stroke so theme code cannot leave a second gray ring underneath.
    /// </summary>
    private static Control ApplyPopupChrome(Control content)
    {
        var radius = new CornerRadius(10);
        foreach (var border in EnumerateChromeBorders(content))
        {
            radius = border.CornerRadius;
            border.BorderThickness = new Thickness(0);
        }

        return new Border
        {
            BorderBrush = DodaluBrand.AccentYellowBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = radius,
            Background = Brushes.Transparent,
            ClipToBounds = false,
            Child = content
        };
    }

    private static IEnumerable<Border> EnumerateChromeBorders(Control content)
    {
        if (content is Border self)
        {
            yield return self;
            yield break;
        }

        if (content.FindControl<Border>("DialogRoot") is { } dialogRoot)
        {
            yield return dialogRoot;
        }

        if (content.FindControl<Border>("RootBorder") is { } rootBorder)
        {
            yield return rootBorder;
        }
    }

    private static void Register(
        Popup popup,
        Window owner,
        bool sticky,
        Action? onClosed,
        SoftModalRuntime runtime)
    {
        var managed = new ManagedPopup
        {
            Popup = popup,
            Content = runtime.Content,
            Owner = owner,
            IsSticky = sticky,
            OnClosed = onClosed,
            OpenedAtTick = Environment.TickCount64,
            Runtime = runtime
        };

        popup.Closed += (_, _) =>
        {
            Unregister(managed);
            if (popup.GetLogicalParent() is not null)
            {
                ((ISetLogicalParent)popup).SetParent(null);
            }

            RestoreLauncherFocus(managed);
            managed.OnClosed?.Invoke();
        };

        lock (Gate)
        {
            Stack.Add(managed);
        }

        ((ISetLogicalParent)popup).SetParent(owner);
        popup.Open();
        EnsureWindowWatch(owner);
        RefreshOverlayWatches(owner);
        // Overlay hosts finish attaching after Open; refresh so nested dismiss sees them.
        Dispatcher.UIThread.Post(
            () =>
            {
                RefreshOverlayWatches(owner);
                KeyboardFocusNavigation.TryFocusInto(runtime.Content);
            },
            DispatcherPriority.Loaded);
    }

    private static void Unregister(ManagedPopup managed)
    {
        lock (Gate)
        {
            Stack.RemoveAll(entry => ReferenceEquals(entry, managed));
        }

        RefreshOverlayWatches(managed.Owner);
        CleanupWindowWatchIfIdle(managed.Owner);
    }

    /// <summary>
    /// Updates sticky for an open soft-modal. Sticky parents absorb outside-dismiss
    /// walks after children close, so nested editors can leave the host open.
    /// </summary>
    internal static void SetSticky(Popup popup, bool sticky)
    {
        ArgumentNullException.ThrowIfNull(popup);
        lock (Gate)
        {
            var entry = Stack.FirstOrDefault(item => ReferenceEquals(item.Popup, popup));
            if (entry is not null)
            {
                entry.IsSticky = sticky;
            }
        }
    }

    private static void EnsureWindowWatch(Window owner)
    {
        lock (Gate)
        {
            if (WindowWatches.ContainsKey(owner))
            {
                return;
            }

            var watch = new WindowWatch(owner);
            WindowWatches[owner] = watch;
            // Tunnel only: bubble/CLR would re-run after a child opened a nested
            // popup on the same PointerPressed (e.g. Tags "+ Add") and dismiss it.
            owner.AddHandler(
                InputElement.PointerPressedEvent,
                watch.OnPointerPressed,
                RoutingStrategies.Tunnel,
                handledEventsToo: true);
            owner.AddHandler(
                InputElement.KeyDownEvent,
                watch.OnKeyDown,
                RoutingStrategies.Tunnel,
                handledEventsToo: true);
            owner.Resized += watch.OnResized;
        }
    }

    private static void CleanupWindowWatchIfIdle(Window owner)
    {
        lock (Gate)
        {
            if (Stack.Any(entry => ReferenceEquals(entry.Owner, owner)))
            {
                return;
            }

            if (!WindowWatches.Remove(owner, out var watch))
            {
                return;
            }

            owner.RemoveHandler(InputElement.PointerPressedEvent, watch.OnPointerPressed);
            owner.RemoveHandler(InputElement.KeyDownEvent, watch.OnKeyDown);
            owner.Resized -= watch.OnResized;
            watch.DetachOverlayTargets();
        }
    }

    private static void RepositionOpenPopups(Window owner)
    {
        List<ManagedPopup> live;
        lock (Gate)
        {
            live = Stack
                .Where(entry => ReferenceEquals(entry.Owner, owner) && entry.Popup.IsOpen)
                .ToList();
        }

        foreach (var entry in live)
        {
            try
            {
                RepositionManagedPopup(entry);
            }
            catch
            {
                // Best-effort: a detached launcher during resize should not kill the stack.
            }
        }
    }

    private static void RepositionManagedPopup(ManagedPopup managed)
    {
        var runtime = managed.Runtime;
        var popup = managed.Popup;
        if (!popup.IsOpen || runtime.Popup is null)
        {
            return;
        }

        if (runtime.IsCentered || runtime.Launcher is null || !runtime.Launcher.IsAttachedToVisualTree())
        {
            RepositionCenteredPopup(managed.Owner, runtime);
            return;
        }

        var newPlan = MeasureAndPlace(
            managed.Owner,
            runtime.Launcher,
            runtime.Content,
            runtime.MinWidth,
            runtime.MinHeight);
        runtime.Plan = newPlan;
        ApplyPlanToHost(runtime);
        // Nudge offsets so Avalonia re-runs CustomPopupPlacementCallback with the new plan.
        popup.HorizontalOffset = 0.001;
        popup.HorizontalOffset = 0;
        popup.InvalidateArrange();
    }

    private static void RepositionCenteredPopup(Window owner, SoftModalRuntime runtime)
    {
        var windowW = ResolveWindowWidth(owner, runtime.MinWidth);
        var windowH = ResolveWindowHeight(owner, runtime.MinHeight);
        var zoom = UiZoomLevels.Normalize(UiZoomLevels.Active);
        var (maxWidth, maxHeight) = LogicalPopupBudget(
            windowW,
            windowH,
            runtime.MinWidth,
            runtime.MinHeight,
            zoom);
        var plan = MeasurePopupSize(
            runtime.Content,
            maxWidth,
            maxHeight,
            runtime.MinWidth,
            runtime.MinHeight,
            openRight: true,
            openDown: true,
            zoom);
        runtime.Plan = plan;
        ApplyPlanToHost(runtime);

        var visualW = plan.Width * plan.Zoom;
        var visualH = plan.Height * plan.Zoom;
        var x = Math.Max(EdgeMargin, (windowW - visualW) / 2);
        var y = Math.Max(EdgeMargin, (windowH - visualH) / 2);
        x = Math.Clamp(x, EdgeMargin, Math.Max(EdgeMargin, windowW - EdgeMargin - visualW));
        y = Math.Clamp(y, EdgeMargin, Math.Max(EdgeMargin, windowH - EdgeMargin - visualH));
        runtime.CenterX = x;
        runtime.CenterY = y;
        if (runtime.Popup is { } popup)
        {
            popup.HorizontalOffset = x;
            popup.VerticalOffset = y;
        }
    }

    private static void ApplyPlanToHost(SoftModalRuntime runtime)
    {
        var plan = runtime.Plan;
        var content = runtime.Content;
        var host = runtime.Host;
        content.Width = plan.Width;
        content.MaxWidth = plan.Width;
        content.ClearValue(Layoutable.HeightProperty);

        var chrome = ResolveChromeBorder(host);
        if (plan.NeedsScroll)
        {
            content.ClearValue(Layoutable.MinHeightProperty);
            content.ClearValue(Layoutable.MaxHeightProperty);
            if (chrome?.Child is ScrollViewer scroll)
            {
                scroll.Width = plan.Width;
                scroll.MaxWidth = plan.Width;
                scroll.Height = plan.MaxHeight;
                scroll.MaxHeight = plan.MaxHeight;
            }
            else if (chrome is not null)
            {
                chrome.Child = null;
                chrome.Child = new ScrollViewer
                {
                    Content = content,
                    Width = plan.Width,
                    MaxWidth = plan.Width,
                    Height = plan.MaxHeight,
                    MaxHeight = plan.MaxHeight,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    BringIntoViewOnFocusChange = true
                };
            }
        }
        else
        {
            content.MaxHeight = plan.MaxHeight;
            if (chrome?.Child is ScrollViewer scrollHost)
            {
                scrollHost.Content = null;
                chrome.Child = content;
                content.Width = plan.Width;
                content.MaxWidth = plan.Width;
            }
        }

        if (host is LayoutTransformControl zoomHost
            && zoomHost.LayoutTransform is ScaleTransform scale)
        {
            scale.ScaleX = plan.Zoom;
            scale.ScaleY = plan.Zoom;
        }

        chrome?.InvalidateMeasure();
        host.InvalidateMeasure();
    }

    private static void RefreshOverlayWatches(Window owner)
    {
        WindowWatch? watch;
        List<ManagedPopup> live;
        lock (Gate)
        {
            if (!WindowWatches.TryGetValue(owner, out watch))
            {
                return;
            }

            live = Stack.Where(entry => ReferenceEquals(entry.Owner, owner) && entry.Popup.IsOpen).ToList();
        }

        watch.DetachOverlayTargets();

        foreach (var entry in live)
        {
            watch.AttachOverlayTarget(entry.Content);
            WireComboBoxDropdownGuards(entry.Content);
            for (var visual = entry.Content.GetVisualParent();
                 visual is not null;
                 visual = visual.GetVisualParent())
            {
                if (visual is Window)
                {
                    break;
                }

                if (visual is InputElement element)
                {
                    watch.AttachOverlayTarget(element);
                }
            }
        }
    }

    private static void WireComboBoxDropdownGuards(Visual root)
    {
        foreach (var combo in EnumerateVisualDescendants(root).OfType<ComboBox>())
        {
            combo.DropDownClosed -= OnHostedComboBoxDropDownClosed;
            combo.DropDownClosed += OnHostedComboBoxDropDownClosed;
        }
    }

    private static void OnHostedComboBoxDropDownClosed(object? sender, EventArgs e)
    {
        // Selection PointerPressed can outlive IsDropDownOpen; absorb trailing hits.
        _suppressOutsideDismissUntilTick = Environment.TickCount64 + 300;
    }

    private static long _suppressOutsideDismissUntilTick;

    /// <summary>
    /// From the top of the stack, close soft-modals that do not contain
    /// <paramref name="source"/>. Stops when a popup containing the press is reached
    /// (that parent stays open) or a sticky popup absorbs the walk. Does not mark the
    /// pointer event handled — the same click should still reach controls under the
    /// dismissed popup (buttons, cards, etc.).
    /// </summary>
    private static void DismissSoftModalsOutside(Visual? source)
    {
        if (source is null || _dismissing)
        {
            return;
        }

        List<ManagedPopup> snapshot;
        lock (Gate)
        {
            snapshot = Stack.Where(entry => entry.Popup.IsOpen).ToList();
        }

        if (snapshot.Count == 0)
        {
            return;
        }

        // ComboBox dropdowns live in a sibling OverlayLayer host under the same Window
        // TopLevel as the soft-modal — TopLevel checks cannot tell them apart. While a
        // hosted ComboBox dropdown is open (or just closed on this pick), do not dismiss.
        if (Environment.TickCount64 < _suppressOutsideDismissUntilTick
            || IsPressOnHostedComboBoxDropdown(source, snapshot)
            || AnyHostedComboBoxDropdownOpen(snapshot))
        {
            return;
        }

        _dismissing = true;
        try
        {
            for (var i = snapshot.Count - 1; i >= 0; i--)
            {
                var entry = snapshot[i];
                if (!entry.Popup.IsOpen)
                {
                    continue;
                }

                if (IsPressOnManagedPopup(entry, source))
                {
                    // Press is on this popup (a parent in the hierarchy) — keep it,
                    // and do not dismiss soft-modals beneath it.
                    return;
                }

                // Press on a Button/ToggleButton launcher: leave open so Click can
                // toggle-close (gear / Agents / sort). Non-button launchers (column
                // surface, card face) dismiss — Edit Stage from the context menu
                // anchors to the column, and a second click on the column must close.
                if (IsPressOnPlacementTarget(entry.Popup, source)
                    && IsClickToggleLauncher(entry.Runtime.Launcher ?? entry.Popup.PlacementTarget as Control))
                {
                    return;
                }

                if (entry.IsSticky)
                {
                    // Sticky absorbs further stack walking without closing.
                    return;
                }

                // Ignore popups opened during this gesture (nested open on PointerPressed).
                if (Environment.TickCount64 - entry.OpenedAtTick < 50)
                {
                    return;
                }

                entry.Popup.Close();
            }
        }
        finally
        {
            _dismissing = false;
        }
    }

    private static bool AnyHostedComboBoxDropdownOpen(IReadOnlyList<ManagedPopup> openSoftModals)
    {
        foreach (var entry in openSoftModals)
        {
            foreach (var combo in EnumerateVisualDescendants(entry.Content).OfType<ComboBox>())
            {
                if (combo.IsDropDownOpen)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// ComboBox items are ListBoxItems hosted outside soft-modal content. A press on
    /// such an item is a dropdown pick, not an outside dismiss.
    /// </summary>
    private static bool IsPressOnHostedComboBoxDropdown(Visual source, IReadOnlyList<ManagedPopup> openSoftModals)
    {
        var listItem = source as ListBoxItem ?? FindControlAncestor(source)?.FindAncestorOfType<ListBoxItem>();
        if (listItem is null)
        {
            return false;
        }

        foreach (var entry in openSoftModals)
        {
            if (IsVisualUnder(entry.Content, listItem))
            {
                // Real ListBox inside the soft-modal content — not a ComboBox overlay.
                return false;
            }
        }

        // Absorb the rest of this gesture: Avalonia may close the dropdown before a
        // follow-up hit-test, which would otherwise look like an outside click.
        _suppressOutsideDismissUntilTick = Environment.TickCount64 + 300;
        return true;
    }

    private static IEnumerable<Visual> EnumerateVisualDescendants(Visual root)
    {
        yield return root;
        foreach (var child in root.GetVisualChildren())
        {
            foreach (var descendant in EnumerateVisualDescendants(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>
    /// Esc closes the topmost open soft-modal, including sticky ones. ComboBox
    /// dropdowns keep Esc so the list closes before the popup. Returns whether a
    /// popup was dismissed.
    /// </summary>
    internal static bool TryDismissTopSoftModal()
    {
        if (_dismissing)
        {
            return false;
        }

        List<ManagedPopup> open;
        lock (Gate)
        {
            open = Stack.Where(entry => entry.Popup.IsOpen).ToList();
        }

        if (open.Count == 0 || AnyHostedComboBoxDropdownOpen(open))
        {
            return false;
        }

        var top = open[^1];
        _dismissing = true;
        try
        {
            top.Popup.Close();
            return true;
        }
        finally
        {
            _dismissing = false;
        }
    }

    private static void HandleEscapeKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || ReferenceEquals(_escapeDismissEvent, e))
        {
            return;
        }

        if (!TryDismissTopSoftModal())
        {
            return;
        }

        // Overlay hosts and the owner window can both see the same key; dismiss once.
        _escapeDismissEvent = e;
        e.Handled = true;
    }

    internal static bool IsInsideOpenSoftModal(Visual? source) =>
        FindContainingContent(source) is not null;

    internal static Control? FindContainingContent(Visual? source)
    {
        if (source is null)
        {
            return null;
        }

        List<ManagedPopup> open;
        lock (Gate)
        {
            open = Stack.Where(entry => entry.Popup.IsOpen).ToList();
        }

        for (var i = open.Count - 1; i >= 0; i--)
        {
            if (IsVisualUnder(open[i].Content, source))
            {
                return open[i].Content;
            }
        }

        return null;
    }

    private static void RestoreLauncherFocus(ManagedPopup managed)
    {
        var launcher = managed.Runtime.Launcher;
        if (launcher is null
            || !launcher.IsAttachedToVisualTree()
            || !launcher.IsEffectivelyVisible
            || !launcher.IsEnabled)
        {
            return;
        }

        var focused = managed.Owner.FocusManager?.GetFocusedElement() as Visual;
        var stillInPopup = focused is not null && IsVisualUnder(managed.Content, focused);
        var focusLost = focused is null || ReferenceEquals(focused, managed.Owner);
        if (!stillInPopup && !focusLost)
        {
            return;
        }

        launcher.Focus();
    }

    private static bool IsPressOnSoftModal(Visual softModalContent, Visual? source)
    {
        return source is not null && IsVisualUnder(softModalContent, source);
    }

    private static bool IsPressOnManagedPopup(ManagedPopup entry, Visual? source)
    {
        if (source is null)
        {
            return false;
        }

        // Content is the dialog; Host is the yellow chrome / scroll wrapper. Clicks on
        // either must count as "on this popup" so a nested soft-modal (e.g. Add Work)
        // can dismiss while leaving its parent card editor open.
        if (IsVisualUnder(entry.Content, source) || IsVisualUnder(entry.Runtime.Host, source))
        {
            return true;
        }

        return entry.Popup.Child is Visual child && IsVisualUnder(child, source);
    }

    private static bool IsPressOnPlacementTarget(Popup popup, Visual? source)
    {
        return popup.PlacementTarget is Visual target
            && source is not null
            && IsVisualUnder(target, source);
    }

    /// <summary>
    /// Launchers that use press-absorb + Click to toggle the same popup closed.
    /// Column/card surfaces used only as placement anchors are not toggle launchers.
    /// </summary>
    private static bool IsClickToggleLauncher(Control? launcher) =>
        launcher is Button or ToggleButton;

    private static Control? FindControlAncestor(Visual? node)
    {
        for (var current = node; current is not null; current = current.GetVisualParent())
        {
            if (current is Control control)
            {
                return control;
            }
        }

        return null;
    }

    private static bool IsVisualUnder(Visual ancestor, Visual? node)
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

    private static SoftModalPlacementPlan MeasureAndPlace(
        Window owner,
        Control launcher,
        Control content,
        double minWidth,
        double minHeight)
    {
        var windowW = ResolveWindowWidth(owner, minWidth);
        var windowH = ResolveWindowHeight(owner, minHeight);
        var zoom = UiZoomLevels.Normalize(UiZoomLevels.Active);
        // Logical budget: after LayoutTransform(zoom), visual size fits the window.
        var (maxWidth, maxHeight) = LogicalPopupBudget(windowW, windowH, minWidth, minHeight, zoom);

        var launcherBounds = ResolveLauncherBoundsInOwner(owner, launcher)
            ?? new Rect(windowW / 2, windowH / 2, 1, 1);
        var sides = DecidePlacementSides(
            windowW,
            windowH,
            launcherBounds,
            minWidth * zoom,
            minHeight * zoom);
        return MeasurePopupSize(
            content,
            maxWidth,
            maxHeight,
            minWidth,
            minHeight,
            sides.OpenRight,
            sides.OpenDown,
            zoom);
    }

    /// <summary>
    /// Max content size in unscaled DIPs so zoomed popups still fit the window.
    /// </summary>
    internal static (double MaxWidth, double MaxHeight) LogicalPopupBudget(
        double windowW,
        double windowH,
        double minWidth,
        double minHeight,
        double zoom)
    {
        zoom = UiZoomLevels.Normalize(zoom);
        var maxWidth = Math.Max(minWidth, (windowW - (EdgeMargin * 2)) / zoom);
        var maxHeight = Math.Max(minHeight, (windowH - (EdgeMargin * 2)) / zoom);
        return (maxWidth, maxHeight);
    }

    private static SoftModalPlacementPlan MeasurePopupSize(
        Control content,
        double maxWidth,
        double maxHeight,
        double minWidth,
        double minHeight,
        bool openRight,
        bool openDown,
        double zoom)
    {
        // Clear stale fixed sizes from a previous open so measure can grow.
        content.ClearValue(Layoutable.WidthProperty);
        content.ClearValue(Layoutable.HeightProperty);
        content.ClearValue(Layoutable.MaxHeightProperty);

        var measureWidth = content.MaxWidth > 0 && !double.IsInfinity(content.MaxWidth)
            ? Math.Min(content.MaxWidth, maxWidth)
            : double.PositiveInfinity;
        content.Measure(new Size(measureWidth, double.PositiveInfinity));
        var width = Math.Clamp(Math.Ceiling(content.DesiredSize.Width), minWidth, maxWidth);

        content.Width = width;
        content.MaxWidth = width;
        content.Measure(new Size(width, double.PositiveInfinity));
        var desiredHeight = Math.Max(minHeight, Math.Ceiling(content.DesiredSize.Height));
        var needsScroll = desiredHeight > maxHeight + 0.5;
        var height = needsScroll ? maxHeight : desiredHeight;

        return new SoftModalPlacementPlan(
            openRight,
            openDown,
            width,
            height,
            maxHeight,
            needsScroll,
            UiZoomLevels.Normalize(zoom));
    }

    /// <summary>
    /// Yellow chrome outside; ScrollViewer when content exceeds the logical budget;
    /// LayoutTransform matches shell UI zoom (overlay is outside the window zoom host).
    /// </summary>
    private static Control BuildSizedPopupHost(Control content, SoftModalPlacementPlan plan)
    {
        content.Width = plan.Width;
        content.MaxWidth = plan.Width;
        content.ClearValue(Layoutable.HeightProperty);

        Control body = content;
        if (plan.NeedsScroll)
        {
            content.MaxHeight = double.PositiveInfinity;
            body = new ScrollViewer
            {
                Content = content,
                Width = plan.Width,
                MaxWidth = plan.Width,
                Height = plan.MaxHeight,
                MaxHeight = plan.MaxHeight,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                BringIntoViewOnFocusChange = true
            };
        }
        else
        {
            // Cap at the window budget so later layout (templates, editors) can grow
            // DesiredSize. ScheduleSizeCorrection shrink-wraps to real content afterward.
            // Do not lock MaxHeight to the first measure — that under-reports CardEdit and
            // then can never grow (DesiredSize ≤ MaxHeight feedback loop).
            content.MaxHeight = plan.MaxHeight;
        }

        var chrome = ApplyPopupChrome(body);
        if (Math.Abs(plan.Zoom - 1.0) < 0.001)
        {
            return chrome;
        }

        return new LayoutTransformControl
        {
            LayoutTransform = new ScaleTransform(plan.Zoom, plan.Zoom),
            Child = chrome
        };
    }

    private static Border? ResolveChromeBorder(Control host) =>
        host as Border
        ?? (host as LayoutTransformControl)?.Child as Border;

    private static void ScheduleSizeCorrection(SoftModalRuntime runtime)
    {
        // First Measure often under-reports (templates / theme not applied). After open,
        // remeasure and grow or introduce scroll if the real content is taller. Also
        // re-run when content layout grows later (async status text, client rows, …).
        var lastNeeded = 0d;
        var queued = false;
        void Correct()
        {
            queued = false;
            var popup = runtime.Popup;
            if (popup is null || !popup.IsOpen)
            {
                return;
            }

            var plan = runtime.Plan;
            var host = runtime.Host;
            var content = runtime.Content;
            var chrome = ResolveChromeBorder(host);
            // Lift any prior shrink-wrap so DesiredSize can report the true content height.
            // Leaving MaxHeight locked to an under-measure permanently clips CardEdit etc.
            content.ClearValue(Layoutable.MinHeightProperty);
            content.MaxHeight = plan.MaxHeight;
            content.Measure(new Size(plan.Width, double.PositiveInfinity));
            var needed = Math.Max(
                Math.Max(plan.Height, runtime.MinHeight),
                Math.Ceiling(content.DesiredSize.Height));
            if (Math.Abs(needed - lastNeeded) < 0.5)
            {
                return;
            }

            lastNeeded = needed;
            if (needed <= plan.MaxHeight + 0.5)
            {
                // Shrink-wrap to content; keep MaxHeight == needed so star-row layouts
                // cannot expand to the full window budget after this pass.
                content.MaxHeight = needed;
                content.MinHeight = needed;
                content.ClearValue(Layoutable.HeightProperty);
                if (chrome?.Child is ScrollViewer scrollHost)
                {
                    // Content now fits — drop the scroll host so the popup shrink-wraps.
                    // Detach before reparenting; Avalonia rejects dual logical parents.
                    scrollHost.Content = null;
                    chrome.Child = content;
                    content.Width = plan.Width;
                    content.MaxWidth = plan.Width;
                }

                chrome?.InvalidateMeasure();
                host.InvalidateMeasure();
                return;
            }

            // Still taller than the window budget: ensure a scroll host.
            content.ClearValue(Layoutable.MinHeightProperty);
            if (chrome?.Child is ScrollViewer scroll)
            {
                scroll.Height = plan.MaxHeight;
                scroll.MaxHeight = plan.MaxHeight;
                return;
            }

            if (chrome is not null)
            {
                content.ClearValue(Layoutable.MaxHeightProperty);
                // Detach from chrome before ScrollViewer takes ownership.
                chrome.Child = null;
                chrome.Child = new ScrollViewer
                {
                    Content = content,
                    Width = plan.Width,
                    MaxWidth = plan.Width,
                    Height = plan.MaxHeight,
                    MaxHeight = plan.MaxHeight,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    BringIntoViewOnFocusChange = true
                };
            }
        }

        void QueueCorrect()
        {
            if (queued)
            {
                return;
            }

            queued = true;
            Dispatcher.UIThread.Post(Correct, DispatcherPriority.Background);
        }

        Dispatcher.UIThread.Post(Correct, DispatcherPriority.Loaded);

        EventHandler? onLayout = null;
        onLayout = (_, _) =>
        {
            if (runtime.Popup is null || !runtime.Popup.IsOpen)
            {
                runtime.Content.LayoutUpdated -= onLayout;
                return;
            }

            // Never Correct() synchronously from LayoutUpdated — InvalidateMeasure
            // in the same pass is an infinite layout loop.
            QueueCorrect();
        };
        runtime.Content.LayoutUpdated += onLayout;
        if (runtime.Popup is { } livePopup)
        {
            livePopup.Closed += (_, _) => runtime.Content.LayoutUpdated -= onLayout;
        }
    }

    /// <summary>
    /// Picks open direction toward the window center, flipping when that side cannot
    /// hold the minimum popup footprint.
    /// </summary>
    internal static SoftModalPlacementSides DecidePlacementSides(
        double windowW,
        double windowH,
        Rect launcher,
        double minWidth,
        double minHeight)
    {
        var spaceRight = Math.Max(0, windowW - EdgeMargin - launcher.Left);
        var spaceLeft = Math.Max(0, launcher.Right - EdgeMargin);
        var spaceBelow = Math.Max(0, windowH - EdgeMargin - launcher.Bottom - LauncherGap);
        var spaceAbove = Math.Max(0, launcher.Top - EdgeMargin - LauncherGap);

        var launcherMidX = launcher.X + (launcher.Width / 2);
        var launcherMidY = launcher.Y + (launcher.Height / 2);
        var openRight = launcherMidX < windowW / 2
            || (Math.Abs(launcherMidX - (windowW / 2)) < 0.5 && spaceRight >= spaceLeft);
        var openDown = launcherMidY < windowH / 2
            || (Math.Abs(launcherMidY - (windowH / 2)) < 0.5 && spaceBelow >= spaceAbove);

        if (openRight && spaceRight < minWidth && spaceLeft > spaceRight)
        {
            openRight = false;
        }
        else if (!openRight && spaceLeft < minWidth && spaceRight > spaceLeft)
        {
            openRight = true;
        }

        // Prefer the side with more room when the center-biased pick is cramped.
        if (openDown && spaceBelow < minHeight && spaceAbove > spaceBelow)
        {
            openDown = false;
        }
        else if (!openDown && spaceAbove < minHeight && spaceBelow > spaceAbove)
        {
            openDown = true;
        }
        else if (spaceAbove > spaceBelow + 32 && openDown)
        {
            openDown = false;
        }
        else if (spaceBelow > spaceAbove + 32 && !openDown)
        {
            openDown = true;
        }

        var verticalBudget = openDown ? spaceBelow : spaceAbove;
        if (verticalBudget < minHeight)
        {
            verticalBudget = Math.Max(spaceBelow, spaceAbove);
        }

        return new SoftModalPlacementSides(openRight, openDown, verticalBudget);
    }

    private static void ApplyLauncherPlacement(CustomPopupPlacement placement, SoftModalPlacementPlan plan)
    {
        // Gravity Top = popup grows upward from the launcher edge; Bottom = downward.
        // Horizontal gravity matches "toward window center" alignment.
        if (plan.OpenDown)
        {
            placement.Anchor = plan.OpenRight ? PopupAnchor.BottomLeft : PopupAnchor.BottomRight;
            placement.Gravity = plan.OpenRight ? PopupGravity.BottomRight : PopupGravity.BottomLeft;
            placement.Offset = new Point(0, LauncherGap);
        }
        else
        {
            placement.Anchor = plan.OpenRight ? PopupAnchor.TopLeft : PopupAnchor.TopRight;
            placement.Gravity = plan.OpenRight ? PopupGravity.TopRight : PopupGravity.TopLeft;
            placement.Offset = new Point(0, -LauncherGap);
        }

        placement.ConstraintAdjustment =
            PopupPositionerConstraintAdjustment.FlipX
            | PopupPositionerConstraintAdjustment.FlipY
            | PopupPositionerConstraintAdjustment.SlideX
            | PopupPositionerConstraintAdjustment.SlideY;
    }

    private static double ResolveWindowWidth(Window owner, double minWidth)
    {
        var client = owner.ClientSize.Width;
        var bounds = owner.Bounds.Width;
        var width = client > 1 ? client : bounds;
        return Math.Max(minWidth + (EdgeMargin * 2), width);
    }

    private static double ResolveWindowHeight(Window owner, double minHeight)
    {
        var client = owner.ClientSize.Height;
        var bounds = owner.Bounds.Height;
        var height = client > 1 ? client : bounds;
        return Math.Max(minHeight + (EdgeMargin * 2), height);
    }

    /// <summary>
    /// Resolves launcher bounds in owner DIPs. Prefers screen mapping (reliable across
    /// hosts / overlay roots); falls back to TranslatePoint.
    /// </summary>
    private static Rect? ResolveLauncherBoundsInOwner(Window owner, Control launcher)
    {
        try
        {
            var scale = owner.RenderScaling <= 0 ? 1 : owner.RenderScaling;
            var ownerOrigin = owner.PointToScreen(new Point(0, 0));
            var width = launcher.Bounds.Width > 0 ? launcher.Bounds.Width : launcher.DesiredSize.Width;
            var height = launcher.Bounds.Height > 0 ? launcher.Bounds.Height : launcher.DesiredSize.Height;
            width = Math.Max(width, 1);
            height = Math.Max(height, 1);
            var screenTopLeft = launcher.PointToScreen(new Point(0, 0));
            var screenBottomRight = launcher.PointToScreen(new Point(width, height));
            var left = (Math.Min(screenTopLeft.X, screenBottomRight.X) - ownerOrigin.X) / scale;
            var top = (Math.Min(screenTopLeft.Y, screenBottomRight.Y) - ownerOrigin.Y) / scale;
            var right = (Math.Max(screenTopLeft.X, screenBottomRight.X) - ownerOrigin.X) / scale;
            var bottom = (Math.Max(screenTopLeft.Y, screenBottomRight.Y) - ownerOrigin.Y) / scale;
            if (right > left && bottom > top)
            {
                return new Rect(left, top, right - left, bottom - top);
            }
        }
        catch
        {
            // Fall through to TranslatePoint.
        }

        var topLeft = launcher.TranslatePoint(new Point(0, 0), owner);
        var bottomRight = launcher.TranslatePoint(
            new Point(
                Math.Max(launcher.Bounds.Width, 1),
                Math.Max(launcher.Bounds.Height, 1)),
            owner);
        if (topLeft is not null && bottomRight is not null)
        {
            var left = Math.Min(topLeft.Value.X, bottomRight.Value.X);
            var top = Math.Min(topLeft.Value.Y, bottomRight.Value.Y);
            var right = Math.Max(topLeft.Value.X, bottomRight.Value.X);
            var bottom = Math.Max(topLeft.Value.Y, bottomRight.Value.Y);
            if (right > left && bottom > top)
            {
                return new Rect(left, top, right - left, bottom - top);
            }
        }

        return null;
    }

    private sealed class ManagedPopup
    {
        public required Popup Popup { get; init; }
        public required Control Content { get; init; }
        public required Window Owner { get; init; }
        public required bool IsSticky { get; set; }
        public Action? OnClosed { get; init; }
        public long OpenedAtTick { get; init; } = Environment.TickCount64;
        public required SoftModalRuntime Runtime { get; init; }
    }

    private sealed class SoftModalRuntime
    {
        public SoftModalPlacementPlan Plan { get; set; }
        public required Control Host { get; init; }
        public required Control Content { get; init; }
        public Popup? Popup { get; set; }
        public Control? Launcher { get; set; }
        public required double MinWidth { get; init; }
        public required double MinHeight { get; init; }
        public required bool IsCentered { get; set; }
        public double CenterX { get; set; }
        public double CenterY { get; set; }
    }

    private sealed class WindowWatch(Window owner)
    {
        private readonly List<(InputElement Target, EventHandler<PointerPressedEventArgs> Pointer, EventHandler<KeyEventArgs> Key)> _overlayTargets = [];
        private bool _repositionQueued;

        public void OnPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.Source is Visual source)
            {
                DismissSoftModalsOutside(source);
            }
        }

        public void OnKeyDown(object? sender, KeyEventArgs e) => HandleEscapeKey(sender, e);

        public void OnResized(object? sender, WindowResizedEventArgs e)
        {
            _ = e;
            if (_repositionQueued)
            {
                return;
            }

            _repositionQueued = true;
            Dispatcher.UIThread.Post(
                () =>
                {
                    _repositionQueued = false;
                    RepositionOpenPopups(owner);
                },
                DispatcherPriority.Background);
        }

        public void AttachOverlayTarget(InputElement? target)
        {
            if (target is null
                || ReferenceEquals(target, owner)
                || _overlayTargets.Any(item => ReferenceEquals(item.Target, target)))
            {
                return;
            }

            EventHandler<PointerPressedEventArgs> pointer = OnPointerPressed;
            EventHandler<KeyEventArgs> key = OnKeyDown;
            target.AddHandler(
                InputElement.PointerPressedEvent,
                pointer,
                RoutingStrategies.Tunnel,
                handledEventsToo: true);
            // Overlay popups may be a separate TopLevel — owner-window Esc never
            // sees keys typed into the popup unless we watch the overlay host.
            target.AddHandler(
                InputElement.KeyDownEvent,
                key,
                RoutingStrategies.Tunnel,
                handledEventsToo: true);
            _overlayTargets.Add((target, pointer, key));
        }

        public void DetachOverlayTargets()
        {
            foreach (var (target, pointer, key) in _overlayTargets)
            {
                target.RemoveHandler(InputElement.PointerPressedEvent, pointer);
                target.RemoveHandler(InputElement.KeyDownEvent, key);
            }

            _overlayTargets.Clear();
        }
    }
}

internal readonly record struct SoftModalPlacementSides(
    bool OpenRight,
    bool OpenDown,
    double VerticalBudget);

internal readonly record struct SoftModalPlacementPlan(
    bool OpenRight,
    bool OpenDown,
    double Width,
    double Height,
    double MaxHeight,
    bool NeedsScroll,
    double Zoom);

public sealed class LightDismissPopupSession<T>
{
    private readonly Action<T> _complete;

    internal LightDismissPopupSession(Popup popup, Task<T> task, Action<T> complete)
    {
        Popup = popup;
        Task = task;
        _complete = complete;
    }

    public Popup Popup { get; }

    public Task<T> Task { get; }

    public void Complete(T result) => _complete(result);

    /// <summary>
    /// Soft-modal dismiss is owned by the stack watcher. When <paramref name="enabled"/>
    /// is false, mark this popup sticky so outside clicks dismiss nested children above
    /// it without closing this parent (e.g. Add Work over the live card editor).
    /// </summary>
    public void SetLightDismissEnabled(bool enabled)
    {
        Popup.IsLightDismissEnabled = false;
        LightDismissPopupHelper.SetSticky(Popup, sticky: !enabled);
    }
}
