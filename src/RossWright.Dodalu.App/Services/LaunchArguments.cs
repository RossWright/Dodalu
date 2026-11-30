namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Shared launch flags and process startup context. Windows jump-list tasks and
/// future Linux .desktop Actions both use <c>--open &lt;projectRoot&gt;</c>.
/// </summary>
public static class LaunchArguments
{
    public const string OpenProjectFlag = "--open";
    public const string LeaveMcpFlag = "--leave-mcp";

    /// <summary>MSI (and manual) uninstall: unregister MCP.</summary>
    public const string UninstallCleanupFlag = "--uninstall-cleanup";

    /// <summary>Project root from <c>--open</c>, if the process was started that way.</summary>
    public static string? OpenProjectRoot { get; private set; }

    /// <summary>
    /// When true, do not rewrite user-level MCP client registrations (silent repair
    /// or Install/Setup). Used by <c>run.bat</c> so a bin/ launch does not steal the
    /// installed Dodalu MCP path that Cursor/Codex/etc. already use.
    /// </summary>
    public static bool LeaveMcp { get; private set; }

    public static void Configure(IReadOnlyList<string> args)
    {
        OpenProjectRoot = TryGetOpenProjectRoot(args);
        LeaveMcp = HasLeaveMcpFlag(args);
    }

    public static bool HasUninstallCleanupFlag(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (IsUninstallCleanupFlag(args[i]))
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasLeaveMcpFlag(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (IsLeaveMcpFlag(args[i]))
            {
                return true;
            }
        }

        return false;
    }

    public static string? TryGetOpenProjectRoot(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (!IsOpenFlag(args[i]))
            {
                continue;
            }

            if (i + 1 >= args.Count)
            {
                return null;
            }

            var path = args[i + 1].Trim().Trim('"');
            return string.IsNullOrWhiteSpace(path) ? null : path;
        }

        return null;
    }

    public static string FormatOpenProjectArguments(string projectRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        return $"{OpenProjectFlag} \"{projectRoot}\"";
    }

    private static bool IsOpenFlag(string arg) =>
        string.Equals(arg, OpenProjectFlag, StringComparison.OrdinalIgnoreCase)
        || string.Equals(arg, "-open", StringComparison.OrdinalIgnoreCase);

    private static bool IsLeaveMcpFlag(string arg) =>
        string.Equals(arg, LeaveMcpFlag, StringComparison.OrdinalIgnoreCase)
        || string.Equals(arg, "--no-mcp-repair", StringComparison.OrdinalIgnoreCase)
        || string.Equals(arg, "leave-mcp", StringComparison.OrdinalIgnoreCase);

    private static bool IsUninstallCleanupFlag(string arg) =>
        string.Equals(arg, UninstallCleanupFlag, StringComparison.OrdinalIgnoreCase)
        || string.Equals(arg, "uninstall-cleanup", StringComparison.OrdinalIgnoreCase);
}
