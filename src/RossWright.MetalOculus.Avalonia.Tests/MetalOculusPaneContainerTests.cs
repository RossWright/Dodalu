using Avalonia.Controls;
using Avalonia.Media;
using RossWright.MetalOculus.Avalonia;
using Xunit;

namespace RossWright.MetalOculus.Avalonia.Tests;

public sealed class MetalOculusPaneContainerTests
{
    [Fact]
    public void ConfigurePanes_creates_splitters_and_lays_out_declared_panes()
    {
        var container = new MetalOculusPaneContainer();
        var center = new ContentControl();
        var inspector = new MetalOculusPane
        {
            PaneId = "inspector",
            Order = 0,
            DefaultPlacement = DockablePanePlacement.Right,
            DefaultRightDockWidth = 420,
            IsOpen = true
        };

        container.Children.Add(center);
        container.Children.Add(inspector);

        container.ConfigurePanes();

        Assert.Equal(3, container.ColumnDefinitions.Count);
        Assert.Equal(0, Grid.GetColumn(center));
        Assert.Equal(2, Grid.GetColumn(inspector));
        Assert.Equal(2, container.Children.OfType<GridSplitter>().Count());
    }

    [Fact]
    public void ConfigurePanes_applies_component_defaults_to_owned_state()
    {
        var container = new MetalOculusPaneContainer();
        var pane = new MetalOculusPane
        {
            DefaultPlacement = DockablePanePlacement.Left,
            DefaultLeftDockWidth = 444,
            DefaultRightDockWidth = 555,
            DefaultFloatingWidth = 777,
            DefaultFloatingHeight = 888,
            MinimumDockWidth = 333,
            MinimumFloatingSize = 222
        };

        container.Children.Add(new ContentControl());
        container.Children.Add(pane);

        container.ConfigurePanes();

        Assert.Equal(DockablePanePlacement.Left, pane.State.Placement);
        Assert.Equal(444, pane.State.LeftWidth);
        Assert.Equal(555, pane.State.RightWidth);
        Assert.Equal(777, pane.State.FloatingWidth);
        Assert.Equal(888, pane.State.FloatingHeight);
        Assert.Equal(333, pane.State.MinimumDockWidth);
        Assert.Equal(222, pane.State.MinimumFloatingSize);
    }

    [Fact]
    public void Pane_hosts_declared_content_inside_generated_chrome()
    {
        var content = new TextBlock
        {
            Text = "Details"
        };
        var pane = new MetalOculusPane
        {
            Title = "Inspector",
            PaneContent = content
        };

        Assert.Equal("Inspector", pane.TitleText);
        Assert.Same(content, pane.PaneContent);
        Assert.NotNull(pane.GeneratedChrome);
    }

    [Fact]
    public void IsTitleLink_applies_link_chrome_to_the_pane_title()
    {
        var pane = new MetalOculusPane
        {
            Title = "Card Document"
        };

        Assert.Null(pane.TitleCursor);
        Assert.Null(pane.TitleTextDecorations);

        pane.IsTitleLink = true;

        Assert.Same(TextDecorations.Underline, pane.TitleTextDecorations);

        pane.IsTitleLink = false;

        Assert.Null(pane.TitleCursor);
        Assert.Null(pane.TitleTextDecorations);
    }

    [Fact]
    public void Container_dock_commands_update_placement_and_command_visibility()
    {
        var container = new MetalOculusPaneContainer();
        var center = new ContentControl();
        var pane = new MetalOculusPane
        {
            PaneId = "side-pane",
            IsOpen = true,
            DefaultPlacement = DockablePanePlacement.Right
        };

        container.Children.Add(center);
        container.Children.Add(pane);
        container.ConfigurePanes();

        container.DockLeft(pane);

        Assert.Equal(DockablePanePlacement.Left, pane.State.Placement);
        Assert.False(pane.DockLeftButtonIsVisible);
        Assert.True(pane.DockRightButtonIsVisible);
        Assert.True(pane.FloatButtonIsVisible);
    }

