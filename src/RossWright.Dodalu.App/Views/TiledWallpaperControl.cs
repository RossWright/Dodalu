using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Draws a bitmap edge-to-edge in a repeating grid. Avalonia ImageBrush TileMode
/// leaves gutters unless DestinationRect/Stretch are perfect; this avoids that.
/// Adjacent DrawImage rects can still show a 1px seam from subpixel rounding /
/// filtering — tiles overlap by 1 DIP and use nearest-neighbor sampling.
/// </summary>
public sealed class TiledWallpaperControl : Control
{
    /// <summary>Overlap so filtered/rounded tile edges cannot leave a hairline gap.</summary>
    private const double TileOverlapDip = 1;

    private Bitmap? _bitmap;

    public TiledWallpaperControl()
    {
        IsHitTestVisible = false;
        // Filtering across abutting tiles is the usual source of light hairline seams.
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        SizeChanged += (_, _) => InvalidateVisual();
    }

    public void SetBitmap(Bitmap? bitmap)
    {
        _bitmap = bitmap;
        IsVisible = bitmap is not null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_bitmap is null)
        {
            return;
        }

        var tileWidth = Math.Max(1, _bitmap.Size.Width);
        var tileHeight = Math.Max(1, _bitmap.Size.Height);
        var bounds = Bounds.Size;
        var source = new Rect(_bitmap.Size);
        var cols = Math.Max(1, (int)Math.Ceiling(bounds.Width / tileWidth));
        var rows = Math.Max(1, (int)Math.Ceiling(bounds.Height / tileHeight));

        for (var row = 0; row < rows; row++)
        {
            for (var col = 0; col < cols; col++)
            {
                var x = col * tileWidth;
                var y = row * tileHeight;
                // Slight overlap hides 1px gutters without shifting the pattern.
                context.DrawImage(
                    _bitmap,
                    source,
                    new Rect(x, y, tileWidth + TileOverlapDip, tileHeight + TileOverlapDip));
            }
        }
    }
}
