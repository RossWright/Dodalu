using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

/// <summary>Lightweight miniature board paint for Boards-page tiles.</summary>
public sealed class BoardThumbnailControl : Control
{
    private DodaluState? _state;
    private Bitmap? _wallpaper;
    private string _backgroundColor = "#1b1f24";

    public void SetBoard(DodaluState? state, Bitmap? wallpaper, string? backgroundColor)
    {
        _state = state;
        _wallpaper = wallpaper;
        _backgroundColor = string.IsNullOrWhiteSpace(backgroundColor) ? "#1b1f24" : backgroundColor!;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        var bg = ParseBrush(_backgroundColor, Colors.Black);
        context.FillRectangle(bg, bounds);

        if (_wallpaper is not null)
        {
            try
            {
                var dest = ComputeCoverRect(bounds, _wallpaper.PixelSize);
                context.DrawImage(_wallpaper, new Rect(_wallpaper.Size), dest);
            }
            catch
            {
                // Ignore decode/draw failures; solid fill remains.
            }
        }

        // Soften the snapshot for overlay contrast.
        context.FillRectangle(
            new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)),
            bounds);

        if (_state is null)
        {
            return;
        }

        var stages = _state.Stages
            .OrderBy(stage => stage.Index)
            .Take(6)
            .ToArray();
        if (stages.Length == 0)
        {
            return;
        }

        var pad = Math.Max(10, bounds.Width * 0.06);
        var gap = Math.Max(6, bounds.Width * 0.02);
        var available = bounds.Width - (pad * 2) - (gap * (stages.Length - 1));
        var colWidth = available / stages.Length;
        var colTop = pad + 8;
        var colHeight = bounds.Height - pad - colTop;

        for (var i = 0; i < stages.Length; i++)
        {
            var stage = stages[i];
            var x = pad + (i * (colWidth + gap));
            var colRect = new Rect(x, colTop, colWidth, colHeight);
            var colBrush = ParseBrush(stage.BackgroundColor, Color.Parse("#2b3340"));
            context.FillRectangle(colBrush, colRect, (float)6);

            var cards = _state.Cards
                .Where(card =>
                    !card.IsArchived
                    && string.Equals(card.StageId, stage.Id, StringComparison.OrdinalIgnoreCase))
                .OrderBy(card => card.Index)
                .Take(5)
                .ToArray();

            var cardPad = Math.Max(4, colWidth * 0.1);
            var cardHeight = Math.Max(10, colHeight * 0.12);
            var cardGap = Math.Max(3, cardHeight * 0.25);
            var y = colTop + cardPad;
            foreach (var _ in cards)
            {
                if (y + cardHeight > colTop + colHeight - cardPad)
                {
                    break;
                }

                var cardRect = new Rect(
                    x + cardPad,
                    y,
                    Math.Max(4, colWidth - (cardPad * 2)),
                    cardHeight);
                context.FillRectangle(
                    new SolidColorBrush(Color.FromArgb(0xDD, 0xF7, 0xF9, 0xFC)),
                    cardRect,
                    (float)3);
                y += cardHeight + cardGap;
            }
        }
    }

    private static Rect ComputeCoverRect(Rect bounds, PixelSize source)
    {
        if (source.Width <= 0 || source.Height <= 0)
        {
            return bounds;
        }

        var scale = Math.Max(bounds.Width / source.Width, bounds.Height / source.Height);
        var width = source.Width * scale;
        var height = source.Height * scale;
        var x = bounds.X + ((bounds.Width - width) / 2);
        var y = bounds.Y + ((bounds.Height - height) / 2);
        return new Rect(x, y, width, height);
    }

    private static IBrush ParseBrush(string? hex, Color fallback)
    {
        if (!string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex, out var color))
        {
            return new SolidColorBrush(color);
        }

        return new SolidColorBrush(fallback);
    }
}
