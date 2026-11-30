using Avalonia.Media;
using RossWright.Dodalu.App.Views;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class BoardColorPaletteTests
{
    [Theory]
    [InlineData("#ffd54f")] // amber
    [InlineData("#aed581")] // light green
    [InlineData("#e57373")] // light red
    [InlineData("#64b5f6")] // light blue
    [InlineData("#81c784")] // green
    [InlineData("#ffb74d")] // orange
    public void PrefersDarkInk_ForPastelTagSwatches(string hex)
    {
        Assert.True(Color.TryParse(hex, out var color));
        Assert.True(BoardColorPalette.PrefersDarkInk(color));
    }

    [Theory]
    [InlineData("#121418")]
    [InlineData("#1e3a5f")]
    [InlineData("#2b3340")]
    [InlineData("#6b3a3a")]
    public void PrefersLightInk_ForDarkBoardSwatches(string hex)
    {
        Assert.True(Color.TryParse(hex, out var color));
        Assert.False(BoardColorPalette.PrefersDarkInk(color));
    }

    [Fact]
    public void ContrastingInk_UsesDarkOnDefaultTagColor()
    {
        var ink = BoardColorPalette.ContrastingInk(TagColorPalette.Default);
        Assert.True(ink is SolidColorBrush brush && brush.Color.R < 40);
    }

    [Fact]
    public void ContrastingInk_UsesLightOnDarkColumnSwatch()
    {
        var ink = BoardColorPalette.ContrastingInk("#2b3340");
        Assert.True(ink is SolidColorBrush brush && brush.Color.R > 200);
    }

    [Fact]
    public void ContrastingMutedInk_UsesLightMutedOnDarkColumn()
    {
        var ink = BoardColorPalette.ContrastingMutedInk("#2b3340");
        Assert.True(ink is SolidColorBrush brush && brush.Color.R > 150);
    }

    [Fact]
    public void BlendOver_MixesColumnOntoBoard()
    {
        var face = BoardColorPalette.BlendOver(
            Color.Parse("#00ff00"),
            Color.Parse("#000000"),
            foregroundOpacity: 0.5);
        Assert.Equal(0, face.R);
        Assert.InRange(face.G, 120, 140);
        Assert.Equal(0, face.B);
    }

    [Fact]
    public void ContrastingInk_OnBlendedBrightGreen_PrefersDark()
    {
        var face = BoardColorPalette.BlendOver(
            Color.Parse("#aed581"),
            Color.Parse("#111418"),
            foregroundOpacity: 0.81);
        Assert.True(BoardColorPalette.PrefersDarkInk(face));
        var ink = BoardColorPalette.ContrastingInk(face);
        Assert.True(ink is SolidColorBrush brush && brush.Color.R < 40);
    }

    [Fact]
    public void ForTheme_light_includes_white_dark_includes_near_black()
    {
        Assert.Contains("#ffffff", BoardColorPalette.ForTheme(dark: false), StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("#ffffff", BoardColorPalette.ForTheme(dark: true), StringComparer.OrdinalIgnoreCase);
        Assert.Contains("#121418", BoardColorPalette.ForTheme(dark: true), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(16, BoardColorPalette.LightSwatches.Length);
        Assert.Equal(16, BoardColorPalette.DarkSwatches.Length);
    }

    [Fact]
    public void ForTheme_keeps_the_same_hue_slots_across_themes()
    {
        Assert.Equal(BoardColorPalette.DarkSwatches.Length, BoardColorPalette.LightSwatches.Length);
        Assert.Equal("#ffffff", BoardColorPalette.LightSwatches[0], StringComparer.OrdinalIgnoreCase);
        Assert.Equal("#121418", BoardColorPalette.DarkSwatches[0], StringComparer.OrdinalIgnoreCase);
    }
}
