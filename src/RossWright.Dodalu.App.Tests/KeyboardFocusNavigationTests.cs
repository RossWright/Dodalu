using Avalonia;
using Avalonia.Input;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class KeyboardFocusNavigationTests
{
    [Fact]
    public void Arrow_right_picks_same_row_neighbor()
    {
        var rects = Grid2x2();

        Assert.Equal(1, KeyboardFocusNavigation.FindSpatialNeighborIndex(rects, 0, Key.Right));
        Assert.Equal(3, KeyboardFocusNavigation.FindSpatialNeighborIndex(rects, 2, Key.Right));
        Assert.Equal(-1, KeyboardFocusNavigation.FindSpatialNeighborIndex(rects, 1, Key.Right));
    }

    [Fact]
    public void Arrow_down_picks_same_column_neighbor()
    {
        var rects = Grid2x2();

        Assert.Equal(2, KeyboardFocusNavigation.FindSpatialNeighborIndex(rects, 0, Key.Down));
        Assert.Equal(3, KeyboardFocusNavigation.FindSpatialNeighborIndex(rects, 1, Key.Down));
        Assert.Equal(-1, KeyboardFocusNavigation.FindSpatialNeighborIndex(rects, 2, Key.Down));
    }

    [Fact]
    public void Arrow_left_and_up_invert_right_and_down()
    {
        var rects = Grid2x2();

        Assert.Equal(0, KeyboardFocusNavigation.FindSpatialNeighborIndex(rects, 1, Key.Left));
        Assert.Equal(1, KeyboardFocusNavigation.FindSpatialNeighborIndex(rects, 3, Key.Up));
    }

    private static IReadOnlyList<Rect> Grid2x2() =>
    [
        new(0, 0, 100, 80),
        new(120, 0, 100, 80),
        new(0, 100, 100, 80),
        new(120, 100, 100, 80)
    ];
}
