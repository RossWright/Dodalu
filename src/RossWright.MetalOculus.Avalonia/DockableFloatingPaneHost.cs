using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RossWright.MetalOculus.Avalonia;

public sealed class DockableFloatingPaneHost
{
    private readonly Control _panel;
    private readonly DockablePaneState _state;
    private Border? _frame;
    private bool _movingToWorkspace;

    public DockableFloatingPaneHost(Control panel, DockablePaneState state)
    {
        _panel = panel ?? throw new ArgumentNullException(nameof(panel));
        _state = state ?? throw new ArgumentNullException(nameof(state));
    }

    public Window? Window { get; private set; }

    public bool IsMovingToWorkspace => _movingToWorkspace;

    public Window Show(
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
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(background);
        ArgumentNullException.ThrowIfNull(onClosedByUser);
        ArgumentNullException.ThrowIfNull(onBoundsChanged);

        var window = Window ??= CreateWindow(
            title,
            icon,
            background,
            minWidth,
            minHeight,
            onClosedByUser,
            onBoundsChanged,
            suppressBoundsCapture);

        window.Title = title;
        window.Icon = icon;
        window.Background = background;
        window.Content = AttachContent(background);
        ApplyBounds(window, _state);
        _panel.IsVisible = true;
        window.Show(owner);
        window.Activate();
        return window;
    }

    public void CloseForDocking()
    {
        CloseSuppressingUserCallback();
    }

    public void CloseWithoutUserCallback()
    {
        CloseSuppressingUserCallback();
    }

    private void CloseSuppressingUserCallback()
    {
        if (Window is null)
        {
            return;
        }

        _movingToWorkspace = true;
        try
        {
            DetachContent();
            Window.Content = null;
            Window.Close();
            Window = null;
        }
        finally
        {
            _movingToWorkspace = false;
        }
    }

    public Grid AttachContent(IBrush background)
    {
        ArgumentNullException.ThrowIfNull(background);

        DetachFromParent(_panel);

        var root = new Grid
        {
            Background = background
        };

        _frame = new Border
        {
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(2, 0, 2, 2),
            Child = _panel
        };

        root.Children.Add(_frame);
        return root;
    }

    public void DetachContent()
    {
        if (_frame is not null)
        {
            _frame.Child = null;
            _frame = null;
        }
    }

    public void CaptureBounds()
    {
        if (Window is not null)
        {
            CaptureBounds(Window, _state);
        }
    }

    public static void ApplyBounds(Window window, DockablePaneState state)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(state);

        var bounds = BoundsFromState(state);
        window.Width = bounds.Width;
        window.Height = bounds.Height;

        if (bounds.X is { } x && bounds.Y is { } y)
        {
            window.Position = new PixelPoint(x, y);
        }
    }

    public static void CaptureBounds(Window window, DockablePaneState state)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(state);

        CaptureBounds(state, window.Position.X, window.Position.Y, window.Width, window.Height);
    }

    public static DockableFloatingPaneBounds BoundsFromState(DockablePaneState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        return new DockableFloatingPaneBounds(
            state.FloatingWidth,
            state.FloatingHeight,
            state.FloatingX is { } x ? (int)Math.Round(x) : null,
            state.FloatingY is { } y ? (int)Math.Round(y) : null);
    }

    public static void CaptureBounds(
        DockablePaneState state,
        double x,
        double y,
        double width,
        double height)
    {
        ArgumentNullException.ThrowIfNull(state);

        state.CaptureFloatingBounds(x, y, width, height);
    }

    private Window CreateWindow(
        string title,
        WindowIcon? icon,
        IBrush background,
        double minWidth,
        double minHeight,
        Action onClosedByUser,
        Action onBoundsChanged,
        Func<bool>? suppressBoundsCapture)
    {
        var window = new Window
        {
            Title = title,
            Width = _state.FloatingWidth,
            Height = _state.FloatingHeight,
            MinWidth = minWidth,
            MinHeight = minHeight,
            Icon = icon,
            Background = background,
            CanResize = true,
            WindowDecorations = WindowDecorations.BorderOnly
        };

        window.Closed += (_, _) =>
        {
            if (_movingToWorkspace)
            {
                return;
            }

            CaptureIfAllowed(window, suppressBoundsCapture);
            window.Content = null;
            DetachContent();
            Window = null;
            onClosedByUser();
        };
        window.PositionChanged += (_, _) =>
        {
            CaptureIfAllowed(window, suppressBoundsCapture);
            onBoundsChanged();
        };
        window.Resized += (_, _) =>
        {
            CaptureIfAllowed(window, suppressBoundsCapture);
            onBoundsChanged();
        };

        return window;
    }

    private void CaptureIfAllowed(Window window, Func<bool>? suppressBoundsCapture)
    {
        if (suppressBoundsCapture?.Invoke() == true)
        {
            return;
        }

        CaptureBounds(window, _state);
    }

    private static void DetachFromParent(Control control)
    {
        switch (control.Parent)
        {
            case Panel panel:
                panel.Children.Remove(control);
                break;
            case Decorator decorator when ReferenceEquals(decorator.Child, control):
                decorator.Child = null;
                break;
            case ContentControl contentControl when ReferenceEquals(contentControl.Content, control):
                contentControl.Content = null;
                break;
        }
    }
}

public readonly record struct DockableFloatingPaneBounds(
    double Width,
    double Height,
    int? X,
    int? Y);