    [Fact]
    public void Pane_show_opens_and_places_docked_pane_without_app_bookkeeping()
    {
        var container = new MetalOculusPaneContainer();
        var center = new ContentControl();
        var pane = new MetalOculusPane
        {
            PaneId = "inspector",
            DefaultPlacement = DockablePanePlacement.Right,
            DefaultRightDockWidth = 460
        };

        container.Children.Add(center);
        container.Children.Add(pane);
        container.ConfigurePanes();

        pane.Show();

        Assert.True(pane.IsOpen);
        Assert.True(pane.State.IsOpen);
        Assert.True(pane.IsVisible);
        Assert.Equal(DockablePanePlacement.Right, pane.State.Placement);
        Assert.Equal(2, Grid.GetColumn(pane));
        Assert.Equal(460, container.ColumnDefinitions[2].Width.Value);
    }

    [Fact]
    public void Setting_IsOpen_true_after_registration_shows_the_pane()
    {
        var container = new MetalOculusPaneContainer();
        var pane = new MetalOculusPane
        {
            DefaultPlacement = DockablePanePlacement.Right,
            DefaultRightDockWidth = 430
        };

        container.Children.Add(new ContentControl());
        container.Children.Add(pane);
        container.ConfigurePanes();

        pane.IsOpen = true;

        Assert.True(pane.State.IsOpen);
        Assert.True(pane.IsVisible);
        Assert.Equal(2, Grid.GetColumn(pane));
        Assert.Equal(430, container.ColumnDefinitions[2].Width.Value);
    }

    [Fact]
    public void Pane_close_sets_IsOpen_false_for_two_way_binding_sources()
    {
        var container = new MetalOculusPaneContainer();
        var pane = new MetalOculusPane
        {
            IsOpen = true
        };

        container.Children.Add(new ContentControl());
        container.Children.Add(pane);
        container.ConfigurePanes();

        pane.Close();

        Assert.False(pane.IsOpen);
        Assert.False(pane.State.IsOpen);
        Assert.False(pane.IsVisible);
    }

    [Fact]
    public void Closing_last_docked_pane_resets_hidden_child_grid_columns()
    {
        var container = new MetalOculusPaneContainer();
        var center = new ContentControl();
        var side = new MetalOculusPane
        {
            PaneId = "side-pane",
            IsOpen = true,
            Order = 0,
            DefaultPlacement = DockablePanePlacement.Right
        };
        var document = new MetalOculusPane
        {
            PaneId = "document",
            IsOpen = true,
            Order = 1,
            DefaultPlacement = DockablePanePlacement.Right
        };

        container.Children.Add(center);
        container.Children.Add(side);
        container.Children.Add(document);
        container.ConfigurePanes();

        side.Close();
        document.Close();

        Assert.Single(container.ColumnDefinitions);
        foreach (var child in container.Children.OfType<Control>())
        {
            Assert.InRange(Grid.GetColumn(child), 0, container.ColumnDefinitions.Count - 1);
        }
    }

    [Fact]
    public async Task HasNativeHostedContent_prepares_inside_show_async()
    {
        var container = new MetalOculusPaneContainer();
        var pane = new MetalOculusPane
        {
            HasNativeHostedContent = true,
            DefaultPlacement = DockablePanePlacement.Right
        };

        container.Children.Add(new ContentControl());
        container.Children.Add(pane);
        container.ConfigurePanes();

        await pane.ShowAsync();

        Assert.True(pane.IsOpen);
        Assert.True(pane.State.IsOpen);
        Assert.True(pane.IsVisible);
    }

    [Fact]
    public void ShowCloseButton_false_hides_close_button_without_preventing_programmatic_close()
    {
        var container = new MetalOculusPaneContainer();
        var pane = new MetalOculusPane
        {
            IsOpen = true,
            ShowCloseButton = false
        };

        container.Children.Add(new ContentControl());
        container.Children.Add(pane);
        container.ConfigurePanes();

        Assert.False(pane.CloseButtonIsVisible);

        pane.Close();

        Assert.False(pane.IsOpen);
        Assert.False(pane.State.IsOpen);
    }

