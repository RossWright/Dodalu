using System.Runtime.Versioning;

namespace RossWright.Dodalu.App.Services.Shell;

public static class RecentProjectsShellList
{
    public static IRecentProjectsShellList Create()
    {
        if (IsWindowsPlatform())
        {
            return CreateWindowsJumpList();
        }

        return new NullRecentProjectsShellList();
    }

    [SupportedOSPlatformGuard("windows")]
    private static bool IsWindowsPlatform() => OperatingSystem.IsWindows();

    [SupportedOSPlatform("windows")]
    private static IRecentProjectsShellList CreateWindowsJumpList() =>
        new WindowsJumpListRecentProjectsShellList();
}
