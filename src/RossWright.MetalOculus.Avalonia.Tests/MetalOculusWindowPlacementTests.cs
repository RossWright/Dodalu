using RossWright.MetalOculus.Avalonia;
using Xunit;

namespace RossWright.MetalOculus.Avalonia.Tests;

public sealed class MetalOculusWindowPlacementTests
{
    [Fact]
    public void Resolve_uses_saved_bounds_when_the_window_is_visible_on_a_screen()
    {
        var state = new MetalOculusWindowPlacementState
        {
            X = 120,
            Y = 80,
            Width = 1400,
            Height = 820,
            IsMaximized = true
        };

        var placement = MetalOculusWindowPlacement.Resolve(
            state,
            [new MetalOculusScreenBounds(0, 0, 1920, 1080)],
            defaultWidth: 1760,
            defaultHeight: 960);

        Assert.False(placement.UseDefaultPlacement);
        Assert.True(placement.IsMaximized);
        Assert.Equal(new MetalOculusWindowBounds(120, 80, 1400, 820), placement.Bounds);
    }

    [Fact]
    public void Resolve_resets_to_default_when_saved_bounds_are_off_screen()
    {
        var state = new MetalOculusWindowPlacementState
        {
            X = 2200,
            Y = 120,
            Width = 1400,
            Height = 820,
            IsMaximized = true
        };

        var placement = MetalOculusWindowPlacement.Resolve(
            state,
            [new MetalOculusScreenBounds(0, 0, 1920, 1080)],
            defaultWidth: 1760,
            defaultHeight: 960);

        Assert.True(placement.UseDefaultPlacement);
        Assert.False(placement.IsMaximized);
        Assert.Equal(new MetalOculusWindowBounds(0, 0, 1760, 960), placement.Bounds);
    }

    [Fact]
    public void Capture_records_maximized_without_recording_minimized()
    {
        var captured = MetalOculusWindowPlacement.Capture(
            new MetalOculusWindowBounds(10, 20, 1200, 800),
            MetalOculusWindowShowState.Maximized);

        Assert.NotNull(captured);
        Assert.True(captured.IsMaximized);
        Assert.Equal(10, captured.X);
        Assert.Equal(20, captured.Y);
        Assert.Equal(1200, captured.Width);
        Assert.Equal(800, captured.Height);
    }

    [Fact]
    public void Capture_returns_null_when_window_is_minimized()
    {
        var captured = MetalOculusWindowPlacement.Capture(
            new MetalOculusWindowBounds(-32000, -32000, 160, 30),
            MetalOculusWindowShowState.Minimized);

        Assert.Null(captured);
    }
}
