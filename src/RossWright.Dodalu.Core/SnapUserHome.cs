namespace RossWright.Dodalu.Core;

/// <summary>
/// Strict snaps rewrite <c>HOME</c> to <c>$SNAP_USER_DATA</c>
/// (<c>~/snap/&lt;name&gt;/&lt;revision&gt;</c>). AppArmor's <c>@{HOME}</c> and
/// <c>SNAP_REAL_HOME</c> stay on the real home directory.
/// </summary>
public static class SnapUserHome
{
    public const string RealHomeVariable = "SNAP_REAL_HOME";
    public const string SnapVariable = "SNAP";

    public static bool IsInsideSnap() =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SnapVariable));

    public static string Current() =>
        Resolve(
            Environment.GetEnvironmentVariable(RealHomeVariable),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>
    /// Prefer the real home. A blank or whitespace value falls through.
    /// A trailing slash is removed so path joins stay stable; <c>/</c> is kept.
    /// </summary>
    public static string Resolve(string? snapRealHome, string? userProfile)
    {
        var real = Normalize(snapRealHome);
        if (real.Length > 0)
        {
            return real;
        }

        return Normalize(userProfile);
    }

    private static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }

        var trimmed = path.Trim();
        if (trimmed.Length > 1)
        {
            trimmed = trimmed.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        return trimmed;
    }
}
