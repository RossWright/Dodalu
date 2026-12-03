using Avalonia;
using Avalonia.Controls;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Snap-only prompts for agent plugs. The Agents menu explains the Snap Store
/// grants. Setup on one client lists only the commands that client still needs,
/// and Done checks <c>snapctl is-connected</c> again before registration continues.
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
            "Connect to AI apps",
            prompt.Message,
            "OK",
            launcherScreenBounds: launcherScreenBounds,
            copyText: prompt.CopyText,
            linkText: prompt.LinkText,
            linkUrl: prompt.LinkUrl);
    }

    /// <summary>
    /// Outside a snap, or when this client's plugs are already connected, returns
    /// true so the existing install continues. Otherwise stays on the command
    /// dialog until Done sees every needed plug connected. Closing the dialog
    /// returns false and must not mark the client installed.
    /// </summary>
    public static async Task<bool> EnsureClientReadyAsync(
        Window owner,
        McpClientKind kind,
        PixelRect? launcherScreenBounds = null)
    {
        if (!SnapUserHome.IsInsideSnap())
        {
            return true;
        }

        var snapName = Environment.GetEnvironmentVariable("SNAP_NAME");
        var prompt = SnapAgentAccess.BuildClientPrompt(
            kind,
            SnapPlug.IsConnected,
            snapName,
            insideSnap: true);
        if (prompt is null)
        {
            return true;
        }

        return await ConfirmDialog.ShowUntilDoneAsync(
            owner,
            $"Connect {SnapAgentAccess.ClientLabel(kind)}",
            prompt.Message,
            "Done",
            prompt.CopyText,
            () =>
            {
                var again = SnapAgentAccess.BuildClientPrompt(
                    kind,
                    SnapPlug.IsConnected,
                    snapName,
                    insideSnap: true);
                if (again is null)
                {
                    return Task.FromResult(new ConfirmRefresh(Done: true, Message: string.Empty, CopyText: null));
                }

                return Task.FromResult(new ConfirmRefresh(
                    Done: false,
                    SnapAgentAccess.StillMissingMessage,
                    again.CopyText));
            },
            launcherScreenBounds);
    }
}
