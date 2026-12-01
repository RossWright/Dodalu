using Avalonia.Controls;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Shows the strict-snap folder refusal before Dodalu touches the path.
/// Unrestricted installs (deb, AppImage, Windows, macOS) always pass.
/// </summary>
public static class SnapFileAccessPrompt
{
    public static async Task<bool> AllowAsync(
        Window owner,
        string? path,
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher)
    {
        var decision = SnapFileAccessPolicy.Current.Evaluate(path);
        if (decision.IsAllowed)
        {
            return true;
        }

        await ConfirmDialog.ShowMessageAsync(
            owner,
            decision.Title,
            decision.Message,
            "OK",
            placement,
            copyText: decision.CopyText);
        return false;
    }
}