    [Fact]
    public void Pane_show_supports_static_declared_content()
    {
        var container = new MetalOculusPaneContainer();
        var content = new TextBlock
        {
            Text = "Static inspector"
        };
        var pane = new MetalOculusPane
        {
            Title = "Inspector",
            PaneContent = content
        };

        container.Children.Add(new ContentControl());
        container.Children.Add(pane);
        container.ConfigurePanes();

        pane.Show();

        Assert.Same(content, pane.PaneContent);
        Assert.True(pane.IsOpen);
        Assert.True(pane.IsVisible);
    }

    [Fact]
    public void CaptureLayout_returns_captured_state_snapshot()
    {
        var container = new MetalOculusPaneContainer();
        var pane = new MetalOculusPane
        {
            DefaultPlacement = DockablePanePlacement.Right,
            DefaultRightDockWidth = 420,
            IsOpen = true
        };

        container.Children.Add(new ContentControl());
        container.Children.Add(pane);
        container.ConfigurePanes();
        container.ColumnDefinitions[2].Width = new GridLength(777);

        var captured = pane.CaptureLayout();

        Assert.NotSame(pane.State, captured);
        Assert.Equal(777, captured.RightWidth);
        Assert.Equal(DockablePanePlacement.Right, captured.Placement);
    }

    [Fact]
    public void RestoreLayout_applies_captured_state_without_property_by_property_restore()
    {
        var container = new MetalOculusPaneContainer();
        var pane = new MetalOculusPane();

        container.Children.Add(new ContentControl());
        container.Children.Add(pane);
        container.ConfigurePanes();

        pane.RestoreLayout(new DockablePaneState
        {
            IsOpen = true,
            Placement = DockablePanePlacement.Left,
            LeftWidth = 512,
            RightWidth = 900,
            FloatingX = 10,
            FloatingY = 20,
            FloatingWidth = 700,
            FloatingHeight = 600,
            MinimumDockWidth = 300,
            FallbackDockWidth = 400,
            MinimumFloatingSize = 250,
            FallbackFloatingWidth = 500,
            FallbackFloatingHeight = 550
        });

        Assert.True(pane.IsOpen);
        Assert.Equal(DockablePanePlacement.Left, pane.State.Placement);
        Assert.Equal(512, pane.State.LeftWidth);
        Assert.Equal(0, Grid.GetColumn(pane));
    }

    [Fact]
    public void RestoreLayout_normalizes_incoming_sizes_against_component_defaults()
    {
        var container = new MetalOculusPaneContainer();
        var pane = new MetalOculusPane
        {
            DefaultPlacement = DockablePanePlacement.Right,
            DefaultLeftDockWidth = 410,
            DefaultRightDockWidth = 420,
            DefaultFloatingWidth = 620,
            DefaultFloatingHeight = 760,
            MinimumDockWidth = 320,
            MinimumFloatingSize = 300
        };

        container.Children.Add(new ContentControl());
        container.Children.Add(pane);
        container.ConfigurePanes();

        pane.RestoreLayout(new DockablePaneState
        {
            IsOpen = true,
            Placement = DockablePanePlacement.Right,
            LeftWidth = 12,
            RightWidth = double.NaN,
            FloatingX = double.PositiveInfinity,
            FloatingY = double.NegativeInfinity,
            FloatingWidth = 100,
            FloatingHeight = double.NaN,
            MinimumDockWidth = 1,
            FallbackDockWidth = 2,
            MinimumFloatingSize = 3,
            FallbackFloatingWidth = 4,
            FallbackFloatingHeight = 5
        });

        Assert.Equal(410, pane.State.LeftWidth);
        Assert.Equal(420, pane.State.RightWidth);
        Assert.Null(pane.State.FloatingX);
        Assert.Null(pane.State.FloatingY);
        Assert.Equal(620, pane.State.FloatingWidth);
        Assert.Equal(760, pane.State.FloatingHeight);
        Assert.Equal(320, pane.State.MinimumDockWidth);
        Assert.Equal(420, pane.State.FallbackDockWidth);
        Assert.Equal(300, pane.State.MinimumFloatingSize);
        Assert.Equal(620, pane.State.FallbackFloatingWidth);
        Assert.Equal(760, pane.State.FallbackFloatingHeight);
    }
}
