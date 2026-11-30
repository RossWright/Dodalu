using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RossWright.MetalOculus.Avalonia;

public sealed class MetalOculusPaneContainer : Grid
{
    private readonly Dictionary<MetalOculusPane, PaneRegistration> _registrations = [];
    private DockableWorkspacePane[] _workspacePanes = [];
    private Control? _center;
    private bool _configured;

    public void ConfigurePanes()
    {
        DisposeRegistrations();

        var panes = Children
            .OfType<MetalOculusPane>()
            .OrderBy(pane => pane.Order)
            .ToList();
        _center = Children.FirstOrDefault(child => child is not MetalOculusPane and not GridSplitter)
            ?? throw new InvalidOperationException("MetalOculusPaneContainer requires one non-pane center control.");

        var workspacePanes = new List<DockableWorkspacePane>();
        foreach (var pane in panes)
        {
            pane.ApplyDefaultState();
            pane.AttachToContainer(this);
            var registration = CreateRegistration(pane);
            _registrations[pane] = registration;
            workspacePanes.Add(registration.WorkspacePane);
        }

        _workspacePanes = [.. workspacePanes];

        foreach (var registration in _registrations.Values)
        {
            registration.Controller = new DockableWorkspacePaneController(
                this,
                _center,
                registration.WorkspacePane,
                _workspacePanes,
                new DockableFloatingPaneHost(registration.Pane, registration.Pane.State));

            registration.SplitterControllers.Add(DockablePaneSplitterController.Attach(
                registration.LeftSplitter,
                registration.WorkspacePane,
                CaptureDockedWidths,
                registration.Pane.NotifyLayoutChangedAsync));
            registration.SplitterControllers.Add(DockablePaneSplitterController.Attach(
                registration.RightSplitter,
                registration.WorkspacePane,
                CaptureDockedWidths,
                registration.Pane.NotifyLayoutChangedAsync));

            AttachPaneCommands(registration.Pane);
        }

        _configured = true;
        ApplyLayout();
    }

    public Window? FloatingWindow(MetalOculusPane pane)
    {
        return GetRegistration(pane).Controller.FloatingWindow;
    }

    public void CaptureDockedWidths()
    {
        EnsureConfigured();
        DockableWorkspaceLayout.CaptureDockedWidths(this, _workspacePanes);
    }

    public void CaptureFloatingBounds(MetalOculusPane pane)
    {
        GetRegistration(pane).Controller.CaptureFloatingBounds();
    }

    public void CaptureAllFloatingBounds()
    {
        EnsureConfigured();
        foreach (var registration in _registrations.Values)
        {
            registration.Controller.CaptureFloatingBounds();
        }
    }

    public void EnsureInWorkspace(MetalOculusPane pane)
    {
        var registration = GetRegistration(pane);
        registration.Controller.EnsureInWorkspace(pane.IsOpen);
        ApplyLayout();
    }

    public void Show(MetalOculusPane pane)
    {
        ArgumentNullException.ThrowIfNull(pane);

        pane.SetIsOpenFromContainer(true);
        pane.State.IsOpen = true;
        if (pane.State.Placement == DockablePanePlacement.Floating)
        {
            if (FloatingWindow(pane) is { } window)
            {
                ApplyLayout();
                window.Activate();
            }
            else
            {
                Float(pane);
            }

            return;
        }

        EnsureInWorkspace(pane);
    }

    public async Task ShowAsync(MetalOculusPane pane)
    {
        await PrepareFloatingHostForFreshContentAsync(pane);
        Show(pane);
    }

    public void DockLeft(MetalOculusPane pane)
    {
        var registration = GetRegistration(pane);
        pane.SetIsOpenFromContainer(true);
        registration.Controller.DockLeft(pane.IsOpen);
        ApplyLayout();
    }

    public void DockRight(MetalOculusPane pane)
    {
        var registration = GetRegistration(pane);
        pane.SetIsOpenFromContainer(true);
        registration.Controller.DockRight(pane.IsOpen);
        ApplyLayout();
    }

    public Window Float(MetalOculusPane pane)
    {
        var registration = GetRegistration(pane);
        pane.SetIsOpenFromContainer(true);
        var owner = OwnerWindow();
        var window = registration.Controller.Float(
            owner,
            pane.WindowTitle,
            owner.Icon,
            FloatingBackgroundFor(pane, owner),
            pane.FloatingMinWidth,
            pane.FloatingMinHeight,
            onClosedByUser: () => pane.RequestClose(closeFloatingWindow: false),
            onBoundsChanged: () => _ = pane.NotifyLayoutChangedAsync(),
            suppressBoundsCapture: pane.SuppressBoundsCapture);
        ApplyLayout();
        return window;
    }

    public async Task PrepareFloatingHostForFreshContentAsync(MetalOculusPane pane)
    {
        var registration = GetRegistration(pane);
        if (pane.State.Placement != DockablePanePlacement.Floating
            || registration.Controller.FloatingWindow is not null)
        {
            return;
        }

        var owner = OwnerWindow();
        await registration.Controller.PrepareFloatingHostForFreshContentAsync(
            owner,
            pane.WindowTitle,
            owner.Icon,
            FloatingBackgroundFor(pane, owner),
            pane.FloatingMinWidth,
            pane.FloatingMinHeight,
            onClosedByUser: () => pane.RequestClose(closeFloatingWindow: false),
            onBoundsChanged: () => _ = pane.NotifyLayoutChangedAsync(),
            suppressBoundsCapture: pane.SuppressBoundsCapture);
        ApplyLayout();
    }

