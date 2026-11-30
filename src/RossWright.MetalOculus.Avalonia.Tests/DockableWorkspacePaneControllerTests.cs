using Avalonia.Controls;
using RossWright.MetalOculus.Avalonia;
using Xunit;

namespace RossWright.MetalOculus.Avalonia.Tests;

public sealed class DockableWorkspacePaneControllerTests
{
    [Fact]
    public void CommandState_hides_all_commands_when_closed()
    {
        var state = new DockablePaneState
        {
            Placement = DockablePanePlacement.Floating
        };

        var commands = DockablePaneCommandState.From(state, isOpen: false);

        Assert.False(commands.DockLeftVisible);
        Assert.False(commands.DockRightVisible);
        Assert.False(commands.FloatVisible);
        Assert.False(commands.CloseVisible);
        Assert.False(commands.PanelVisible);
    }

    [Theory]
    [InlineData(DockablePanePlacement.Left, false, true, true)]
    [InlineData(DockablePanePlacement.Right, true, false, true)]
    [InlineData(DockablePanePlacement.Floating, true, true, false)]
    public void CommandState_matches_current_placement(
        DockablePanePlacement placement,
        bool dockLeftVisible,
        bool dockRightVisible,
        bool floatVisible)
    {
        var state = new DockablePaneState
        {
            Placement = placement
        };

        var commands = DockablePaneCommandState.From(state, isOpen: true);

        Assert.Equal(dockLeftVisible, commands.DockLeftVisible);
        Assert.Equal(dockRightVisible, commands.DockRightVisible);
        Assert.Equal(floatVisible, commands.FloatVisible);
        Assert.True(commands.CloseVisible);
        Assert.True(commands.PanelVisible);
    }

    [Fact]
    public void DockLeft_moves_pane_into_workspace_and_updates_layout()
    {
        var workspace = new Grid();
        var center = new Border();
        var panel = new Border();
        var state = new DockablePaneState
        {
            Placement = DockablePanePlacement.Floating,
            IsOpen = true
        };
        var pane = new DockableWorkspacePane(
            "test",
            order: 0,
            panel,
            new GridSplitter(),
            new GridSplitter(),
            state);
        var controller = new DockableWorkspacePaneController(
            workspace,
            center,
            pane,
            [pane],
            new DockableFloatingPaneHost(panel, state));

        controller.DockLeft(isOpen: true);

        Assert.Equal(DockablePanePlacement.Left, state.Placement);
        Assert.Contains(panel, workspace.Children);
        Assert.True(panel.IsVisible);
        Assert.Equal(3, workspace.ColumnDefinitions.Count);
    }

    [Fact]
    public void CommandControls_apply_state_to_buttons_and_panel()
    {
        var dockLeft = new Button();
        var dockRight = new Button();
        var floating = new Button();
        var close = new Button();
        var panel = new Border();
        var controls = new DockablePaneCommandControls(dockLeft, dockRight, floating, close, panel);

        controls.Apply(new DockablePaneCommandState(
            DockLeftVisible: true,
            DockRightVisible: false,
            FloatVisible: true,
            CloseVisible: false,
            PanelVisible: true));

        Assert.True(dockLeft.IsVisible);
        Assert.False(dockRight.IsVisible);
        Assert.True(floating.IsVisible);
        Assert.False(close.IsVisible);
        Assert.True(panel.IsVisible);
    }
}
