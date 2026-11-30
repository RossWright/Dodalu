using System.Reflection;
using RossWright.Dodalu.App.Models;
using Velopack;
using Velopack.Exceptions;
using Velopack.Sources;

namespace RossWright.Dodalu.App.Services.Updates;

/// <summary>
/// Velopack-backed updates. No-ops when the app is not a Velopack install (dev <c>dotnet run</c>).
/// Feed: settings <c>UpdateFeedUrl</c> → <see cref="DefaultReleasesUrl"/>.
/// A GitHub repository URL uses <see cref="GithubSource"/>. A local directory
/// uses <see cref="SimpleFileSource"/>. Any other http URL is a Velopack
/// directory feed (<see cref="SimpleWebSource"/>).
/// </summary>
public sealed class VelopackUpdateService : IAppUpdateService
{
    /// <summary>
    /// GitHub Releases on this repo. Velopack reads <c>releases.{channel}.json</c>
    /// from the latest stable or prerelease, matching Wallpaperer.
    /// </summary>
    public const string DefaultReleasesUrl = GitHubReleaseAssets.DefaultRepositoryUrl;

    private readonly AppOptionsService _appOptions;
    private readonly object _gate = new();
    private UpdateInfo? _lastChecked;
    private UpdateInfo? _deferred;
    private UpdateManager? _manager;
    private string? _managerFeedKey;
    private DateTimeOffset? _lastCheckUtc;
    private string? _lastCheckStatus;

    public VelopackUpdateService(AppOptionsService appOptions)
    {
        _appOptions = appOptions;
    }

    public bool IsPackagedInstall
    {
        get
        {
            if (IsSnapInstall)
            {
                return true;
            }

            try
            {
                return GetManager().IsInstalled;
            }
            catch
            {
                return false;
            }
        }
    }

    public bool InAppSelfUpdateAvailable
    {
        get
        {
            try
            {
                return SelfUpdateCapability.Resolve(
                    IsSnapInstall,
                    GetManager().IsInstalled,
                    SelfUpdateCapability.HasNoSelfUpdateSidecar(AppContext.BaseDirectory));
            }
            catch
            {
                return false;
            }
        }
    }

    public bool UpdateChecksAllowed =>
        UpdateChecksPolicy.AreAllowed(AppContext.BaseDirectory);

    public bool CanSaveManualInstaller =>
        UpdateChecksAllowed
        && !InAppSelfUpdateAvailable
        && ManualInstallerNaming.IsSaveableFlavor(
            SelfUpdateCapability.HasNoSelfUpdateSidecar(AppContext.BaseDirectory),
            SelfUpdateCapability.LooksLikeMacAppBundle(AppContext.BaseDirectory));

    public string InstallKindLabel
    {
        get
        {
            if (IsSnapInstall)
            {
                return "Snap";
            }

            if (SelfUpdateCapability.HasNoSelfUpdateSidecar(AppContext.BaseDirectory))
            {
                return "MSI";
            }

            if (InAppSelfUpdateAvailable)
            {
                return "installed";
            }

            if (SelfUpdateCapability.LooksLikeMacAppBundle(AppContext.BaseDirectory))
            {
                return "Mac zip";
            }

            return "dev / unpackaged";
        }
    }

    /// <summary>
    /// True when running inside a Snap (<c>SNAP</c> env). Snap builds update via
    /// snapd, not the Velopack AppImage/Setup feed.
    /// </summary>
    public static bool IsSnapInstall =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SNAP"));

    public bool HasDeferredUpdate
    {
        get
        {
            try
            {
                if (!_appOptions.Current.DeferUpdateUntilExit)
                {
                    return false;
                }

                lock (_gate)
                {
                    if (_deferred is not null)
                    {
                        return true;
                    }
                }

                return GetManager().UpdatePendingRestart is not null;
            }
            catch
            {
                lock (_gate)
                {
                    return _appOptions.Current.DeferUpdateUntilExit && _deferred is not null;
                }
            }
        }
    }

    public string CurrentVersion
    {
        get
        {
            try
            {
                var installed = GetManager().CurrentVersion;
                if (installed is not null)
                {
                    return installed.ToString();
                }
            }
            catch
            {
                // unpackaged / locator unavailable
            }

            return Assembly.GetExecutingAssembly()
                       .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                       ?.InformationalVersion
                   ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
                   ?? "unknown";
        }
    }

    public string UpdateFeedDisplay => ResolveFeedLocation(_appOptions.Current);

