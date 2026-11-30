namespace RossWright.Dodalu.App.Models;

/// <summary>
/// Per-user UI zoom (browser-like). Scales board chrome so text stays readable
/// without packing more characters into the same card width.
/// </summary>
public static class UiZoomLevels
{
    /// <summary>Hard floor for hackable <c>uiZoomMin</c> in settings.json.</summary>
    public const double AbsoluteMin = 0.25;

    /// <summary>Hard ceiling for hackable <c>uiZoomMax</c> in settings.json.</summary>
    public const double AbsoluteMax = 2.0;

    /// <summary>Shipped default minimum zoom (50%).</summary>
    public const double DefaultMin = 0.5;

    /// <summary>Shipped default maximum zoom (150%).</summary>
    public const double DefaultMax = 1.5;

    public const double Step = 0.05;
    public const double Default = 1.0;

    private static double _min = DefaultMin;
    private static double _max = DefaultMax;

    public static double Min => _min;
    public static double Max => _max;

    /// <summary>
    /// Live zoom applied to the shell. Soft-modals read this so overlay popups
    /// match the board scale (overlay sits outside the window LayoutTransform).
    /// </summary>
    public static double Active { get; private set; } = Default;

    public static void SetActive(double value) => Active = Normalize(value);

    /// <summary>
    /// Applies min/max from app settings (not shown in Settings UI). Values are
    /// stepped and clamped to <see cref="AbsoluteMin"/>..<see cref="AbsoluteMax"/>.
    /// </summary>
    public static void ConfigureRange(double min, double max)
    {
        var normalizedMin = NormalizeBound(min, DefaultMin);
        var normalizedMax = NormalizeBound(max, DefaultMax);
        if (normalizedMin > normalizedMax)
        {
            (normalizedMin, normalizedMax) = (normalizedMax, normalizedMin);
        }

        _min = normalizedMin;
        _max = normalizedMax;
        Active = Normalize(Active);
    }

    public static double Normalize(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return Default;
        }

        var clamped = Math.Clamp(value, _min, _max);
        var stepped = Math.Round(clamped / Step, MidpointRounding.AwayFromZero) * Step;
        // Avoid 1.0000000002 style drift in settings.json.
        stepped = Math.Round(stepped, 2, MidpointRounding.AwayFromZero);
        return Math.Clamp(stepped, _min, _max);
    }

    public static double StepUp(double value) => Normalize(Normalize(value) + Step);

    public static double StepDown(double value) => Normalize(Normalize(value) - Step);

    private static double NormalizeBound(double value, double fallback)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return fallback;
        }

        var stepped = Math.Round(value / Step, MidpointRounding.AwayFromZero) * Step;
        stepped = Math.Round(stepped, 2, MidpointRounding.AwayFromZero);
        return Math.Clamp(stepped, AbsoluteMin, AbsoluteMax);
    }
}
