using Avalonia.Media;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Brand accents sampled from art (logo face/antenna yellow).
/// </summary>
public static class DodaluBrand
{
    /// <summary>Warm yellow from <c>art/logo.png</c> face accents.</summary>
    public const string AccentYellow = BoardAppearance.DefaultSelectionColor;

    public static IBrush AccentYellowBrush { get; } =
        new SolidColorBrush(Color.Parse(AccentYellow));
}