    /// <summary>Active Velopack channel (packaged channel unless explicitly overridden).</summary>
    public string UpdateChannelDisplay
    {
        get
        {
            var overrideChannel = ResolveExplicitChannelOverride(
                _appOptions.Current.UpdateChannel,
                _appOptions.Current.UpdateChannelUserSet);
            if (overrideChannel is not null)
            {
                return overrideChannel;
            }

            try
            {
                var packaged = Velopack.Locators.VelopackLocator.Current?.Channel;
                if (!string.IsNullOrWhiteSpace(packaged))
                {
                    return packaged;
                }
            }
            catch
            {
                // unpackaged / locator unavailable
            }

            return SelfUpdateCapability.FallbackChannel(
                CurrentVersion,
                OperatingSystem.IsMacOS(),
                OperatingSystem.IsLinux());
        }
    }

    public DateTimeOffset? LastCheckUtc => _lastCheckUtc ?? _appOptions.Current.LastUpdateCheckUtc;

    public string? LastCheckStatus => _lastCheckStatus;

    public bool CanApplyWithoutElevation
    {
        get
        {
            try
            {
                var root = Velopack.Locators.VelopackLocator.Current?.RootAppDir;
                if (string.IsNullOrWhiteSpace(root))
                {
                    return true;
                }

                return IsPathWritable(root);
            }
            catch
            {
                return true;
            }
        }
    }

    public async Task<AppUpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        await _appOptions.EnsureLoadedAsync();
        var checkedUtc = DateTimeOffset.UtcNow;
        if (!UpdateChecksAllowed)
        {
            return new AppUpdateCheckResult(
                null,
                checkedUtc,
                "Update checks are disabled for this installation.");
        }

        _lastCheckUtc = checkedUtc;

