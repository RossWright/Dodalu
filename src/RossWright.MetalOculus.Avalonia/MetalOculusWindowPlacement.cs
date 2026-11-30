using Avalonia;
using Avalonia.Controls;

namespace RossWright.MetalOculus.Avalonia;

public static class MetalOculusWindowPlacement
{
    private const double MinimumVisibleWidth = 120;
    private const double MinimumVisibleHeight = 80;

    /// <summary>
    /// Loads persisted placement onto an Avalonia window. If the saved bounds are
    /// missing, invalid, or no longer visible on the current screens, the window
    /// uses the supplied default size and Avalonia's centered startup placement.
    /// </summary>
    public static void LoadPlacement(
        this Window window,
        MetalOculusWindowPlacementState? state,
        double defaultWidth,
        double defaultHeight)
    {
        var placement = Resolve(
            state,
            GetScreenBounds(window),
            defaultWidth,
            defaultHeight);
        window.Width = placement.Bounds.Width;
        window.Height = placement.Bounds.Height;
        if (placement.UseDefaultPlacement)
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            window.WindowState = WindowState.Normal;
            return;
        }

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = new PixelPoint(
            (int)Math.Round(placement.Bounds.X),
            (int)Math.Round(placement.Bounds.Y));
        window.WindowState = placement.IsMaximized ? WindowState.Maximized : WindowState.Normal;
    }

    /// <summary>
    /// Saves serializable placement state from an Avalonia window. Returns
    /// <see langword="null" /> when the window is minimized so callers can keep the
    /// previous non-minimized placement instead of reopening minimized.
    /// </summary>
    public static MetalOculusWindowPlacementState? SavePlacement(this Window window)
    {
        return Capture(
            new MetalOculusWindowBounds(window.Position.X, window.Position.Y, window.Width, window.Height),
            ToShowState(window.WindowState));
    }

    internal static MetalOculusResolvedWindowPlacement Resolve(
        MetalOculusWindowPlacementState? state,
        IReadOnlyList<MetalOculusScreenBounds> screens,
        double defaultWidth,
        double defaultHeight)
    {
        var defaultBounds = new MetalOculusWindowBounds(0, 0, defaultWidth, defaultHeight);
        if (state is null || !state.HasUsableBounds)
        {
            return new MetalOculusResolvedWindowPlacement(defaultBounds, IsMaximized: false, UseDefaultPlacement: true);
        }

        var bounds = new MetalOculusWindowBounds(
            state.X!.Value,
            state.Y!.Value,
            NormalizeSize(state.Width!.Value, defaultWidth),
            NormalizeSize(state.Height!.Value, defaultHeight));
        if (!IsVisibleOnAnyScreen(bounds, screens))
        {
            return new MetalOculusResolvedWindowPlacement(defaultBounds, IsMaximized: false, UseDefaultPlacement: true);
        }

        return new MetalOculusResolvedWindowPlacement(bounds, state.IsMaximized, UseDefaultPlacement: false);
    }

    internal static MetalOculusWindowPlacementState? Capture(
        MetalOculusWindowBounds bounds,
        MetalOculusWindowShowState showState)
    {
        if (showState == MetalOculusWindowShowState.Minimized)
        {
            return null;
        }

        return new MetalOculusWindowPlacementState
        {
            X = bounds.X,
            Y = bounds.Y,
            Width = bounds.Width,
            Height = bounds.Height,
            IsMaximized = showState == MetalOculusWindowShowState.Maximized
        };
    }

    private static IReadOnlyList<MetalOculusScreenBounds> GetScreenBounds(Window window)
    {
        return window.Screens.All
            .Select(screen => new MetalOculusScreenBounds(
                screen.WorkingArea.X,
                screen.WorkingArea.Y,
                screen.WorkingArea.Width,
                screen.WorkingArea.Height))
            .ToList();
    }

    private static bool IsVisibleOnAnyScreen(
        MetalOculusWindowBounds bounds,
        IReadOnlyList<MetalOculusScreenBounds> screens)
    {
        if (screens.Count == 0)
        {
            return true;
        }

        return screens.Any(screen =>
        {
            var intersectionWidth = Math.Min(bounds.Right, screen.Right) - Math.Max(bounds.X, screen.X);
            var intersectionHeight = Math.Min(bounds.Bottom, screen.Bottom) - Math.Max(bounds.Y, screen.Y);
            return intersectionWidth >= Math.Min(MinimumVisibleWidth, bounds.Width)
                && intersectionHeight >= Math.Min(MinimumVisibleHeight, bounds.Height);
        });
    }

    private static double NormalizeSize(double value, double fallback)
    {
        return double.IsFinite(value) && value > 0 ? value : fallback;
    }

    private static MetalOculusWindowShowState ToShowState(WindowState state)
    {
        return state switch
        {
            WindowState.Maximized => MetalOculusWindowShowState.Maximized,
            WindowState.Minimized => MetalOculusWindowShowState.Minimized,
            _ => MetalOculusWindowShowState.Normal
        };
    }
}

public sealed class MetalOculusWindowPlacementState
{
    public double? X { get; set; }
    public double? Y { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
    public bool IsMaximized { get; set; }

    internal bool HasUsableBounds =>
        X.HasValue
        && Y.HasValue
        && Width.HasValue
        && Height.HasValue
        && double.IsFinite(X.Value)
        && double.IsFinite(Y.Value)
        && double.IsFinite(Width.Value)
        && double.IsFinite(Height.Value)
        && Width.Value > 0
        && Height.Value > 0;
}

internal readonly record struct MetalOculusWindowBounds(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

internal readonly record struct MetalOculusScreenBounds(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

internal readonly record struct MetalOculusResolvedWindowPlacement(
    MetalOculusWindowBounds Bounds,
    bool IsMaximized,
    bool UseDefaultPlacement);

internal enum MetalOculusWindowShowState
{
    Normal,
    Maximized,
    Minimized
}
