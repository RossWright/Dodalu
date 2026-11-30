namespace RossWright.Dodalu.App.Services.Updates;

public sealed record AppUpdateInfo(
    string Version,
    string? ReleaseNotesHtml,
    bool IsDownloaded,
    string? ManualInstallerFileName = null);

public sealed record AppUpdateCheckResult(
    AppUpdateInfo? Update,
    DateTimeOffset CheckedUtc,
    string StatusMessage);

public interface IAppUpdateService
{
    bool IsPackagedInstall { get; }

    /// <summary>
    /// True when this install can download and apply a Velopack update.
    /// Snap, unsigned Mac zip, <c>dotnet run</c>, and MSI are false.
    /// </summary>
    bool InAppSelfUpdateAvailable { get; }

    /// <summary>
    /// False when IT disabled update-feed phone-home (sidecar / registry / GPO).
    /// Hide all update chrome when this is false.
    /// </summary>
    bool UpdateChecksAllowed { get; }

    /// <summary>
    /// True when a newer build can be saved as an installer file (MSI / Mac zip)
    /// without applying it.
    /// </summary>
    bool CanSaveManualInstaller { get; }

    /// <summary>Short install-kind label for Settings (installed, Snap, Mac zip, …).</summary>
    string InstallKindLabel { get; }

    bool HasDeferredUpdate { get; }

    /// <summary>Installed Velopack version, or assembly informational version when unpackaged.</summary>
    string CurrentVersion { get; }

    /// <summary>Resolved feed URL or local directory used for checks.</summary>
    string UpdateFeedDisplay { get; }

    /// <summary>Velopack channel used for checks (usually the packaged channel).</summary>
    string UpdateChannelDisplay { get; }

    DateTimeOffset? LastCheckUtc { get; }

    string? LastCheckStatus { get; }

    Task<AppUpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Download the update and mark it to apply when the last instance exits.
    /// </summary>
    Task DownloadAndDeferUntilExitAsync(
        AppUpdateInfo update,
        IProgress<int>? downloadProgress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Download the newer MSI / zip to <paramref name="destinationPath"/>.
    /// Never runs the installer.
    /// </summary>
    Task DownloadManualInstallerAsync(
        AppUpdateInfo update,
        string destinationPath,
        IProgress<int>? downloadProgress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Download then apply and restart. Does not return on success.
    /// <paramref name="downloadProgress"/> reports 0–100 during download;
    /// <paramref name="phase"/> is called with short status strings (download / apply).
    /// </summary>
    Task ApplyAndRestartAsync(
        AppUpdateInfo update,
        IProgress<int>? downloadProgress = null,
        IProgress<string>? phase = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Apply a previously downloaded deferred update and exit. Does not return on success.
    /// </summary>
    bool TryApplyDeferredOnLastInstanceExit();

    /// <summary>
    /// False when the install root is not writable (typical Linux <c>/opt</c> <c>.deb</c>
    /// AppImage) so applying an update needs an elevation prompt.
    /// </summary>
    bool CanApplyWithoutElevation { get; }
}
