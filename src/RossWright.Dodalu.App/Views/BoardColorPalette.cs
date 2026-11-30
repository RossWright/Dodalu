using Avalonia.Media;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public static class BoardColorPalette
{
    /// <summary>
    /// Dark-theme board/column fills. Neutrals first (near-black → gray), then hue
    /// around the wheel (red → magenta).
    /// </summary>
    public static readonly string[] DarkSwatches =
    [
        "#121418", "#1c2128", "#2b3340", "#5a616c",
        "#6b3a3a", "#6b4a2e", "#6b5c2e", "#4a5a32",
        "#2e5a3c", "#2f4f4f", "#2a5558", "#1e3a5f",
        "#2a3358", "#4a3f5c", "#5a2e4a", "#5a2e5a"
    ];

    /// <summary>
    /// Light-theme board/column fills. Neutrals first (white → gray), then the same
    /// hue order as <see cref="DarkSwatches"/>.
    /// </summary>
    public static readonly string[] LightSwatches =
    [
        "#ffffff", "#f4f6f8", "#e2e8f0", "#c3cad4",
        "#f0c9c9", "#f0d0b8", "#eee4b0", "#dde8b8",
        "#c5e6cc", "#bfe0dc", "#b9dce6", "#c5daf0",
        "#c8d4f0", "#d4ccec", "#e4c8e4", "#ecc8d4"
    ];

    /// <summary>Dark-theme swatches. Prefer <see cref="ForTheme"/> at the UI.</summary>
    public static readonly string[] Swatches = DarkSwatches;

    public static IReadOnlyList<string> ForTheme(bool dark) =>
        dark ? DarkSwatches : LightSwatches;

    public static readonly string[] TagSwatches = TagColorPalette.Swatches;

    private static readonly IBrush DarkInk = new SolidColorBrush(Color.Parse("#1a1a1a"));
    private static readonly IBrush LightInk = new SolidColorBrush(Colors.White);
    private static readonly IBrush DarkMutedInk = new SolidColorBrush(Color.Parse("#3d4654"));
    private static readonly IBrush LightMutedInk = new SolidColorBrush(Color.Parse("#d7dee8"));

    public static string DisplayStageTitle(string? title)
    {
        return string.IsNullOrWhiteSpace(title) ? "(Untitled)" : title.Trim();
    }

    public static IBrush ContrastingInk(string? backgroundHex, string fallbackBackground = TagColorPalette.Default)
    {
        var brush = BrushOrFallback(backgroundHex, fallbackBackground);
        if (brush is not SolidColorBrush solid)
        {
            return LightInk;
        }

        return PrefersDarkInk(solid.Color) ? DarkInk : LightInk;
    }

    public static IBrush ContrastingInk(Color background) =>
        PrefersDarkInk(background) ? DarkInk : LightInk;

    public static string ContrastingInkHex(string? backgroundHex, string fallbackBackground = TagColorPalette.Default)
    {
        Color parsed;
        if (string.IsNullOrWhiteSpace(backgroundHex) || !Color.TryParse(backgroundHex.Trim(), out parsed))
        {
            parsed = Color.Parse(fallbackBackground);
        }

        return PrefersDarkInk(parsed) ? "#1a1a1a" : "#ffffff";
    }

    /// <summary>
    /// Softer ink for secondary labels/icons on a colored surface (e.g. grip).
    /// </summary>
    public static IBrush ContrastingMutedInk(
        string? backgroundHex,
        string fallbackBackground = TagColorPalette.Default)
    {
        var brush = BrushOrFallback(backgroundHex, fallbackBackground);
        if (brush is not SolidColorBrush solid)
        {
            return LightMutedInk;
        }

        return ContrastingMutedInk(solid.Color);
    }

    public static IBrush ContrastingMutedInk(Color background) =>
        PrefersDarkInk(background) ? DarkMutedInk : LightMutedInk;

    /// <summary>
    /// Composites <paramref name="foreground"/> over <paramref name="background"/> using
    /// <paramref name="foregroundOpacity"/> (column opacity over the board face).
    /// </summary>
    public static Color BlendOver(Color foreground, Color background, double foregroundOpacity)
    {
        var t = Math.Clamp(foregroundOpacity, 0.0, 1.0) * (foreground.A / 255.0);
        byte Mix(byte f, byte b) => (byte)Math.Clamp((int)Math.Round((f * t) + (b * (1 - t))), 0, 255);
        return Color.FromRgb(Mix(foreground.R, background.R), Mix(foreground.G, background.G), Mix(foreground.B, background.B));
    }

    /// <summary>
    /// A stroke that stays in the same hue as <paramref name="fill"/> but is dark
    /// enough (or light enough) to read on top of that fill.
    /// </summary>
    public static Color EmphasizedStroke(Color fill)
    {
        var toward = PrefersDarkInk(fill) ? Color.FromRgb(0, 0, 0) : Color.FromRgb(255, 255, 255);
        const double t = 0.38;
        byte Mix(byte from, byte to) =>
            (byte)Math.Clamp((int)Math.Round(from + ((to - from) * t)), 0, 255);
        return Color.FromRgb(Mix(fill.R, toward.R), Mix(fill.G, toward.G), Mix(fill.B, toward.B));
    }

    /// <summary>
    /// Chooses dark ink when it has higher contrast against the background than white ink.
    /// Uses WCAG relative luminance.
    /// </summary>
    public static bool PrefersDarkInk(Color background)
    {
        var luminance = RelativeLuminance(background);
        var contrastWithWhite = ContrastRatio(luminance, 1.0);
        var contrastWithBlack = ContrastRatio(luminance, 0.0);
        return contrastWithBlack >= contrastWithWhite;
    }

    public static double RelativeLuminance(Color color)
    {
        return (0.2126 * Linearize(color.R / 255.0))
               + (0.7152 * Linearize(color.G / 255.0))
               + (0.0722 * Linearize(color.B / 255.0));
    }

    private static double Linearize(double channel)
    {
        return channel <= 0.04045
            ? channel / 12.92
            : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }

    private static double ContrastRatio(double luminanceA, double luminanceB)
    {
        var lighter = Math.Max(luminanceA, luminanceB);
        var darker = Math.Min(luminanceA, luminanceB);
        return (lighter + 0.05) / (darker + 0.05);
    }

    public static IBrush BrushOrFallback(string? color, string fallback, double opacity = 1.0)
    {
        opacity = Math.Clamp(opacity, 0.0, 1.0);
        Color parsed;
        if (!string.IsNullOrWhiteSpace(color) && Color.TryParse(color.Trim(), out parsed))
        {
            // keep existing
        }
        else
        {
            parsed = Color.Parse(fallback);
        }

        var alpha = (byte)Math.Clamp((int)Math.Round(parsed.A * opacity), 0, 255);
        return new SolidColorBrush(Color.FromArgb(alpha, parsed.R, parsed.G, parsed.B));
    }

    public static string ToHex(Color color)
    {
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    public static bool TryParseHex(string? text, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text.Trim();
        if (!value.StartsWith('#'))
        {
            value = "#" + value;
        }

        return Color.TryParse(value, out color) && (value.Length == 7 || value.Length == 9);
    }
}
