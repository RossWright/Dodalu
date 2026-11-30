namespace RossWright.Dodalu.App.Services.Updates;

/// <summary>
/// Feed file names for "save the installer, do not run it" on flavors that
/// cannot apply a Velopack update.
/// </summary>
public static class ManualInstallerNaming
{
    public static bool IsSaveableFlavor(bool isWindowsMsi, bool isMacAppBundle) =>
        isWindowsMsi || isMacAppBundle;

    public static string? FileName(string version, bool isWindowsMsi, bool isMacAppBundle)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        if (isWindowsMsi)
        {
            return $"Dodalu-{version}-win-x64.msi";
        }

        if (isMacAppBundle)
        {
            return $"Dodalu-{version}-osx-arm64.zip";
        }

        return null;
    }

    public static string CombineFeedLocation(string feed, string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)
            || fileName.Contains("..", StringComparison.Ordinal)
            || fileName.IndexOfAny(['/', '\\']) >= 0)
        {
            throw new InvalidOperationException("Invalid installer file name.");
        }

        var trimmed = feed.Trim();
        if (trimmed.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(new Uri(trimmed).LocalPath, fileName);
        }

        if (Directory.Exists(trimmed)
            || (!trimmed.Contains("://", StringComparison.Ordinal)
                && (trimmed.Contains(Path.DirectorySeparatorChar) || trimmed.Contains('/'))))
        {
            return Path.Combine(trimmed, fileName);
        }

        return trimmed.TrimEnd('/') + "/" + fileName;
    }
}
