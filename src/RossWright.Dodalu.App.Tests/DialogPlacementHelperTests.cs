using Avalonia;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class DialogPlacementHelperTests
{
    [Fact]
    public void ComputeNearLauncherPosition_ShiftsLeftToKeepWindowEdgeMargin()
    {
        // Owner/window area: 0,0 1000x800. Launcher near the right edge.
        var clampArea = new PixelRect(0, 0, 1000, 800);
        var launcher = new PixelRect(960, 40, 40, 40);
        var dialogWidth = 420.0;
        var dialogHeight = 300.0;
        var margin = 50;

        var position = DialogPlacementHelper.ComputeNearLauncherPosition(
            launcher,
            dialogWidth,
            dialogHeight,
            clampArea,
            margin,
            gapBelowLauncherPx: 8);

        Assert.Equal(1000 - 420 - margin, position.X);
        Assert.True(position.X + dialogWidth <= 1000 - margin);
        Assert.Equal(40 + 40 + 8, position.Y);
    }

    [Fact]
    public void ComputeNearLauncherPosition_ShiftsDownToKeepTopMarginWhenNeeded()
    {
        var clampArea = new PixelRect(0, 0, 1000, 800);
        var launcher = new PixelRect(100, 10, 40, 20);

        var position = DialogPlacementHelper.ComputeNearLauncherPosition(
            launcher,
            dialogPixelWidth: 200,
            dialogPixelHeight: 700,
            clampArea,
            marginPx: 50,
            gapBelowLauncherPx: 8);

        // Preferred Y would be below launcher; clamped so bottom keeps 50px margin.
        Assert.Equal(800 - 700 - 50, position.Y);
    }

    [Fact]
    public void ComputeNearLauncherPosition_CentersUnderLauncherWhenSpaceAllows()
    {
        var clampArea = new PixelRect(0, 0, 1000, 800);
        var launcher = new PixelRect(480, 40, 40, 40);

        var position = DialogPlacementHelper.ComputeNearLauncherPosition(
            launcher,
            dialogPixelWidth: 200,
            dialogPixelHeight: 100,
            clampArea,
            marginPx: 50,
            gapBelowLauncherPx: 8);

        Assert.Equal(400, position.X); // 500 - 100
        Assert.Equal(88, position.Y);  // 80 + 8
    }
}
