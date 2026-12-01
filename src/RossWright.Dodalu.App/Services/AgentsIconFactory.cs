using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Shared agents toolbar glyph for inline text and buttons.
/// Uses a direct Image source so InlineUIContainer rendering stays visible.
/// </summary>
public static class AgentsIconFactory
{
    private static readonly Uri LogoPng = new("avares://Dodalu/Assets/logo.png");

    public static Control Create(double size, ThemeVariant? themeVariant = null)
    {
        _ = themeVariant;
        var bitmap = new Bitmap(AssetLoader.Open(LogoPng));
        return new Image
        {
            Width = size,
            Height = size,
            Margin = new Thickness(2, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Stretch = Stretch.Uniform,
            Source = bitmap
        };
    }
}
