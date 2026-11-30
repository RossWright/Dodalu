namespace RossWright.Dodalu.App.Services.Updates;

/// <summary>
/// Dodalu market versions: <c>year.major.minor</c> plus an optional numeric
/// train. Alpha is <c>2026.0.0-19.0</c> (train 19, attempt 0); beta is
/// <c>2026.0.0-19</c>; stable is <c>2026.0.0</c>. Legacy
/// <c>2026.0.0-beta.18</c> / <c>-alpha.1</c> still parse.
/// </summary>
/// <remarks>
/// SemVer treats <c>19</c> as older than <c>beta.18</c> (numeric labels lose to
/// words) and <c>19.0</c> as newer than <c>19</c> (longer set wins). This type
/// compares by train, then lane (alpha &lt; beta &lt; stable), then attempt so
/// promote order matches how we cut builds. Channels stay separate; this
/// comparer is for "is this feed asset newer?" inside one channel and for the
/// one-time jump off <c>-beta.*</c>.
/// </remarks>
public readonly record struct ProductReleaseVersion(
    int Year,
    int Major,
    int Minor,
    ReleaseLane Lane,
    int Train,
    int Attempt)
{
    public const int MaxAlphaAttemptsPerTrain = 99;

    public static bool TryParse(string? version, out ProductReleaseVersion parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(version))
        {
            return false;
        }

        var text = StripBuildMetadata(version.Trim());
        if (text.StartsWith('v') || text.StartsWith('V'))
        {
            text = text[1..];
        }

        var dash = text.IndexOf('-');
        var core = dash < 0 ? text : text[..dash];
        var pre = dash < 0 ? "" : text[(dash + 1)..];
        var coreParts = core.Split('.');
        if (coreParts.Length != 3
            || !int.TryParse(coreParts[0], out var year)
            || !int.TryParse(coreParts[1], out var major)
            || !int.TryParse(coreParts[2], out var minor))
        {
            return false;
        }

        if (pre.Length == 0)
        {
            parsed = new ProductReleaseVersion(year, major, minor, ReleaseLane.Stable, 0, 0);
            return true;
        }

        if (pre.StartsWith("beta.", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(pre["beta.".Length..], out var legacyBeta))
        {
            parsed = new ProductReleaseVersion(year, major, minor, ReleaseLane.Beta, legacyBeta, 0);
            return true;
        }

        if (pre.StartsWith("alpha.", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(pre["alpha.".Length..], out var legacyAlpha))
        {
            parsed = new ProductReleaseVersion(year, major, minor, ReleaseLane.Alpha, legacyAlpha, 0);
            return true;
        }

        var preParts = pre.Split('.');
        if (preParts.Length == 1
            && int.TryParse(preParts[0], out var train)
            && train >= 0)
        {
            parsed = new ProductReleaseVersion(year, major, minor, ReleaseLane.Beta, train, 0);
            return true;
        }

        if (preParts.Length == 2
            && int.TryParse(preParts[0], out train)
            && int.TryParse(preParts[1], out var attempt)
            && train >= 0
            && attempt >= 0)
        {
            parsed = new ProductReleaseVersion(year, major, minor, ReleaseLane.Alpha, train, attempt);
            return true;
        }

        return false;
    }

    public static ProductReleaseVersion Parse(string version) =>
        TryParse(version, out var parsed)
            ? parsed
            : throw new FormatException($"Not a Dodalu product version: '{version}'.");

    public static ReleaseLane LaneOf(string? version) =>
        TryParse(version, out var parsed) ? parsed.Lane : ReleaseLane.Stable;

    public string ToCanonicalString() => Lane switch
    {
        ReleaseLane.Stable => $"{Year}.{Major}.{Minor}",
        ReleaseLane.Beta => $"{Year}.{Major}.{Minor}-{Train}",
        _ => $"{Year}.{Major}.{Minor}-{Train}.{Attempt}"
    };

    public ProductReleaseVersion ToBeta() => Lane switch
    {
        ReleaseLane.Stable => throw new InvalidOperationException("Stable is already past beta."),
        _ => this with { Lane = ReleaseLane.Beta, Attempt = 0 }
    };

    public ProductReleaseVersion ToStable() =>
        new(Year, Major, Minor, ReleaseLane.Stable, 0, 0);

    public static ProductReleaseVersion NextAlpha(IEnumerable<string> versions)
    {
        var tagged = new List<(string Original, ProductReleaseVersion Parsed)>();
        foreach (var version in versions)
        {
            if (TryParse(version, out var parsed))
            {
                tagged.Add((version, parsed));
            }
        }

        if (tagged.Count == 0)
        {
            throw new InvalidOperationException("No product versions to continue from.");
        }

        var head = tagged
            .Select(t => t.Parsed)
            .OrderByDescending(p => p.Year)
            .ThenByDescending(p => p.Major)
            .ThenByDescending(p => p.Minor)
            .First();
        var year = head.Year;
        var major = head.Major;
        var minor = head.Minor;

        var closedTrain = tagged
            .Select(t => t.Parsed)
            .Where(p => p.Lane == ReleaseLane.Beta)
            .Select(p => p.Train)
            .DefaultIfEmpty(0)
            .Max();

        var numericAlphas = tagged
            .Where(t => t.Parsed.Lane == ReleaseLane.Alpha && !IsLegacyWordLabel(t.Original, "alpha."))
            .Select(t => t.Parsed)
            .ToList();

        var openTrain = numericAlphas.Count == 0
            ? 0
            : numericAlphas.Max(p => p.Train);

        if (openTrain > closedTrain)
        {
            var attempt = numericAlphas.Where(p => p.Train == openTrain).Max(p => p.Attempt) + 1;
            if (attempt > MaxAlphaAttemptsPerTrain)
            {
                throw new InvalidOperationException(
                    $"Alpha attempts for train {openTrain} exceeded {MaxAlphaAttemptsPerTrain}.");
            }

            return new ProductReleaseVersion(year, major, minor, ReleaseLane.Alpha, openTrain, attempt);
        }

        return new ProductReleaseVersion(year, major, minor, ReleaseLane.Alpha, closedTrain + 1, 0);
    }

    public static int Compare(ProductReleaseVersion left, ProductReleaseVersion right)
    {
        var core = left.Year.CompareTo(right.Year);
        if (core != 0)
        {
            return core;
        }

        core = left.Major.CompareTo(right.Major);
        if (core != 0)
        {
            return core;
        }

        core = left.Minor.CompareTo(right.Minor);
        if (core != 0)
        {
            return core;
        }

        if (left.Lane == ReleaseLane.Stable && right.Lane == ReleaseLane.Stable)
        {
            return 0;
        }

        if (left.Lane == ReleaseLane.Stable)
        {
            return 1;
        }

        if (right.Lane == ReleaseLane.Stable)
        {
            return -1;
        }

        var train = left.Train.CompareTo(right.Train);
        if (train != 0)
        {
            return train;
        }

        var lane = left.Lane.CompareTo(right.Lane);
        if (lane != 0)
        {
            return lane;
        }

        return left.Attempt.CompareTo(right.Attempt);
    }

    public static int Compare(string? left, string? right)
    {
        if (!TryParse(left, out var l) || !TryParse(right, out var r))
        {
            return string.Compare(left, right, StringComparison.Ordinal);
        }

        return Compare(l, r);
    }

    /// <summary>
    /// Windows Installer ProductVersion (major &lt; 256). Same triple keeps
    /// minor as the product major so upgrades stay ordered:
    /// legacy beta N → <c>26.0.N</c>; alpha T.A → <c>26.0.(T*100+A)</c>;
    /// beta T → <c>26.0.(T*100+99)</c>; stable → <c>26.0.(50000+patch)</c>.
    /// </summary>
    public string ToMsiProductVersion()
    {
        var year = Year % 100;
        return Lane switch
        {
            ReleaseLane.Alpha => $"{year}.{Major}.{Train * 100 + Attempt}",
            ReleaseLane.Beta => $"{year}.{Major}.{Train * 100 + 99}",
            _ => $"{year}.{Major}.{50000 + Minor}"
        };
    }

    public static string ToMsiProductVersion(string version)
    {
        if (TryParse(version, out var parsed))
        {
            // Keep the historical 26.0.N map for `-beta.N` so already-installed
            // MSIs (26.0.17 / 26.0.18) still upgrade onto 26.0.19xx.
            if (IsLegacyWordLabel(version, "beta."))
            {
                return $"{parsed.Year % 100}.{parsed.Major}.{parsed.Train}";
            }

            return parsed.ToMsiProductVersion();
        }

        throw new FormatException($"Cannot map '{version}' to an MSI ProductVersion.");
    }

    private static bool IsLegacyWordLabel(string version, string label)
    {
        var text = StripBuildMetadata(version.Trim());
        if (text.StartsWith('v') || text.StartsWith('V'))
        {
            text = text[1..];
        }

        var dash = text.IndexOf('-');
        return dash >= 0
            && text[(dash + 1)..].StartsWith(label, StringComparison.OrdinalIgnoreCase);
    }

    private static string StripBuildMetadata(string version)
    {
        var plus = version.IndexOf('+');
        return plus < 0 ? version : version[..plus];
    }
}

public enum ReleaseLane
{
    Alpha = 0,
    Beta = 1,
    Stable = 2
}