        try
        {
            if (IsSnapInstall)
            {
                lock (_gate)
                {
                    _lastChecked = null;
                }

                return await PersistCheckAsync(
                    checkedUtc,
                    update: null,
                    "Snap install — updates via snap refresh (not Velopack).");
            }

            var manager = GetManager();
            if (!manager.IsInstalled)
            {
                return await CheckFeedWithoutApplyAsync(checkedUtc).ConfigureAwait(false);
            }

            UpdateInfo? update;
            try
            {
                update = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
            }
            catch (NotInstalledException)
            {
                return await CheckFeedWithoutApplyAsync(checkedUtc).ConfigureAwait(false);
            }

            lock (_gate)
            {
                _lastChecked = update;
            }

            if (update is null)
            {
                return await PersistCheckAsync(
                    checkedUtc,
                    update: null,
                    $"Up to date ({CurrentVersion}).");
            }

            var info = WithManualInstaller(ToInfo(update));
            return await PersistCheckAsync(
                checkedUtc,
                info,
                DescribeAvailableUpdate(info));
        }
        catch (Exception ex)
        {
            var status = $"Update check failed: {ex.Message}";
            _lastCheckStatus = status;
            await PersistLastCheckUtcAsync(checkedUtc);
            await DodaluLog.ErrorAsync("Could not check for Dodalu updates", ex);
            return new AppUpdateCheckResult(null, checkedUtc, status);
        }
    }

    public async Task DownloadAndDeferUntilExitAsync(
        AppUpdateInfo update,
        IProgress<int>? downloadProgress = null,
        CancellationToken cancellationToken = default)
    {
        EnsureCanApply();
        var manager = GetManager();

        UpdateInfo? remote;
        lock (_gate)
        {
            remote = _lastChecked;
        }

        if (remote is null
            || !VersionsMatch(remote.TargetFullRelease.Version?.ToString(), update.Version))
        {
            remote = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
        }

        if (remote is null
            || !VersionsMatch(remote.TargetFullRelease.Version?.ToString(), update.Version))
        {
            throw new InvalidOperationException(
                $"Could not download update {update.Version} - it is no longer available from the feed.");
        }

        await manager.DownloadUpdatesAsync(
                remote,
                progress: percent => downloadProgress?.Report(percent),
                cancelToken: cancellationToken)
            .ConfigureAwait(false);

        lock (_gate)
        {
            _deferred = remote;
            _lastChecked = remote;
        }

        var settings = _appOptions.Current;
        settings.DeferUpdateUntilExit = true;
        await _appOptions.SaveAsync(settings);

        var pending = manager.UpdatePendingRestart;
        await DodaluLog.InfoAsync(
            "Deferred Dodalu update downloaded; will apply on last instance exit",
            new Dictionary<string, string?>
            {
                ["version"] = update.Version,
                ["pendingRestart"] = pending?.Version?.ToString() ?? "<null>",
                ["needsElevation"] = (!CanApplyWithoutElevation).ToString()
            });
    }

    public async Task DownloadManualInstallerAsync(
        AppUpdateInfo update,
        string destinationPath,
        IProgress<int>? downloadProgress = null,
        CancellationToken cancellationToken = default)
    {
        if (!UpdateChecksAllowed)
        {
            throw new InvalidOperationException("Update checks are disabled for this installation.");
        }

        var fileName = update.ManualInstallerFileName
                       ?? ManualInstallerNaming.FileName(
                           update.Version,
                           SelfUpdateCapability.HasNoSelfUpdateSidecar(AppContext.BaseDirectory),
                           SelfUpdateCapability.LooksLikeMacAppBundle(AppContext.BaseDirectory));
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new InvalidOperationException("This install has no installer file to save.");
        }

        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            throw new InvalidOperationException("Choose a folder to save the installer.");
        }

        var destDir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(destDir))
        {
            Directory.CreateDirectory(destDir);
        }

        var feed = ResolveFeedLocation(_appOptions.Current);
        var source = await ResolveInstallerLocationAsync(feed, fileName, cancellationToken)
            .ConfigureAwait(false);
        await CopyInstallerToAsync(source, destinationPath, downloadProgress, cancellationToken)
            .ConfigureAwait(false);

        downloadProgress?.Report(100);
        await DodaluLog.InfoAsync(
            "Saved Dodalu installer (not run)",
            new Dictionary<string, string?>
            {
                ["version"] = update.Version,
                ["fileName"] = fileName,
                ["destination"] = destinationPath
            });
    }

    public bool TryApplyDeferredOnLastInstanceExit()
    {
        try
        {
            if (!InAppSelfUpdateAvailable)
            {
                return false;
            }

            var manager = GetManager();

            if (!_appOptions.Current.DeferUpdateUntilExit)
            {
                return false;
            }

            UpdateInfo? pending;
            lock (_gate)
            {
                pending = _deferred;
            }

            var asset = pending?.TargetFullRelease ?? manager.UpdatePendingRestart;
            if (asset is null)
            {
                ClearDeferFlagBlocking();
                _ = DodaluLog.InfoAsync(
                    "Defer-on-exit was set but no downloaded package is pending");
                return false;
            }

            _ = DodaluLog.InfoAsync(
                "Applying deferred Dodalu update on exit",
                new Dictionary<string, string?>
                {
                    ["version"] = asset.Version?.ToString(),
                    ["needsElevation"] = (!CanApplyWithoutElevation).ToString()
                });

            // Clear before apply so a cancelled/failed elevation does not loop forever
            // on every subsequent exit. ApplyUpdatesAndExit is silent (no pkexec) and
            // cannot update a root-owned /opt AppImage — use non-silent WaitExit.
            ClearDeferFlagBlocking();
            manager.WaitExitThenApplyUpdates(
                asset,
                silent: false,
                restart: true);
            Environment.Exit(0);
            return true;
        }
        catch (Exception ex)
        {
            ClearDeferFlagBlocking();
            _ = DodaluLog.ErrorAsync("Could not apply deferred Dodalu update", ex);
            return false;
        }
    }

    public async Task ApplyAndRestartAsync(
        AppUpdateInfo update,
        IProgress<int>? downloadProgress = null,
        IProgress<string>? phase = null,
        CancellationToken cancellationToken = default)
    {
        EnsureCanApply();
        var manager = GetManager();

        UpdateInfo? remote;
        lock (_gate)
        {
            remote = _lastChecked;
        }

        if (remote is null
            || !VersionsMatch(remote.TargetFullRelease.Version?.ToString(), update.Version))
        {
            remote = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
        }

        if (remote is null
            || !VersionsMatch(remote.TargetFullRelease.Version?.ToString(), update.Version))
        {
            throw new InvalidOperationException(
                $"Could not download update {update.Version} - it is no longer available from the feed.");
        }

        // Avoid a stuck defer flag if the user chose Update now after Update on exit.
        await ClearDeferFlagAsync().ConfigureAwait(false);

        phase?.Report($"Downloading Dodalu {update.Version}…");
        await manager.DownloadUpdatesAsync(
                remote,
                progress: percent => downloadProgress?.Report(percent),
                cancelToken: cancellationToken)
            .ConfigureAwait(false);

        phase?.Report(
            CanApplyWithoutElevation
                ? "Applying update and restarting…"
                : "Applying update (approve the password prompt if shown)…");

        // Non-silent (pkexec may appear for /opt .deb installs). Does not return.
        manager.ApplyUpdatesAndRestart(remote.TargetFullRelease);
    }

    private async Task ClearDeferFlagAsync()
    {
        ClearDeferFlagBlocking();
        await Task.CompletedTask.ConfigureAwait(false);
    }

    private void ClearDeferFlagBlocking()
    {
        try
        {
            _appOptions.EnsureLoadedAsync().GetAwaiter().GetResult();
            var settings = _appOptions.Current;
            if (settings.DeferUpdateUntilExit)
            {
                settings.DeferUpdateUntilExit = false;
                _appOptions.SaveAsync(settings).GetAwaiter().GetResult();
            }
        }
        catch
        {
            // Best effort — apply path must continue.
        }

        lock (_gate)
        {
            _deferred = null;
        }
    }

    public static string ResolveFeedLocation(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.UpdateFeedUrl))
        {
            return settings.UpdateFeedUrl.Trim();
        }

        return DefaultReleasesUrl;
    }

    private static bool VersionsMatch(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return Version.TryParse(left, out var a)
               && Version.TryParse(right, out var b)
               && a == b;
    }

    private async Task<AppUpdateCheckResult> PersistCheckAsync(
        DateTimeOffset checkedUtc,
        AppUpdateInfo? update,
        string status)
    {
        _lastCheckStatus = status;
        await PersistLastCheckUtcAsync(checkedUtc);
        return new AppUpdateCheckResult(update, checkedUtc, status);
    }

    private async Task PersistLastCheckUtcAsync(DateTimeOffset checkedUtc)
    {
        var settings = _appOptions.Current;
        settings.LastUpdateCheckUtc = checkedUtc;
        await _appOptions.SaveAsync(settings);
    }

    private void EnsureCanApply()
    {
        if (!InAppSelfUpdateAvailable)
        {
            throw new InvalidOperationException(
                "This install cannot apply in-app updates. Download a newer build from GitHub Releases.");
        }
    }

    private async Task<AppUpdateCheckResult> CheckFeedWithoutApplyAsync(DateTimeOffset checkedUtc)
    {
        lock (_gate)
        {
            _lastChecked = null;
        }

        try
        {
            var json = await ReadChannelFeedJsonAsync(
                    ResolveFeedLocation(_appOptions.Current),
                    UpdateChannelDisplay)
                .ConfigureAwait(false);
            var newer = FindNewerFromFeedJson(json, CurrentVersion);
            if (newer is null)
            {
                return await PersistCheckAsync(
                    checkedUtc,
                    update: null,
                    $"Up to date ({CurrentVersion}).");
            }

            var info = WithManualInstaller(newer);
            return await PersistCheckAsync(
                checkedUtc,
                info,
                DescribeAvailableUpdate(info));
        }
        catch (Exception ex)
        {
            var status = $"Update check failed: {ex.Message}";
            _lastCheckStatus = status;
            await PersistLastCheckUtcAsync(checkedUtc);
            await DodaluLog.ErrorAsync("Could not check the Dodalu update feed", ex);
            return new AppUpdateCheckResult(null, checkedUtc, status);
        }
    }

    internal static AppUpdateInfo? FindNewerFromFeedJson(string? feedJson, string currentVersion)
    {
        if (string.IsNullOrWhiteSpace(feedJson)
            || !SemanticVersion.TryParse(StripBuildMetadata(currentVersion), out var current))
        {
            return null;
        }

        VelopackAssetFeed feed;
        try
        {
            feed = VelopackAssetFeed.FromJson(feedJson);
        }
        catch
        {
            return null;
        }

        VelopackAsset? latest = null;
        foreach (var asset in feed.Assets ?? [])
        {
            if (asset.Type is not (VelopackAssetType.Full or VelopackAssetType.Portable)
                || asset.Version is null)
            {
                continue;
            }

            if (latest is null || IsNewerProductVersion(asset.Version, latest.Version))
            {
                latest = asset;
            }
        }

        if (latest?.Version is null || !IsNewerProductVersion(latest.Version, current))
        {
            return null;
        }

        return new AppUpdateInfo(
            Version: latest.Version.ToString() ?? "unknown",
            ReleaseNotesHtml: latest.NotesHTML,
            IsDownloaded: false);
    }

    private static string StripBuildMetadata(string version)
    {
        var plus = version.IndexOf('+');
        return plus < 0 ? version.Trim() : version[..plus].Trim();
    }

    private static bool IsNewerProductVersion(SemanticVersion candidate, SemanticVersion current)
    {
        var left = candidate.ToNormalizedString();
        var right = current.ToNormalizedString();
        if (ProductReleaseVersion.TryParse(left, out _)
            && ProductReleaseVersion.TryParse(right, out _))
        {
            return ProductReleaseVersion.Compare(left, right) > 0;
        }

        return candidate > current;
    }

    private async Task<string?> ReadChannelFeedJsonAsync(string feed, string channel)
    {
        var fileName = $"releases.{channel}.json";
        if (GitHubReleaseAssets.TryParseRepository(feed, out var owner, out var repo))
        {
            return await ReadGitHubAssetTextAsync(
                    owner,
                    repo,
                    fileName,
                    GitHubReleaseAssets.ChannelIsPrerelease(channel),
                    cancellationToken: default)
                .ConfigureAwait(false);
        }

        if (IsLocalFeedPath(feed))
        {
            var path = feed.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                ? new Uri(feed).LocalPath
                : feed;
            var full = Path.Combine(path, fileName);
            return File.Exists(full) ? await File.ReadAllTextAsync(full).ConfigureAwait(false) : null;
        }

        var baseUri = feed.TrimEnd('/') + "/";
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        return await client.GetStringAsync(new Uri(new Uri(baseUri), fileName)).ConfigureAwait(false);
    }

    private UpdateManager GetManager()
    {
        var feed = ResolveFeedLocation(_appOptions.Current);
        // Velopack docs: leave ExplicitChannel null so the app follows the channel
        // it was packed with (--channel linux-beta / win-beta / …). Settings can
        // override when UpdateChannelUserSet is true (gear → Updates).
        var options = new UpdateOptions();
        var overrideChannel = ResolveExplicitChannelOverride(
            _appOptions.Current.UpdateChannel,
            _appOptions.Current.UpdateChannelUserSet);
        if (overrideChannel is not null)
        {
            options.ExplicitChannel = overrideChannel;
        }

        var gitHubChannel = overrideChannel ?? InstalledOrFallbackChannel();
        var key = $"{feed}|{overrideChannel ?? "*packaged*"}|{GitHubReleaseAssets.ChannelIsPrerelease(gitHubChannel)}";
        if (_manager is not null && string.Equals(_managerFeedKey, key, StringComparison.Ordinal))
        {
            return _manager;
        }

        var source = CreateSource(feed, GitHubReleaseAssets.ChannelIsPrerelease(gitHubChannel));
        _manager = new UpdateManager(source, options);
        _managerFeedKey = key;
        return _manager;
    }

    /// <summary>
    /// Returns an ExplicitChannel override, or null to use the packaged channel.
    /// </summary>
    internal static string? ResolveExplicitChannelOverride(string? settingsChannel, bool userSet)
    {
        if (!userSet || string.IsNullOrWhiteSpace(settingsChannel))
        {
            return null;
        }

        return settingsChannel.Trim();
    }

    private static IUpdateSource CreateSource(string feed, bool gitHubPrerelease)
    {
        if (GitHubReleaseAssets.TryParseRepository(feed, out _, out _))
        {
            return new GithubSource(feed.Trim().TrimEnd('/'), null!, gitHubPrerelease, null!);
        }

        if (IsLocalFeedPath(feed))
        {
            var path = feed.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                ? new Uri(feed).LocalPath
                : feed;
            return new SimpleFileSource(new DirectoryInfo(path));
        }

        return new SimpleWebSource(feed);
    }

    private static string InstalledOrFallbackChannel()
    {
        try
        {
            var packaged = Velopack.Locators.VelopackLocator.Current?.Channel;
            if (!string.IsNullOrWhiteSpace(packaged))
            {
                return packaged;
            }
        }
        catch
        {
            // unpackaged / locator unavailable
        }

        return SelfUpdateCapability.FallbackChannel(
            AssemblyVersionString(),
            OperatingSystem.IsMacOS(),
            OperatingSystem.IsLinux());
    }

    private static string AssemblyVersionString() =>
        Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion
        ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
        ?? "unknown";

    private async Task<string> ResolveInstallerLocationAsync(
        string feed,
        string fileName,
        CancellationToken cancellationToken)
    {
        if (!GitHubReleaseAssets.TryParseRepository(feed, out var owner, out var repo))
        {
            return ManualInstallerNaming.CombineFeedLocation(feed, fileName);
        }

        var url = await FindGitHubAssetUrlAsync(
                owner,
                repo,
                fileName,
                GitHubReleaseAssets.ChannelIsPrerelease(UpdateChannelDisplay),
                cancellationToken)
            .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new FileNotFoundException(
                $"Could not find {fileName} on the GitHub Release.",
                fileName);
        }

        return url;
    }

    private static async Task<string?> ReadGitHubAssetTextAsync(
        string owner,
        string repo,
        string assetName,
        bool prerelease,
        CancellationToken cancellationToken)
    {
        var url = await FindGitHubAssetUrlAsync(owner, repo, assetName, prerelease, cancellationToken)
            .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        using var client = CreateGitHubClient();
        return await client.GetStringAsync(new Uri(url), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string?> FindGitHubAssetUrlAsync(
        string owner,
        string repo,
        string assetName,
        bool prerelease,
        CancellationToken cancellationToken)
    {
        using var client = CreateGitHubClient();
        var api = $"https://api.github.com/repos/{owner}/{repo}/releases?per_page=20";
        var json = await client.GetStringAsync(new Uri(api), cancellationToken).ConfigureAwait(false);
        return GitHubReleaseAssets.FindAssetUrl(json, assetName, prerelease);
    }

    private static HttpClient CreateGitHubClient() =>
        new()
        {
            Timeout = TimeSpan.FromSeconds(20),
            DefaultRequestHeaders =
            {
                { "User-Agent", "Dodalu" },
                { "Accept", "application/vnd.github+json" }
            }
        };

    private static bool IsLocalFeedPath(string feed)
    {
        if (feed.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (feed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || feed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return Directory.Exists(feed) || feed.Contains(Path.DirectorySeparatorChar) || feed.Contains('/');
    }

    private static bool IsPathWritable(string directory)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                return false;
            }

            var probe = Path.Combine(directory, $".dodalu-write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static AppUpdateInfo ToInfo(UpdateInfo update) =>
        new(
            Version: update.TargetFullRelease.Version?.ToString() ?? "unknown",
            ReleaseNotesHtml: update.TargetFullRelease.NotesHTML,
            IsDownloaded: false);

    private AppUpdateInfo WithManualInstaller(AppUpdateInfo info)
    {
        if (InAppSelfUpdateAvailable || !string.IsNullOrWhiteSpace(info.ManualInstallerFileName))
        {
            return info;
        }

        var name = ManualInstallerNaming.FileName(
            info.Version,
            SelfUpdateCapability.HasNoSelfUpdateSidecar(AppContext.BaseDirectory),
            SelfUpdateCapability.LooksLikeMacAppBundle(AppContext.BaseDirectory));
        return name is null ? info : info with { ManualInstallerFileName = name };
    }

    private string DescribeAvailableUpdate(AppUpdateInfo info)
    {
        if (InAppSelfUpdateAvailable)
        {
            return $"Update available: {info.Version}.";
        }

        if (!string.IsNullOrWhiteSpace(info.ManualInstallerFileName))
        {
            return $"Update available: {info.Version}. Save the installer to a folder — Dodalu will not run it.";
        }

        return $"Update available: {info.Version}. This install cannot apply it — download it from GitHub Releases.";
    }

    private static async Task CopyInstallerToAsync(
        string source,
        string destinationPath,
        IProgress<int>? downloadProgress,
        CancellationToken cancellationToken)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            using var response = await client.GetAsync(
                    uri,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);
            await using var output = new FileStream(
                destinationPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None);
            await CopyWithProgressAsync(input, output, total, downloadProgress, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var local = source.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            ? new Uri(source).LocalPath
            : source;
        if (!File.Exists(local))
        {
            throw new FileNotFoundException(
                $"Could not find {Path.GetFileName(local)} on the update feed.",
                local);
        }

        var size = new FileInfo(local).Length;
        await using (var input = File.OpenRead(local))
        await using (var output = new FileStream(
                         destinationPath,
                         FileMode.Create,
                         FileAccess.Write,
                         FileShare.None))
        {
            await CopyWithProgressAsync(input, output, size, downloadProgress, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private static async Task CopyWithProgressAsync(
        Stream input,
        Stream output,
        long? totalBytes,
        IProgress<int>? downloadProgress,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        long copied = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            copied += read;
            if (totalBytes is > 0)
            {
                downloadProgress?.Report((int)Math.Clamp(copied * 100 / totalBytes.Value, 0, 99));
            }
        }
    }
}
