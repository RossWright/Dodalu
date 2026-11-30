using RossWright.MetalOculus.Avalonia;
using Xunit;

namespace RossWright.MetalOculus.Avalonia.Tests;

public sealed class DockablePaneStateTests
{
    [Fact]
    public void ParsePlacement_falls_back_to_requested_default()
    {
        Assert.Equal(DockablePanePlacement.Left, DockablePaneState.ParsePlacement(null, DockablePanePlacement.Left));
        Assert.Equal(DockablePanePlacement.Right, DockablePaneState.ParsePlacement("", DockablePanePlacement.Right));
        Assert.Equal(DockablePanePlacement.Floating, DockablePaneState.ParsePlacement("floating", DockablePanePlacement.Left));
    }

    [Fact]
    public void CaptureDockedWidth_updates_only_the_current_side()
    {
        var state = new DockablePaneState
        {
            Placement = DockablePanePlacement.Left,
            LeftWidth = 380,
            RightWidth = 420
        };

        state.CaptureDockedWidth(512, minimumWidth: 320, fallbackWidth: 380);

        Assert.Equal(512, state.LeftWidth);
        Assert.Equal(420, state.RightWidth);
    }

    [Fact]
    public void CaptureDockedWidth_ignores_floating_and_normalizes_too_small_values()
    {
        var state = new DockablePaneState
        {
            Placement = DockablePanePlacement.Right,
            LeftWidth = 380,
            RightWidth = 420
        };

        state.CaptureDockedWidth(100, minimumWidth: 320, fallbackWidth: 500);
        Assert.Equal(500, state.RightWidth);

        state.Placement = DockablePanePlacement.Floating;
        state.CaptureDockedWidth(700, minimumWidth: 320, fallbackWidth: 500);
        Assert.Equal(500, state.RightWidth);
    }

    [Fact]
    public void CaptureFloatingBounds_normalizes_size_and_preserves_position()
    {
        var state = new DockablePaneState();

        state.CaptureFloatingBounds(x: 12, y: 34, width: 100, height: 900, minimumSize: 320, fallbackWidth: 520, fallbackHeight: 760);

        Assert.Equal(12, state.FloatingX);
        Assert.Equal(34, state.FloatingY);
        Assert.Equal(520, state.FloatingWidth);
        Assert.Equal(900, state.FloatingHeight);
    }

    [Fact]
    public void FormatPlacement_round_trips_parse_values()
    {
        foreach (var placement in Enum.GetValues<DockablePanePlacement>())
        {
            Assert.Equal(placement, DockablePaneState.ParsePlacement(DockablePaneState.FormatPlacement(placement), DockablePanePlacement.Left));
        }
    }
}
