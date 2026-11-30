using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace RossWright.MetalOculus.Avalonia;

public sealed class DockableWorkspacePaneController
{
    private readonly Grid _workspace;
    private readonly Control _center;
    private readonly DockableWorkspacePane _pane;
    private readonly IReadOnlyList<DockableWorkspacePane> _panes;
    private readonly DockableFloatingPaneHost _floatingHost;

    public DockableWorkspacePaneController(
        Grid workspace,
        Control center,
        DockableWorkspacePane pane,
        IReadOnlyList<DockableWorkspacePane> panes,
        DockableFloatingPaneHost floatingHost)
    {
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _center = center ?? throw new ArgumentNullException(nameof(center));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _panes = panes ?? throw new ArgumentNullException(nameof(panes));
        _floatingHost = floatingHost ?? throw new ArgumentNullException(nameof(floatingHost));
    }

    public Window? FloatingWindow => _floatingHost.Window;

    public DockablePaneCommandState CommandState(bool isOpen)
    {
        return DockablePaneCommandState.From(_pane.State, isOpen);
    }

    public void DockLeft(bool isOpen)
    {
        CaptureDockedWidths();
        _pane.State.DockLeft();
        EnsureInWorkspace(isOpen);
        ApplyLayout();
    }

    public void DockRight(bool isOpen)
    {
        CaptureDockedWidths();
        _pane.State.DockRight();
        EnsureInWorkspace(isOpen);
        ApplyLayout();
    }

    public Window Float(
        Window owner,
        string title,
        WindowIcon? icon,
        IBrush background,
        double minWidth,
        double minHeight,
        Action onClosedByUser,
        Action onBoundsChanged,
        Func<bool>? suppressBoundsCapture = null)
    {
        CaptureDockedWidths();
        _pane.State.Float();
        ApplyLayout();
        return ShowFloatingWindow(
            owner,
            title,
            icon,
            background,
            minWidth,
            minHeight,
            onClosedByUser,
            onBoundsChanged,
            suppressBoundsCapture);
    }

    public async Task PrepareFloatingHostForFreshContentAsync(
        Window owner,
        string title,
        WindowIcon? icon,
        IBrush background,
        double minWidth,
        double minHeight,
        Action onClosedByUser,
        Action onBoundsChanged,
        Func<bool>? suppressBoundsCapture = null)
    {
        if (_pane.State.Placement != DockablePanePlacement.Floating || _floatingHost.Window is not null)
        {
            return;
        }

        CaptureDockedWidths();
        ShowFloatingWindow(
            owner,
            title,
            icon,
            background,
            minWidth,
            minHeight,
            onClosedByUser,
            onBoundsChanged,
            suppressBoundsCapture);

        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
        await Task.Yield();
    }

    public void EnsureInWorkspace(bool isOpen)
    {
        if (_floatingHost.Window is not null)
        {
            _floatingHost.CloseForDocking();
        }

        if (!_workspace.Children.Contains(_pane.Panel))
        {
            _workspace.Children.Add(_pane.Panel);
        }

        _pane.Panel.IsVisible = isOpen;
    }

    public void CaptureDockedWidths()
    {
        DockableWorkspaceLayout.CaptureDockedWidths(_workspace, _panes);
    }

    public void CaptureFloatingBounds()
    {
        _floatingHost.CaptureBounds();
    }

    public void CloseFloatingWithoutUserCallback()
    {
        _floatingHost.CloseWithoutUserCallback();
    }

    public void DetachFloatingContent()
    {
        _floatingHost.DetachContent();
    }

    public void ApplyLayout()
    {
        DockableWorkspaceLayout.Apply(_workspace, _center, _panes);
    }

    public bool TryBeginFloatingWindowMoveDrag(
        Control titleBar,
        PointerPressedEventArgs args,
        Func<Control?, bool> isPointerInsideIgnoredControl)
    {
        ArgumentNullException.ThrowIfNull(titleBar);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(isPointerInsideIgnoredControl);

        if (_pane.State.Placement != DockablePanePlacement.Floating
            || _floatingHost.Window is null)
        {
            return false;
        }

        var point = args.GetCurrentPoint(titleBar);
        if (!point.Properties.IsLeftButtonPressed || isPointerInsideIgnoredControl(args.Source as Control))
        {
            return false;
        }

        _floatingHost.Window.BeginMoveDrag(args);
        return true;
    }

    private Window ShowFloatingWindow(
        Window owner,
        string title,
        WindowIcon? icon,
        IBrush background,
        double minWidth,
        double minHeight,
        Action onClosedByUser,
        Action onBoundsChanged,
        Func<bool>? suppressBoundsCapture)
    {
        if (_workspace.Children.Contains(_pane.Panel))
        {
            _workspace.Children.Remove(_pane.Panel);
        }

        var window = _floatingHost.Show(
            owner,
            title,
            icon,
            background,
            minWidth,
            minHeight,
            onClosedByUser,
            onBoundsChanged,
            suppressBoundsCapture);
        ApplyLayout();
        return window;
    }
}

public readonly record struct DockablePaneCommandState(
    bool DockLeftVisible,
    bool DockRightVisible,
    bool FloatVisible,
    bool CloseVisible,
    bool PanelVisible)
{
    public static DockablePaneCommandState From(DockablePaneState state, bool isOpen)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (!isOpen)
        {
            return new DockablePaneCommandState(
                DockLeftVisible: false,
                DockRightVisible: false,
                FloatVisible: false,
                CloseVisible: false,
                PanelVisible: false);
        }

        return new DockablePaneCommandState(
            DockLeftVisible: state.Placement is DockablePanePlacement.Right or DockablePanePlacement.Floating,
            DockRightVisible: state.Placement is DockablePanePlacement.Left or DockablePanePlacement.Floating,
            FloatVisible: state.Placement is not DockablePanePlacement.Floating,
            CloseVisible: true,
            PanelVisible: true);
    }
}
