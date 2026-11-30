using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RossWright.Dodalu.App.Services.Shell;

/// <summary>
/// Windows shell identity shared by Velopack shortcuts and the jump list.
/// Must match <c>shortcutAumid</c> in the installed package (<c>sq.version</c>).
/// </summary>
internal static class DodaluWindowsShellIds
{
    /// <summary>
    /// Velopack default: <c>velopack.{packId}</c>.
    /// </summary>
    public const string AppUserModelId = "velopack.Dodalu.App";

    /// <summary>
    /// Set process AUMID before any HWND exists so taskbar grouping matches
    /// Velopack shortcuts. First Setup-launched session can still briefly show
    /// "Dodalu (2)" until relaunch.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static void EnsureProcessAppUserModelId()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        _ = SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appID);
}