    public void CloseFloatingWithoutUserCallback(MetalOculusPane pane)
    {
        GetRegistration(pane).Controller.CloseFloatingWithoutUserCallback();
    }

    public void DetachFloatingContent(MetalOculusPane pane)
    {
        GetRegistration(pane).Controller.DetachFloatingContent();
    }

    public void Close(MetalOculusPane pane, bool closeFloatingWindow = true)
    {
        ArgumentNullException.ThrowIfNull(pane);

        CaptureDockedWidths();
        CaptureFloatingBounds(pane);
        if (closeFloatingWindow)
        {
            CloseFloatingWithoutUserCallback(pane);
        }

        DetachFloatingContent(pane);
        pane.SetIsOpenFromContainer(false);
        pane.State.Close();
        EnsureInWorkspace(pane);
        ApplyLayout();
    }

    public void ApplyLayout()
    {
        EnsureConfigured();
        foreach (var registration in _registrations.Values)
        {
            registration.Pane.State.IsOpen = registration.Pane.IsOpen;
            registration.Pane.ApplyCommandState(registration.Controller.CommandState(registration.Pane.IsOpen));
        }

        DockableWorkspaceLayout.Apply(this, _center!, _workspacePanes);
    }

    protected override void OnDetachedFromVisualTree(global::Avalonia.VisualTreeAttachmentEventArgs e)
    {
        DisposeRegistrations();
        base.OnDetachedFromVisualTree(e);
    }

    private PaneRegistration CreateRegistration(MetalOculusPane pane)
    {
        var leftSplitter = CreateSplitter();
        var rightSplitter = CreateSplitter();
        Children.Add(leftSplitter);
        Children.Add(rightSplitter);

        var paneId = string.IsNullOrWhiteSpace(pane.PaneId)
            ? $"pane-{pane.Order}"
            : pane.PaneId;
        var workspacePane = new DockableWorkspacePane(
            paneId,
            pane.Order,
            pane,
            leftSplitter,
            rightSplitter,
            pane.State);

        return new PaneRegistration(pane, leftSplitter, rightSplitter, workspacePane);
    }

    private void AttachPaneCommands(MetalOculusPane pane)
    {
        pane.DockLeftButton.Click += (_, _) => pane.DockLeft();
        pane.DockRightButton.Click += (_, _) => pane.DockRight();
        pane.FloatButton.Click += (_, _) =>
        {
            if (!pane.IsOpen)
            {
                return;
            }

            pane.Float();
        };
        pane.CloseButton.Click += (_, _) => pane.RequestClose(closeFloatingWindow: true);
        pane.TitleBar.PointerPressed += (_, args) => TryBeginFloatingWindowMoveDrag(pane, args);
    }

    private bool TryBeginFloatingWindowMoveDrag(MetalOculusPane pane, PointerPressedEventArgs args)
    {
        return GetRegistration(pane).Controller.TryBeginFloatingWindowMoveDrag(
            pane.TitleBar,
            args,
            IsPointerInsideButton);
    }

    private PaneRegistration GetRegistration(MetalOculusPane pane)
    {
        ArgumentNullException.ThrowIfNull(pane);
        EnsureConfigured();
        if (_registrations.TryGetValue(pane, out var registration))
        {
            return registration;
        }

        throw new InvalidOperationException($"Pane '{pane.PaneId}' is not registered in this MetalOculusPaneContainer.");
    }

    private void EnsureConfigured()
    {
        if (!_configured)
        {
            ConfigurePanes();
        }
    }

    private void DisposeRegistrations()
    {
        foreach (var registration in _registrations.Values)
        {
            foreach (var splitterController in registration.SplitterControllers)
            {
                splitterController.Dispose();
            }

            Children.Remove(registration.LeftSplitter);
            Children.Remove(registration.RightSplitter);
            registration.Pane.DetachFromContainer(this);
        }

        _registrations.Clear();
        _workspacePanes = [];
        _configured = false;
    }

    private Window OwnerWindow()
    {
        return TopLevel.GetTopLevel(this) as Window
            ?? throw new InvalidOperationException("MetalOculusPaneContainer must be attached to a Window before floating panes.");
    }

    private static IBrush FloatingBackgroundFor(MetalOculusPane pane, Window owner)
    {
        return pane.FloatingBackground
            ?? owner.Background
            ?? Brushes.Transparent;
    }

    private static GridSplitter CreateSplitter()
    {
        return new GridSplitter
        {
            Width = 8,
            MinWidth = 8,
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = Brushes.Transparent
        };
    }

    private static bool IsPointerInsideButton(Control? control)
    {
        while (control is not null)
        {
            if (control is Button)
            {
                return true;
            }

            control = control.Parent as Control;
        }

        return false;
    }

    private sealed class PaneRegistration
    {
        public PaneRegistration(
            MetalOculusPane pane,
            GridSplitter leftSplitter,
            GridSplitter rightSplitter,
            DockableWorkspacePane workspacePane)
        {
            Pane = pane;
            LeftSplitter = leftSplitter;
            RightSplitter = rightSplitter;
            WorkspacePane = workspacePane;
        }

        public MetalOculusPane Pane { get; }

        public GridSplitter LeftSplitter { get; }

        public GridSplitter RightSplitter { get; }

        public DockableWorkspacePane WorkspacePane { get; }

        public DockableWorkspacePaneController Controller { get; set; } = null!;

        public List<IDisposable> SplitterControllers { get; } = [];
    }
}
