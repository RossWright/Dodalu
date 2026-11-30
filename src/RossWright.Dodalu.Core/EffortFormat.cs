using System.Globalization;

namespace RossWright.Dodalu.Core;

/// <summary>Parse, normalize, and display effort scores (non-negative, up to 2 decimal places).</summary>
public static class EffortFormat
{
    public const decimal MaxValue = 1_000_000m;

    public static decimal Normalize(decimal value)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Effort must be >= 0.");
        }

        if (value > MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Effort is too large.");
        }

        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }

    public static bool TryParse(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (trimmed.Contains('/'))
        {
            var parts = trimmed.Split('/', 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2
                && decimal.TryParse(parts[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var num)
                && decimal.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var den)
                && den != 0)
            {
                try
                {
                    value = Normalize(num / den);
                    return true;
                }
                catch (ArgumentOutOfRangeException)
                {
                    return false;
                }
            }

            return false;
        }

        if (!decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            && !decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.CurrentCulture, out parsed))
        {
            return false;
        }

        try
        {
            value = Normalize(parsed);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    /// <summary>Minimal decimals: <c>10</c>, <c>1</c>, <c>0.5</c>, <c>0.25</c>.</summary>
    public static string FormatDisplay(decimal value)
    {
        value = Normalize(value);
        if (value == decimal.Truncate(value))
        {
            return ((long)value).ToString(CultureInfo.InvariantCulture);
        }

        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>Collapsed-strip bubble text: round up to the next whole number.</summary>
    public static string FormatCeiling(decimal value)
    {
        value = Normalize(value);
        return ((long)Math.Ceiling(value)).ToString(CultureInfo.InvariantCulture);
    }

    public static string FormatWithSuffix(decimal value, string? suffix, bool ceilingWhole = false)
    {
        var body = ceilingWhole ? FormatCeiling(value) : FormatDisplay(value);
        var trimmed = suffix?.Trim() ?? "";
        return trimmed.Length == 0 ? body : $"{body} {trimmed}";
    }

    /// <summary>Remaining amount for bubble text (icon conveys “left”).</summary>
    public static string FormatLeftLabel(decimal value, string? suffix, bool ceilingWhole = false) =>
        FormatWithSuffix(value, suffix, ceilingWhole);

    /// <summary>Spent amount for bubble text (icon conveys “done”).</summary>
    public static string FormatDoneLabel(decimal value, string? suffix, bool ceilingWhole = false) =>
        FormatWithSuffix(value, suffix, ceilingWhole);

    /// <summary>e.g. <c>2 pts 4 pts</c> (hourglass icons mark left vs done in the UI).</summary>
    public static string FormatCombinedLeftDone(decimal remaining, decimal spent, string? suffix) =>
        $"{FormatLeftLabel(remaining, suffix)} {FormatDoneLabel(spent, suffix)}";
}
