using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Services.Updates;

/// <summary>
/// Install-flavor rules for in-app self-update. Capability is detected, not a user toggle.
/// </summary>
public static class SelfUpdateCapability
{
    /// <summary>
    /// Marker file next to <c>Dodalu.exe</c> on the IT MSI (and any future
    /// locked-down pack). Presence forces apply off even if Velopack
    /// locator files are present. Feed checks use
    /// <see cref="UpdateChecksPolicy"/> instead.
    /// </summary>
    public const string NoSelfUpdateSidecarFileName = "dodalu-no-self-update";

    /// <summary>
    /// Velopack can apply only when this is a Velopack Setup / AppImage / .deb
    /// install, not a Snap, and not an MSI / sidecar-locked pack.
    /// </summary>
    public static bool Resolve(
        bool isSnap,
        bool velopackInstalled,
        bool noSelfUpdateSidecar = false) =>
        !isSnap && !noSelfUpdateSidecar && velopackInstalled;

    public static bool HasNoSelfUpdateSidecar(string? baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            return false;
        }

        return File.Exists(Path.Combine(baseDirectory, NoSelfUpdateSidecarFileName));
    }

    /// <summary>
    /// Unsigned Mac .app zip (and any other .app we did not pack with Velopack).
    /// </summary>
    public static bool LooksLikeMacAppBundle(string? baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            return false;
        }

        return baseDirectory.Contains(".app/Contents/MacOS", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Startup check: skip <c>dotnet run</c> and Don't bother. MSI still
    /// checks unless IT disabled phone-home. The no-self-update sidecar is
    /// not a check lock — pass it as <paramref name="isMsi"/>.
    /// </summary>
    public static bool ShouldCheckOnStart(
        string whenUpdateAvailable,
        bool inAppSelfUpdateAvailable,
        bool isSnap,
        bool isMacAppBundle,
        bool isMsi = false,
        bool updateChecksAllowed = true)
    {
        if (!updateChecksAllowed || WhenUpdateAvailableModes.IsDontBother(whenUpdateAvailable))
        {
            return false;
        }

        return inAppSelfUpdateAvailable || isSnap || isMacAppBundle || isMsi;
    }

    /// <summary>
    /// Channel to read when Velopack has no packaged channel (Mac zip / unpackaged).
    /// </summary>
    public static string FallbackChannel(string currentVersion, bool isMac, bool isLinux)
    {
        var lane = ProductReleaseVersion.LaneOf(currentVersion) switch
        {
            ReleaseLane.Alpha => "alpha",
            ReleaseLane.Beta => "beta",
            _ => "stable"
        };
        if (isMac)
        {
            return $"osx-{lane}";
        }

        if (isLinux)
        {
            return $"linux-{lane}";
        }

        return $"win-{lane}";
    }
}
