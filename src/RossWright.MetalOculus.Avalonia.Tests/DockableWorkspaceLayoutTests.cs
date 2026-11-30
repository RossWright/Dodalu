using Avalonia.Controls;
using RossWright.MetalOculus.Avalonia;
using Xunit;

namespace RossWright.MetalOculus.Avalonia.Tests;

public sealed class DockableWorkspaceLayoutTests
{
    [Fact]
    public void Apply_places_left_panes_in_order_and_right_panes_in_reverse_order()
    {
        var grid = new Grid();
        var center = new ContentControl();
        var side = CreatePane("side-pane", order: 0, DockablePanePlacement.Left, leftWidth: 380, rightWidth: 390);
        var document = CreatePane("document", order: 1, DockablePanePlacement.Left, leftWidth: 640, rightWidth: 650);

        DockableWorkspaceLayout.Apply(grid, center, [side, document]);

        Assert.Equal(5, grid.ColumnDefinitions.Count);
        Assert.Equal(0, Grid.GetColumn(side.Panel));
        Assert.Equal(2, Grid.GetColumn(document.Panel));
        Assert.Equal(4, Grid.GetColumn(center));

        side.State.Placement = DockablePanePlacement.Right;
        document.State.Placement = DockablePanePlacement.Right;

        DockableWorkspaceLayout.Apply(grid, center, [side, document]);

        Assert.Equal(0, Grid.GetColumn(center));
        Assert.Equal(2, Grid.GetColumn(document.Panel));
        Assert.Equal(4, Grid.GetColumn(side.Panel));
    }

    [Fact]
    public void CaptureDockedWidths_reads_the_current_grid_column_widths()
    {
        var grid = new Grid();
        var center = new ContentControl();
        var side = CreatePane("side-pane", order: 0, DockablePanePlacement.Left, leftWidth: 380, rightWidth: 390);
        var document = CreatePane("document", order: 1, DockablePanePlacement.Right, leftWidth: 640, rightWidth: 650);

        DockableWorkspaceLayout.Apply(grid, center, [side, document]);
        grid.ColumnDefinitions[0].Width = new GridLength(444);
        grid.ColumnDefinitions[4].Width = new GridLength(777);

        DockableWorkspaceLayout.CaptureDockedWidths(grid, [side, document]);

        Assert.Equal(444, side.State.LeftWidth);
        Assert.Equal(777, document.State.RightWidth);
    }

    [Fact]
    public void CaptureDockedWidths_updates_right_pane_width_after_splitter_resize()
    {
        var grid = new Grid();
        var center = new ContentControl();
        var side = CreatePane("side-pane", order: 0, DockablePanePlacement.Right, leftWidth: 380, rightWidth: 380);

        DockableWorkspaceLayout.Apply(grid, center, [side]);
        grid.ColumnDefinitions[2].Width = new GridLength(980);

        DockableWorkspaceLayout.CaptureDockedWidths(grid, [side]);

        Assert.Equal(980, side.State.RightWidth);
        Assert.Equal(380, side.State.LeftWidth);
    }

    [Fact]
    public void ResizeDockedPaneFromSplitterDrag_changes_right_pane_without_resizing_inner_right_neighbor()
    {
        var grid = new Grid();
        var center = new ContentControl();
        var side = CreatePane("side-pane", order: 0, DockablePanePlacement.Right, leftWidth: 380, rightWidth: 380);
        var document = CreatePane("document", order: 1, DockablePanePlacement.Right, leftWidth: 640, rightWidth: 640);

        DockableWorkspaceLayout.Apply(grid, center, [side, document]);

        DockableWorkspaceLayout.ResizeDockedPaneFromSplitterDrag(grid, side, horizontalDelta: -120);

        Assert.Equal(640, grid.ColumnDefinitions[2].Width.Value);
        Assert.Equal(500, grid.ColumnDefinitions[4].Width.Value);
    }

    [Fact]
    public void ResizeDockedPaneFromSplitterDrag_clamps_to_pane_minimum_width()
    {
        var grid = new Grid();
        var center = new ContentControl();
        var side = CreatePane("side-pane", order: 0, DockablePanePlacement.Right, leftWidth: 380, rightWidth: 380);

        DockableWorkspaceLayout.Apply(grid, center, [side]);

        DockableWorkspaceLayout.ResizeDockedPaneFromSplitterDrag(grid, side, horizontalDelta: 400);

        Assert.Equal(320, grid.ColumnDefinitions[2].Width.Value);
    }

    [Fact]
    public void Apply_scales_oversized_right_panes_to_fit_the_workspace()
    {
        var grid = new Grid
        {
            Width = 1200
        };
        var center = new ContentControl();
        var side = CreatePane("side-pane", order: 0, DockablePanePlacement.Right, leftWidth: 380, rightWidth: 900);
        var document = CreatePane("document", order: 1, DockablePanePlacement.Right, leftWidth: 640, rightWidth: 700);

        DockableWorkspaceLayout.Apply(grid, center, [side, document]);

        var fixedWidth = grid.ColumnDefinitions
            .Where(column => column.Width.IsAbsolute)
            .Sum(column => column.Width.Value);

        Assert.True(fixedWidth <= 1200);
        Assert.True(grid.ColumnDefinitions[2].Width.Value < 700);
        Assert.True(grid.ColumnDefinitions[4].Width.Value < 900);
    }

    [Fact]
    public void Apply_clips_center_and_panes_inside_their_columns()
    {
        var grid = new Grid();
        var center = new ContentControl
        {
            MinWidth = 900
        };
        var side = CreatePane("side-pane", order: 0, DockablePanePlacement.Right, leftWidth: 380, rightWidth: 380);
        var document = CreatePane("document", order: 1, DockablePanePlacement.Right, leftWidth: 640, rightWidth: 640);

        DockableWorkspaceLayout.Apply(grid, center, [side, document]);

        Assert.Equal(0, center.MinWidth);
        Assert.True(center.ClipToBounds);
        Assert.True(side.Panel.ClipToBounds);
        Assert.True(document.Panel.ClipToBounds);
    }

    [Fact]
    public void Apply_layers_splitters_above_panes_and_panes_above_center()
    {
        var grid = new Grid();
        var center = new ContentControl();
        var side = CreatePane("side-pane", order: 0, DockablePanePlacement.Right, leftWidth: 380, rightWidth: 380);
        var document = CreatePane("document", order: 1, DockablePanePlacement.Right, leftWidth: 640, rightWidth: 640);

        DockableWorkspaceLayout.Apply(grid, center, [side, document]);

        Assert.True(center.ZIndex < side.Panel.ZIndex);
        Assert.True(center.ZIndex < document.Panel.ZIndex);
        Assert.True(side.Panel.ZIndex < side.RightSplitter.ZIndex);
        Assert.True(document.Panel.ZIndex < document.RightSplitter.ZIndex);
    }

    private static DockableWorkspacePane CreatePane(
        string id,
        int order,
        DockablePanePlacement placement,
        double leftWidth,
        double rightWidth)
    {
        return new DockableWorkspacePane(
            id,
            order,
            new Border(),
            new GridSplitter(),
            new GridSplitter(),
            new DockablePaneState
            {
                IsOpen = true,
                Placement = placement,
                LeftWidth = leftWidth,
                RightWidth = rightWidth,
                MinimumDockWidth = 320,
                FallbackDockWidth = leftWidth
            });
    }
}
