using Avalonia.Controls;
using Avalonia.Media;
using RossWright.MetalOculus.Avalonia;
using Xunit;

namespace RossWright.MetalOculus.Avalonia.Tests;

public sealed class DockableFloatingPaneHostTests
{
    [Fact]
    public void BoundsFromState_rounds_position_and_uses_floating_size()
    {
        var state = new DockablePaneState
        {
            FloatingX = 12.4,
            FloatingY = 45.6,
            FloatingWidth = 700,
            FloatingHeight = 500
        };

        var bounds = DockableFloatingPaneHost.BoundsFromState(state);

        Assert.Equal(700, bounds.Width);
        Assert.Equal(500, bounds.Height);
        Assert.Equal(12, bounds.X);
        Assert.Equal(46, bounds.Y);
    }

    [Fact]
    public void CaptureBounds_updates_state_from_values()
    {
        var state = new DockablePaneState
        {
            MinimumFloatingSize = 320,
            FallbackFloatingWidth = 520,
            FallbackFloatingHeight = 760
        };

        DockableFloatingPaneHost.CaptureBounds(state, x: 33, y: 44, width: 900, height: 640);

        Assert.Equal(33, state.FloatingX);
        Assert.Equal(44, state.FloatingY);
        Assert.Equal(900, state.FloatingWidth);
        Assert.Equal(640, state.FloatingHeight);
    }

    [Fact]
    public void AttachContent_creates_root_frame_and_detach_releases_panel()
    {
        var panel = new Border();
        var host = new DockableFloatingPaneHost(panel, new DockablePaneState());

        var root = host.AttachContent(Brushes.Black);

        var frame = Assert.IsType<Border>(Assert.Single(root.Children));
        Assert.Same(panel, frame.Child);

        host.DetachContent();

        Assert.Null(frame.Child);
    }

    [Fact]
    public void AttachContent_detaches_panel_from_existing_panel_parent()
    {
        var workspace = new Grid();
        var panel = new Border();
        workspace.Children.Add(panel);
        var host = new DockableFloatingPaneHost(panel, new DockablePaneState());

        var root = host.AttachContent(Brushes.Black);

        var frame = Assert.IsType<Border>(Assert.Single(root.Children));
        Assert.Same(panel, frame.Child);
        Assert.DoesNotContain(panel, workspace.Children);
    }
}
