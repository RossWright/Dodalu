using System.Diagnostics;
using System.Runtime.InteropServices;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Picks a command path that chat clients can spawn without Dodalu already
/// running. Linux AppImages mount under <c>/tmp/.mount_*</c>; that path must
/// never be written into Cursor/Codex MCP configs.
/// </summary>
public static class McpLaunchResolver
{
    public const string McpStdioFlag = "--mcp";
    public const string DebAppImagePath = "/opt/Dodalu/Dodalu.AppImage";
    public const string DebMcpShimPath = "/opt/Dodalu/dodalu-mcp";
    public const string UserShimFileName = "dodalu-mcp";

    public static string UserMcpShimPath =>
        Path.Combine(DodaluLocalState.Root, "mcp", UserShimFileName);

    public static string PackagedMcpFileName =>
        OperatingSystem.IsWindows() ? "RossWright.Dodalu.Mcp.exe" : "RossWright.Dodalu.Mcp";

    public static bool TryGetAppImagePath(out string path)
    {
        path = "";
        var appImage = Environment.GetEnvironmentVariable("APPIMAGE");
        if (string.IsNullOrWhiteSpace(appImage) || !File.Exists(appImage))
        {
            return false;
        }

        path = Path.GetFullPath(appImage);
        return true;
    }

    public static string BuildAppImageShimScript(string appImagePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appImagePath);
        return $"""
            #!/bin/sh
            exec {ShSingleQuote(appImagePath)} {McpStdioFlag} "$@"

            """;
    }

    public static string EnsureUserAppImageShim(string appImagePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appImagePath);
        var shim = UserMcpShimPath;
        Directory.CreateDirectory(Path.GetDirectoryName(shim)!);
        var script = BuildAppImageShimScript(Path.GetFullPath(appImagePath));
        var existing = File.Exists(shim) ? File.ReadAllText(shim) : null;
        if (!string.Equals(existing, script, StringComparison.Ordinal))
        {
            File.WriteAllText(shim, script);
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                shim,
                UnixFileMode.UserRead
                    | UnixFileMode.UserWrite
                    | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead
                    | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead
                    | UnixFileMode.OtherExecute);
        }

        return shim;
    }

    public static string PackagedMcpPath(string? baseDirectory = null)
    {
        var dir = string.IsNullOrWhiteSpace(baseDirectory)
            ? AppContext.BaseDirectory
            : baseDirectory;
        return Path.Combine(dir, PackagedMcpFileName);
    }

    /// <summary>
    /// Wrapper snapd puts on the host PATH. Chat clients must spawn this, not
    /// the binary under <c>/snap/&lt;name&gt;/current</c>, so strict confinement
    /// and the base libraries apply.
    /// </summary>
    public static string SnapMcpWrapperPath(string snapName) =>
        $"/snap/bin/{snapName.Trim()}.mcp";

    public static string? TrySnapCurrentMcpPath()
    {
        var snapName = Environment.GetEnvironmentVariable("SNAP_NAME");
        if (string.IsNullOrWhiteSpace(snapName))
        {
            return null;
        }

        var wrapper = SnapMcpWrapperPath(snapName);
        if (File.Exists(wrapper))
        {
            return wrapper;
        }

        var candidate = $"/snap/{snapName.Trim()}/current/bin/{PackagedMcpFileName}";
        return File.Exists(candidate) ? candidate : null;
    }

    public static bool TryResolveClientCommand(out string? path, out string? error)
    {
        if (OperatingSystem.IsLinux() && TryGetAppImagePath(out var appImage))
        {
            if (string.Equals(appImage, DebAppImagePath, StringComparison.Ordinal)
                && File.Exists(DebMcpShimPath))
            {
                path = DebMcpShimPath;
                error = null;
                return true;
            }

            try
            {
                path = EnsureUserAppImageShim(appImage);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                path = null;
                error =
                    "Could not write a durable MCP launcher under local app data "
                    + $"({UserMcpShimPath}): {ex.Message}";
                return false;
            }
        }

        var snap = TrySnapCurrentMcpPath();
        if (snap is not null)
        {
            path = snap;
            error = null;
            return true;
        }

        var packaged = PackagedMcpPath();
        if (File.Exists(packaged) && !IsEphemeralAppImageMount(packaged))
        {
            path = packaged;
            error = null;
            return true;
        }

        if (File.Exists(packaged) && IsEphemeralAppImageMount(packaged))
        {
            path = null;
            error =
                "Dodalu MCP is inside a temporary AppImage mount. Chat clients need "
                + "a durable launcher (install the .deb, or launch the AppImage once so "
                + $"Dodalu can write {UserMcpShimPath}).";
            return false;
        }

        path = null;
        error =
            $"RossWright.Dodalu.Mcp was not found beside the desktop app ({packaged}). "
            + "Build or publish Dodalu so the MCP server ships next to the UI "
            + "(Windows: .\\run.bat or tools/publish-dodalu.ps1; "
            + "Linux: dotnet publish App + Mcp to the same folder).";
        return false;
    }

    public static bool IsEphemeralAppImageMount(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var full = path.Replace('\\', '/');
        return full.Contains("/.mount_", StringComparison.Ordinal);
    }

    public static bool HasMcpStdioFlag(IReadOnlyList<string> args)
    {
        foreach (var arg in args)
        {
            if (string.Equals(arg, McpStdioFlag, StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "mcp", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static string[] PassthroughArgs(IReadOnlyList<string> args)
    {
        return args
            .Where(arg =>
                !string.Equals(arg, McpStdioFlag, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(arg, "mcp", StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    private static string ShSingleQuote(string value) =>
        "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}

/// <summary>
/// When a chat client starts the AppImage (or <c>dodalu-mcp</c>) with
/// <c>--mcp</c>, run the packaged MCP on this process's stdin/stdout without
/// opening the desktop UI.
/// </summary>
public static class McpStdioDispatch
{
    public static bool TryHandle(string[] args)
    {
        if (!McpLaunchResolver.HasMcpStdioFlag(args))
        {
            return false;
        }

        var mcp = McpLaunchResolver.PackagedMcpPath();
        if (!File.Exists(mcp))
        {
            Console.Error.WriteLine($"RossWright.Dodalu.Mcp was not found at {mcp}.");
            Environment.Exit(1);
            return true;
        }

        var passthrough = McpLaunchResolver.PassthroughArgs(args);
        if ((OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            && TryExec(mcp, passthrough))
        {
            Environment.Exit(127);
            return true;
        }

        var start = new ProcessStartInfo
        {
            FileName = mcp,
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(mcp)
        };
        foreach (var arg in passthrough)
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start);
        if (process is null)
        {
            Console.Error.WriteLine("Failed to start RossWright.Dodalu.Mcp.");
            Environment.Exit(1);
            return true;
        }

        process.WaitForExit();
        Environment.Exit(process.ExitCode);
        return true;
    }

    private static bool TryExec(string path, string[] args)
    {
        var argv = new string[args.Length + 2];
        argv[0] = path;
        args.CopyTo(argv, 1);
        argv[^1] = null!;
        _ = Execv(path, argv);
        return false;
    }

    [DllImport("libc", SetLastError = true, EntryPoint = "execv")]
    private static extern int Execv(string path, string[] argv);
}
