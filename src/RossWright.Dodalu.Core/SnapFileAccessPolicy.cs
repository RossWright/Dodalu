using System.Diagnostics;

namespace RossWright.Dodalu.Core;

/// <summary>
/// Strict Snap installs set <see cref="SignalVariable"/> to <see cref="HomeSignal"/>.
/// The home interface can read and write a project under the user's real home
/// (<see cref="SnapUserHome"/>; snapd rewrites <c>HOME</c> to the revision data
/// directory) when no directory name starts with a dot, and the snap's own data
/// directories. Removable drives (/media, /mnt, /run/media) need the
/// removable-media plug. Other deployments leave the variable unset and are
/// unrestricted.
/// </summary>
public sealed class SnapFileAccessPolicy
{
    public const string SignalVariable = "DODALU_SNAP_FILE_ACCESS";
    public const string HomeSignal = "home";

    private static readonly string[] RemovableRoots =
    [
        "/media",
        "/mnt",
        "/run/media",
        "/var/run/media"
    ];

    private readonly bool _restricted;
    private readonly string _homeDirectory;
    private readonly string[] _writableRoots;
    private readonly Func<bool> _removableMediaConnected;
    private readonly string _snapName;

    public SnapFileAccessPolicy(
        bool restricted,
        string homeDirectory,
        IReadOnlyList<string>? writableRoots = null,
        Func<bool>? removableMediaConnected = null,
        string snapName = "dodalu")
    {
        _restricted = restricted;
        _homeDirectory = string.IsNullOrWhiteSpace(homeDirectory)
            ? ""
            : Path.GetFullPath(homeDirectory);
        _writableRoots = writableRoots?
            .Where(root => !string.IsNullOrWhiteSpace(root))
            .Select(root => Path.GetFullPath(root))
            .ToArray() ?? [];
        _removableMediaConnected = removableMediaConnected ?? (() => false);
        _snapName = string.IsNullOrWhiteSpace(snapName) ? "dodalu" : snapName.Trim();
    }

    public static SnapFileAccessPolicy Current { get; } = FromEnvironment();

    public static SnapFileAccessPolicy FromEnvironment()
    {
        var signal = Environment.GetEnvironmentVariable(SignalVariable);
        var restricted = string.Equals(signal, HomeSignal, StringComparison.Ordinal);
        var home = SnapUserHome.Current();
        var writable = new List<string>();
        foreach (var candidate in new[]
        {
            Environment.GetEnvironmentVariable("SNAP_USER_DATA"),
            Environment.GetEnvironmentVariable("SNAP_USER_COMMON"),
            Environment.GetEnvironmentVariable("SNAP_DATA"),
            Environment.GetEnvironmentVariable("SNAP_COMMON")
        })
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                writable.Add(candidate);
            }
        }
        var snapName = Environment.GetEnvironmentVariable("SNAP_NAME");
        return new SnapFileAccessPolicy(
            restricted,
            home,
            writable,
            SnapRemovableMedia.IsConnected,
            string.IsNullOrWhiteSpace(snapName) ? "dodalu" : snapName);
    }

    public bool IsRestricted => _restricted;

    public SnapFileAccessDecision Evaluate(string? path)
    {
        if (!_restricted || string.IsNullOrWhiteSpace(path))
        {
            return SnapFileAccessDecision.Allow;
        }

        string full;
        try
        {
            full = Path.GetFullPath(path.Trim());
        }
        catch (Exception)
        {
            return SnapFileAccessDecision.Deny(
                "Invalid folder",
                "That folder path is not valid.");
        }

        if (IsUnderAny(full, _writableRoots))
        {
            return SnapFileAccessDecision.Allow;
        }

        if (IsUnder(full, _homeDirectory))
        {
            var snapRoot = Path.Combine(_homeDirectory, "snap");
            if (IsUnder(full, snapRoot))
            {
                return SnapFileAccessDecision.Deny(
                    "That folder is reserved for Snap",
                    $"This Snap cannot open a project inside {_homeDirectory}/snap. Pick another folder in your home directory.");
            }

            if (HasHiddenSegment(full, _homeDirectory))
            {
                return SnapFileAccessDecision.Deny(
                    "Hidden folder is not available",
                    "This Snap cannot open a project inside a hidden directory (a name starting with a dot). Pick a folder in your home directory whose path has no hidden directories.");
            }

            return SnapFileAccessDecision.Allow;
        }

        if (IsRemovable(full))
        {
            if (_removableMediaConnected())
            {
                return SnapFileAccessDecision.Allow;
            }

            return SnapFileAccessDecision.Deny(
                "Removable drive is not connected",
                "This folder is on a drive mounted under /media, /mnt, or /run/media. A shortcut in your home directory still opens that drive, and Snap will not read it until removable storage is connected. Run this once in a terminal, then open the board again:",
                $"sudo snap connect {_snapName}:removable-media");
        }

        var homeText = string.IsNullOrWhiteSpace(_homeDirectory)
            ? "your home directory"
            : _homeDirectory;
        return SnapFileAccessDecision.Deny(
            "Folder is outside this Snap",
            $"This Snap can open a project in {homeText}. Pick a folder there.");
    }

    public void EnsureAllowed(string? path)
    {
        var decision = Evaluate(path);
        if (!decision.IsAllowed)
        {
            var message = decision.Message;
            if (!string.IsNullOrWhiteSpace(decision.CopyText))
            {
                message = message.TrimEnd() + Environment.NewLine + Environment.NewLine + decision.CopyText;
            }

            throw new InvalidOperationException(message);
        }
    }

    private static bool IsUnderAny(string full, IReadOnlyList<string> roots)
    {
        foreach (var root in roots)
        {
            if (IsUnder(full, root))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsUnder(string full, string root) =>
        DodaluLocalState.IsUnderDirectory(full, root);

    private static bool HasHiddenSegment(string full, string home)
    {
        var relative = Path.GetRelativePath(home, full);
        var segments = relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            if (segment.StartsWith('.'))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRemovable(string path)
    {
        var normalized = path.Replace('\\', '/');
        foreach (var root in RemovableRoots)
        {
            if (normalized.Equals(root, StringComparison.Ordinal)
                || normalized.StartsWith(root + "/", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

public readonly record struct SnapFileAccessDecision(
    bool IsAllowed,
    string Title,
    string Message,
    string? CopyText = null)
{
    public static SnapFileAccessDecision Allow { get; } = new(true, "", "");

    public static SnapFileAccessDecision Deny(string title, string message, string? copyText = null) =>
        new(false, title, message, copyText);
}

/// <summary>
/// <c>snapctl is-connected removable-media</c> inside a snap. Missing snapctl
/// means the plug is not connected.
/// </summary>
public static class SnapRemovableMedia
{
    public static bool IsConnected()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "snapctl",
                ArgumentList = { "is-connected", "removable-media" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            });
            if (process is null)
            {
                return false;
            }

            if (!process.WaitForExit(3000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                    // The probe is best-effort.
                }

                return false;
            }

            return process.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
