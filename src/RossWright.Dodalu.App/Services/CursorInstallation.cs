using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Finds Cursor the IDE (and the Cursor CLI) on Linux.
/// A strict snap cannot see <c>~/.cursor</c> through the home plug: that
/// directory is hidden, and <c>HOME</c> is not the real home. Host copies of
/// <c>/usr</c> and <c>/opt</c> are visible only under
/// <c>/var/lib/snapd/hostfs</c> when a system-files plug allows them.
/// </summary>
public static class CursorInstallation
{
    public const string HostFsRoot = "/var/lib/snapd/hostfs";
    public const string DotCursorPlug = "dot-cursor";
    public const string LocalBinPlug = "cursor-local-bin";
    public const string HostFilesPlug = "cursor-host-files";

    private static readonly string[] HostBinaryPaths =
    [
        "/usr/bin/cursor",
        "/usr/share/cursor/cursor",
        "/opt/Cursor/cursor",
        "/snap/bin/cursor"
    ];

    public static string ConfigFile(string realHome) =>
        Path.Combine(realHome, ".cursor", "mcp.json");

    public static bool IsPresent() =>
        IsPresent(SnapUserHome.Current(), SnapUserHome.IsInsideSnap(), PathExists);

    public static bool IsPresent(string realHome, bool includeHostFs, Func<string, bool> pathExists)
    {
        foreach (var candidate in CandidatePaths(realHome, includeHostFs))
        {
            if (pathExists(candidate))
            {
                return true;
            }
        }

        return false;
    }

    public static IReadOnlyList<string> CandidatePaths(string realHome, bool includeHostFs)
    {
        var paths = new List<string>();
        if (!string.IsNullOrWhiteSpace(realHome))
        {
            paths.Add(Path.Combine(realHome, ".cursor"));
            paths.Add(ConfigFile(realHome));
            paths.Add(Path.Combine(realHome, ".local", "bin", "cursor"));
            paths.Add(Path.Combine(realHome, ".local", "bin", "cursor-agent"));
        }

        paths.AddRange(HostBinaryPaths);
        if (includeHostFs)
        {
            foreach (var absolute in HostBinaryPaths)
            {
                // /snap is already the host snap mount inside the sandbox.
                if (absolute.StartsWith("/snap/", StringComparison.Ordinal))
                {
                    continue;
                }

                // Path.Combine drops the root when the second part is absolute.
                paths.Add(HostFsRoot + absolute);
            }
        }

        return paths;
    }

    public static bool PathExists(string path)
    {
        try
        {
            return File.Exists(path) || Directory.Exists(path);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static string SnapConfigAccessMessage(string? snapName)
    {
        var name = string.IsNullOrWhiteSpace(snapName) ? "dodalu" : snapName.Trim();
        return "This Snap cannot write Cursor's config (~/.cursor/mcp.json) until the "
            + $"{DotCursorPlug} plug is connected. Run this, then set up Cursor again:"
            + Environment.NewLine
            + Environment.NewLine
            + $"sudo snap connect {name}:{DotCursorPlug}";
    }
}
