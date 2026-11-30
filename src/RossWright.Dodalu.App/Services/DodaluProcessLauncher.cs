using System.Diagnostics;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>Spawns another Dodalu process for a project root.</summary>
public static class DodaluProcessLauncher
{
    public static bool TryLaunchOpenProject(string projectRoot, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            error = "Project path is empty.";
            return false;
        }

        return TryStartProcess(LaunchArguments.FormatOpenProjectArguments(Path.GetFullPath(projectRoot)), out error);
    }

    /// <summary>Spawns Dodalu on the Boards page (no project open).</summary>
    public static bool TryLaunchBoardsPage(out string? error) =>
        TryStartProcess(arguments: "", out error);

    private static bool TryStartProcess(string arguments, out string? error)
    {
        error = null;
        var exe = ResolveExecutablePath();
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            error = "Could not locate the Dodalu executable.";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = arguments,
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            _ = DodaluLog.ErrorAsync("Failed to launch Dodalu instance", ex);
            return false;
        }
    }

    private static string? ResolveExecutablePath()
    {
        try
        {
            var processPath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(processPath))
            {
                var currentDir = Path.GetDirectoryName(processPath);
                if (!string.IsNullOrWhiteSpace(currentDir)
                    && string.Equals(Path.GetFileName(currentDir), "current", StringComparison.OrdinalIgnoreCase))
                {
                    var stub = Path.Combine(Path.GetDirectoryName(currentDir)!, "Dodalu.exe");
                    if (File.Exists(stub))
                    {
                        return stub;
                    }
                }

                if (File.Exists(processPath))
                {
                    return processPath;
                }
            }
        }
        catch
        {
            // Fall through.
        }

        return Environment.ProcessPath;
    }
}
