using Avalonia;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class SoftModalPlacementTests
{
    [Fact]
    public void LogicalPopupBudget_At150Percent_ScalesWindowRoom()
    {
        var (maxW, maxH) = LightDismissPopupHelper.LogicalPopupBudget(
            windowW: 1000,
            windowH: 800,
            minWidth: 240,
            minHeight: 80,
            zoom: 1.5);

        // EdgeMargin is 50 → usable 900×700; at 150% logical budget is 2/3.
        Assert.Equal(600, maxW);
        Assert.Equal(700d / 1.5, maxH, precision: 6);
    }

    [Fact]
    public void DecidePlacementSides_BottomCenterLauncher_OpensAbove()
    {
        var windowW = 1200d;
        var windowH = 800d;
        var launcher = new Rect(520, 720, 160, 48); // New Board-style footer button

        var sides = LightDismissPopupHelper.DecidePlacementSides(
            windowW,
            windowH,
            launcher,
            minWidth: 360,
            minHeight: 160);

        Assert.False(sides.OpenDown);
        Assert.True(sides.VerticalBudget >= 160);
    }

    [Fact]
    public void DecidePlacementSides_BottomLeftLauncher_OpensAboveAndRight()
    {
        var sides = LightDismissPopupHelper.DecidePlacementSides(
            windowW: 1000,
            windowH: 700,
            launcher: new Rect(40, 620, 120, 40),
            minWidth: 240,
            minHeight: 120);

        Assert.False(sides.OpenDown);
        Assert.True(sides.OpenRight);
    }

    [Fact]
    public void DecidePlacementSides_TopRightLauncher_OpensBelowAndLeft()
    {
        var sides = LightDismissPopupHelper.DecidePlacementSides(
            windowW: 1000,
            windowH: 700,
            launcher: new Rect(860, 40, 120, 40),
            minWidth: 240,
            minHeight: 120);

        Assert.True(sides.OpenDown);
        Assert.False(sides.OpenRight);
    }

    [Fact]
    public void DecidePlacementSides_TopEdgeLauncher_FlipsBelowWhenAboveCannotFitMinHeight()
    {
        // Center bias wants "above" (launcher in lower half) but above is only ~20px.
        var sides = LightDismissPopupHelper.DecidePlacementSides(
            windowW: 800,
            windowH: 600,
            launcher: new Rect(300, 70, 80, 40),
            minWidth: 200,
            minHeight: 180);

        // midY=90 is in the top half → prefer below; above has only 70-50-8=12px.
        Assert.True(sides.OpenDown);
        Assert.True(sides.VerticalBudget >= 180);
    }
}
