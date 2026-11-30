using Avalonia.Media;
using RossWright.MetalOculus.Avalonia;
using Xunit;

namespace RossWright.MetalOculus.Avalonia.Tests;

public sealed class MetalOculusColorPickerTests
{
    [Theory]
    [InlineData("#7C484C", 0x7C, 0x48, 0x4C)]
    [InlineData("F2464C", 0xF2, 0x46, 0x4C)]
    public void TryParseHex_AcceptsRgb(string text, byte r, byte g, byte b)
    {
        Assert.True(MetalOculusColorPicker.TryParseHex(text, out var color));
        Assert.Equal(r, color.R);
        Assert.Equal(g, color.G);
        Assert.Equal(b, color.B);
    }

    [Fact]
    public void ToHex_FormatsRgb()
    {
        Assert.Equal("#F2464C", MetalOculusColorPicker.ToHex(Color.FromRgb(0xF2, 0x46, 0x4C)));
    }
}
