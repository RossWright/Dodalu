using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace RossWright.MetalOculus.Avalonia;

public sealed class DockablePaneSplitterController : IDisposable
{
    private readonly GridSplitter _splitter;
    private readonly DockableWorkspacePane _pane;
    private readonly Action _captureLayout;
    private readonly Func<Task> _saveLayoutAsync;
    private double? _previousWorkspaceX;
    private bool _isDragging;
    private bool _isDisposed;

    private DockablePaneSplitterController(
        GridSplitter splitter,
        DockableWorkspacePane pane,
        Action captureLayout,
        Func<Task> saveLayoutAsync)
    {
        _splitter = splitter;
        _pane = pane;
        _captureLayout = captureLayout;
        _saveLayoutAsync = saveLayoutAsync;

        _splitter.AddHandler(
            InputElement.PointerPressedEvent,
            OnPointerPressed,
            RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
            handledEventsToo: true);
        _splitter.AddHandler(
            InputElement.PointerMovedEvent,
            OnPointerMoved,
            RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
            handledEventsToo: true);
        _splitter.AddHandler(
            InputElement.PointerReleasedEvent,
            OnPointerReleased,
            RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
            handledEventsToo: true);
        _splitter.AddHandler(
            InputElement.PointerCaptureLostEvent,
            OnPointerCaptureLost,
            RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
            handledEventsToo: true);
    }

    public static DockablePaneSplitterController Attach(
        GridSplitter splitter,
        DockableWorkspacePane pane,
        Action captureLayout,
        Func<Task> saveLayoutAsync)
    {
        ArgumentNullException.ThrowIfNull(splitter);
        ArgumentNullException.ThrowIfNull(pane);
        ArgumentNullException.ThrowIfNull(captureLayout);
        ArgumentNullException.ThrowIfNull(saveLayoutAsync);

        return new DockablePaneSplitterController(splitter, pane, captureLayout, saveLayoutAsync);
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _splitter.RemoveHandler(InputElement.PointerPressedEvent, OnPointerPressed);
        _splitter.RemoveHandler(InputElement.PointerMovedEvent, OnPointerMoved);
        _splitter.RemoveHandler(InputElement.PointerReleasedEvent, OnPointerReleased);
        _splitter.RemoveHandler(InputElement.PointerCaptureLostEvent, OnPointerCaptureLost);
        _isDisposed = true;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (!args.GetCurrentPoint(_splitter).Properties.IsLeftButtonPressed
            || _splitter.Parent is not Grid workspace)
        {
            return;
        }

        _isDragging = true;
        _previousWorkspaceX = args.GetPosition(workspace).X;
        args.Pointer.Capture(_splitter);
        args.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs args)
    {
        if (!_isDragging
            || _previousWorkspaceX is not { } lastX
            || !args.GetCurrentPoint(_splitter).Properties.IsLeftButtonPressed
            || _splitter.Parent is not Grid workspace)
        {
            return;
        }

        var currentX = args.GetPosition(workspace).X;
        var horizontalDelta = currentX - lastX;
        if (Math.Abs(horizontalDelta) > 0)
        {
            DockableWorkspaceLayout.ResizeDockedPaneFromSplitterDrag(workspace, _pane, horizontalDelta);
            _captureLayout();
            _previousWorkspaceX = currentX;
        }

        args.Handled = true;
    }

    private async void OnPointerReleased(object? sender, PointerReleasedEventArgs args)
    {
        if (!_isDragging)
        {
            return;
        }

        EndDrag(args);
        args.Pointer.Capture(null);
        await _saveLayoutAsync();
    }

    private async void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs args)
    {
        if (!_isDragging)
        {
            return;
        }

        EndDrag(args);
        await _saveLayoutAsync();
    }

    private void EndDrag(RoutedEventArgs args)
    {
        _isDragging = false;
        _previousWorkspaceX = null;
        args.Handled = true;
    }
}
