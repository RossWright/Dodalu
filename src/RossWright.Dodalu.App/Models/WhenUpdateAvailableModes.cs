namespace RossWright.Dodalu.App.Models;

/// <summary>
/// User preference for what Dodalu does when the feed has a newer build.
/// Apply-now / apply-on-quit are only honored when
/// <c>IAppUpdateService.InAppSelfUpdateAvailable</c> is true.
/// </summary>
public static class WhenUpdateAvailableModes
{
    public const string DontBother = "dontBother";
    public const string TellMe = "tellMe";
    public const string InstallNow = "installNow";
    public const string InstallOnQuit = "installOnQuit";

    public static readonly string[] All =
    [
        DontBother,
        TellMe,
        InstallNow,
        InstallOnQuit
    ];

    /// <summary>
    /// Map stored settings to a known mode. A missing
    /// <paramref name="stored"/> value migrates from the old
    /// <paramref name="legacyAutoCheck"/> checkbox (true → tell me, false → don't bother).
    /// </summary>
    public static string Normalize(string? stored, bool? legacyAutoCheck = null)
    {
        if (!string.IsNullOrWhiteSpace(stored))
        {
            return stored.Trim() switch
            {
                DontBother or "dont-bother" or "none" => DontBother,
                TellMe or "tell-me" or "prompt" => TellMe,
                InstallNow or "install-now" or "now" => InstallNow,
                InstallOnQuit or "install-on-quit" or "onExit" or "onQuit" => InstallOnQuit,
                _ => TellMe
            };
        }

        return legacyAutoCheck == false ? DontBother : TellMe;
    }

    public static bool IsDontBother(string? stored, bool? legacyAutoCheck = null) =>
        Normalize(stored, legacyAutoCheck) == DontBother;

    public static bool IsApplyAction(string? stored) =>
        Normalize(stored) is InstallNow or InstallOnQuit;

    /// <summary>
    /// Preference the UI and startup should honor. Apply-now / apply-on-quit
    /// collapse to tell-me when this install cannot apply updates.
    /// </summary>
    public static string Effective(string? stored, bool canApply, bool? legacyAutoCheck = null)
    {
        var mode = Normalize(stored, legacyAutoCheck);
        return !canApply && IsApplyAction(mode) ? TellMe : mode;
    }

    public static bool IsEnabled(string? stored, bool canApply) =>
        canApply || !IsApplyAction(stored);

    /// <summary>
    /// Dropdown entries. Apply-now / apply-on-quit are omitted when this
    /// install cannot self-update — do not show them disabled.
    /// </summary>
    public static IEnumerable<string> Visible(bool canApply) =>
        All.Where(mode => IsEnabled(mode, canApply));

    public static string Label(string? stored, bool canApply)
    {
        return Normalize(stored) switch
        {
            DontBother => "Don't bother me about it",
            TellMe => canApply
                ? "Tell me / prompt me to install it"
                : "Tell me about it",
            InstallNow => "Install it right away",
            InstallOnQuit => "Install when I'm done with Dodalu",
            _ => canApply
                ? "Tell me / prompt me to install it"
                : "Tell me about it"
        };
    }
}
