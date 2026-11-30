using RossWright.Dodalu.App.Models;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class UiZoomLevelsTests : IDisposable
{
    public UiZoomLevelsTests()
    {
        UiZoomLevels.ConfigureRange(UiZoomLevels.DefaultMin, UiZoomLevels.DefaultMax);
    }

    public void Dispose()
    {
        UiZoomLevels.ConfigureRange(UiZoomLevels.DefaultMin, UiZoomLevels.DefaultMax);
    }

    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(1.02, 1.0)]
    [InlineData(1.03, 1.05)]
    [InlineData(1.5, 1.5)]
    [InlineData(2.0, 1.5)]
    [InlineData(0.25, 0.5)]
    [InlineData(0.2, 0.5)]
    [InlineData(0.5, 0.5)]
    [InlineData(3.0, 1.5)]
    [InlineData(double.NaN, 1.0)]
    public void Normalize_clamps_to_shipped_range(double input, double expected)
    {
        Assert.Equal(expected, UiZoomLevels.Normalize(input), precision: 3);
    }

    [Fact]
    public void ConfigureRange_allows_hacked_absolute_bounds()
    {
        UiZoomLevels.ConfigureRange(0.25, 2.0);
        Assert.Equal(0.25, UiZoomLevels.Min, precision: 3);
        Assert.Equal(2.0, UiZoomLevels.Max, precision: 3);
        Assert.Equal(0.25, UiZoomLevels.Normalize(0.2), precision: 3);
        Assert.Equal(2.0, UiZoomLevels.Normalize(3.0), precision: 3);
    }

    [Fact]
    public void StepUp_stops_at_max()
    {
        Assert.Equal(1.05, UiZoomLevels.StepUp(1.0), precision: 3);
        Assert.Equal(1.5, UiZoomLevels.StepUp(1.5), precision: 3);
        Assert.Equal(1.5, UiZoomLevels.StepUp(1.48), precision: 3);
    }

    [Fact]
    public void StepDown_stops_at_min()
    {
        Assert.Equal(0.5, UiZoomLevels.StepDown(0.5), precision: 3);
        Assert.Equal(0.95, UiZoomLevels.StepDown(1.0), precision: 3);
        Assert.Equal(1.45, UiZoomLevels.StepDown(1.5), precision: 3);
    }
}
