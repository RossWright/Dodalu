namespace RossWright.MetalOculus.Avalonia;

public sealed class DockablePaneState
{
    public bool IsOpen { get; set; }
    public DockablePanePlacement Placement { get; set; } = DockablePanePlacement.Right;
    public double LeftWidth { get; set; } = 380;
    public double RightWidth { get; set; } = 380;
    public double? FloatingX { get; set; }
    public double? FloatingY { get; set; }
    public double FloatingWidth { get; set; } = 520;
    public double FloatingHeight { get; set; } = 760;
    public double MinimumDockWidth { get; set; } = 320;
    public double FallbackDockWidth { get; set; } = 380;
    public double MinimumFloatingSize { get; set; } = 320;
    public double FallbackFloatingWidth { get; set; } = 520;
    public double FallbackFloatingHeight { get; set; } = 760;

    public void DockLeft()
    {
        Placement = DockablePanePlacement.Left;
        IsOpen = true;
    }

    public void DockRight()
    {
        Placement = DockablePanePlacement.Right;
        IsOpen = true;
    }

    public void Float()
    {
        Placement = DockablePanePlacement.Floating;
        IsOpen = true;
    }

    public void Close()
    {
        IsOpen = false;
    }

    public DockablePaneState Copy()
    {
        return new DockablePaneState
        {
            IsOpen = IsOpen,
            Placement = Placement,
            LeftWidth = LeftWidth,
            RightWidth = RightWidth,
            FloatingX = FloatingX,
            FloatingY = FloatingY,
            FloatingWidth = FloatingWidth,
            FloatingHeight = FloatingHeight,
            MinimumDockWidth = MinimumDockWidth,
            FallbackDockWidth = FallbackDockWidth,
            MinimumFloatingSize = MinimumFloatingSize,
            FallbackFloatingWidth = FallbackFloatingWidth,
            FallbackFloatingHeight = FallbackFloatingHeight
        };
    }

    public void CopyFrom(DockablePaneState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        IsOpen = state.IsOpen;
        Placement = state.Placement;
        LeftWidth = state.LeftWidth;
        RightWidth = state.RightWidth;
        FloatingX = state.FloatingX;
        FloatingY = state.FloatingY;
        FloatingWidth = state.FloatingWidth;
        FloatingHeight = state.FloatingHeight;
        MinimumDockWidth = state.MinimumDockWidth;
        FallbackDockWidth = state.FallbackDockWidth;
        MinimumFloatingSize = state.MinimumFloatingSize;
        FallbackFloatingWidth = state.FallbackFloatingWidth;
        FallbackFloatingHeight = state.FallbackFloatingHeight;
    }

    public void CaptureDockedWidth(double width)
    {
        CaptureDockedWidth(width, MinimumDockWidth, FallbackDockWidth);
    }

    public void CaptureDockedWidth(double width, double minimumWidth, double fallbackWidth)
    {
        if (Placement == DockablePanePlacement.Floating)
        {
            return;
        }

        var normalized = NormalizeSize(width, minimumWidth, fallbackWidth);
        if (Placement == DockablePanePlacement.Left)
        {
            LeftWidth = normalized;
        }
        else
        {
            RightWidth = normalized;
        }
    }

    public void CaptureFloatingBounds(double x, double y, double width, double height)
    {
        CaptureFloatingBounds(x, y, width, height, MinimumFloatingSize, FallbackFloatingWidth, FallbackFloatingHeight);
    }

    public void CaptureFloatingBounds(
        double x,
        double y,
        double width,
        double height,
        double minimumSize,
        double fallbackWidth,
        double fallbackHeight)
    {
        FloatingX = double.IsFinite(x) ? x : null;
        FloatingY = double.IsFinite(y) ? y : null;
        FloatingWidth = NormalizeSize(width, minimumSize, fallbackWidth);
        FloatingHeight = NormalizeSize(height, minimumSize, fallbackHeight);
    }

    public double WidthForPlacement()
    {
        return Placement == DockablePanePlacement.Left
            ? NormalizeSize(LeftWidth, MinimumDockWidth, FallbackDockWidth)
            : NormalizeSize(RightWidth, MinimumDockWidth, FallbackDockWidth);
    }

    public static DockablePanePlacement ParsePlacement(string? value, DockablePanePlacement fallback)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            "left" => DockablePanePlacement.Left,
            "right" => DockablePanePlacement.Right,
            "floating" => DockablePanePlacement.Floating,
            _ => fallback
        };
    }

    public static string FormatPlacement(DockablePanePlacement placement)
    {
        return placement switch
        {
            DockablePanePlacement.Left => "left",
            DockablePanePlacement.Floating => "floating",
            _ => "right"
        };
    }

    public static double NormalizeSize(double value, double minimum, double fallback)
    {
        return double.IsFinite(value) && value >= minimum ? value : fallback;
    }
}
