using Avalonia;
using Avalonia.Controls;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Shows paste-ready <c>snap connect</c> lines for agent plugs that are not connected.
/// Unrestricted installs never show it.
/// </summary>
public static class SnapAgentAccessPrompt
{
    public static SnapAgentPrompt? CurrentPrompt()
    {
        if (!SnapUserHome.IsInsideSnap())
        {
            return null;
        }

        return SnapAgentAccess.BuildPrompt(
            SnapPlug.IsConnected,
            Environment.GetEnvironmentVariable("SNAP_NAME"));
    }

    public static async Task ShowAsync(
        Window owner,
        SnapAgentPrompt prompt,
        PixelRect? launcherScreenBounds = null)
    {
        await ConfirmDialog.ShowMessageAsync(
            owner,
            "Connect Snap plugs",
            prompt.Message,
            "OK",
            launcherScreenBounds: launcherScreenBounds,
            copyText: prompt.CopyText);
    }
}
