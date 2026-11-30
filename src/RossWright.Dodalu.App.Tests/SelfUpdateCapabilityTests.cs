using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services.Updates;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class SelfUpdateCapabilityTests
{
    [Theory]
    [InlineData(false, true, false, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, true, false)]
    public void Resolve_requires_velopack_and_rejects_snap_and_sidecar(
        bool isSnap,
        bool velopackInstalled,
        bool sidecar,
        bool expected)
    {
        Assert.Equal(expected, SelfUpdateCapability.Resolve(isSnap, velopackInstalled, sidecar));
    }

    [Fact]
    public void HasNoSelfUpdateSidecar_reads_marker_file()
    {
        var dir = Path.Combine(Path.GetTempPath(), "dodalu-sidecar-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.False(SelfUpdateCapability.HasNoSelfUpdateSidecar(dir));
            File.WriteAllText(Path.Combine(dir, SelfUpdateCapability.NoSelfUpdateSidecarFileName), "");
            Assert.True(SelfUpdateCapability.HasNoSelfUpdateSidecar(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("/Applications/Dodalu.app/Contents/MacOS/", true)]
    [InlineData("/Users/ross/Dodalu.app/Contents/MacOS", true)]
    [InlineData("/home/ross/Code/Dodalu/src/RossWright.Dodalu.App/bin/Debug/net10.0/", false)]
    [InlineData(null, false)]
    public void LooksLikeMacAppBundle_detects_macos_layout(string? directory, bool expected)
    {
        Assert.Equal(expected, SelfUpdateCapability.LooksLikeMacAppBundle(directory));
    }

    [Theory]
    [InlineData(WhenUpdateAvailableModes.DontBother, true, false, false, false)]
    [InlineData(WhenUpdateAvailableModes.TellMe, true, false, false, true)]
    [InlineData(WhenUpdateAvailableModes.TellMe, false, true, false, true)]
    [InlineData(WhenUpdateAvailableModes.TellMe, false, false, true, true)]
    [InlineData(WhenUpdateAvailableModes.TellMe, false, false, false, false)]
    public void ShouldCheckOnStart_skips_dev_and_dont_bother(
        string mode,
        bool canApply,
        bool isSnap,
        bool isMacAppBundle,
        bool expected)
    {
        Assert.Equal(
            expected,
            SelfUpdateCapability.ShouldCheckOnStart(mode, canApply, isSnap, isMacAppBundle));
    }

    [Fact]
    public void ShouldCheckOnStart_checks_msi_unless_phone_home_locked()
    {
        Assert.True(SelfUpdateCapability.ShouldCheckOnStart(
            WhenUpdateAvailableModes.TellMe,
            inAppSelfUpdateAvailable: false,
            isSnap: false,
            isMacAppBundle: false,
            isMsi: true,
            updateChecksAllowed: true));
        Assert.False(SelfUpdateCapability.ShouldCheckOnStart(
            WhenUpdateAvailableModes.TellMe,
            inAppSelfUpdateAvailable: false,
            isSnap: false,
            isMacAppBundle: false,
            isMsi: true,
            updateChecksAllowed: false));
    }

    [Theory]
    [InlineData("2026.0.0-beta.16", true, false, "osx-beta")]
    [InlineData("2026.0.0-alpha.1", true, false, "osx-alpha")]
    [InlineData("2026.0.0", true, false, "osx-stable")]
    [InlineData("2026.0.0-beta.16", false, true, "linux-beta")]
    [InlineData("2026.0.0-alpha.1", false, true, "linux-alpha")]
    [InlineData("2026.0.0", false, false, "win-stable")]
    [InlineData("2026.0.0-alpha.1", false, false, "win-alpha")]
    [InlineData("2026.0.0-19.0", false, false, "win-alpha")]
    [InlineData("2026.0.0-19", false, false, "win-beta")]
    [InlineData("2026.0.0-19.2", true, false, "osx-alpha")]
    [InlineData("2026.0.0-19", false, true, "linux-beta")]
    public void FallbackChannel_follows_os_and_prerelease(
        string version,
        bool isMac,
        bool isLinux,
        string expected)
    {
        Assert.Equal(expected, SelfUpdateCapability.FallbackChannel(version, isMac, isLinux));
    }
}

public sealed class WhenUpdateAvailableModesTests
{
    [Fact]
    public void Normalize_migrates_legacy_checkbox()
    {
        Assert.Equal(WhenUpdateAvailableModes.TellMe, WhenUpdateAvailableModes.Normalize(null, true));
        Assert.Equal(WhenUpdateAvailableModes.DontBother, WhenUpdateAvailableModes.Normalize(null, false));
        Assert.Equal(WhenUpdateAvailableModes.TellMe, WhenUpdateAvailableModes.Normalize(null, null));
    }

    [Fact]
    public void Normalize_prefers_stored_enum()
    {
        Assert.Equal(
            WhenUpdateAvailableModes.InstallNow,
            WhenUpdateAvailableModes.Normalize("installNow", legacyAutoCheck: false));
    }

    [Fact]
    public void Effective_collapses_apply_actions_when_unavailable()
    {
        Assert.Equal(
            WhenUpdateAvailableModes.TellMe,
            WhenUpdateAvailableModes.Effective(WhenUpdateAvailableModes.InstallNow, canApply: false));
        Assert.Equal(
            WhenUpdateAvailableModes.InstallNow,
            WhenUpdateAvailableModes.Effective(WhenUpdateAvailableModes.InstallNow, canApply: true));
    }

    [Fact]
    public void Visible_omits_apply_actions_when_unavailable()
    {
        Assert.Equal(
            [WhenUpdateAvailableModes.DontBother, WhenUpdateAvailableModes.TellMe],
            WhenUpdateAvailableModes.Visible(canApply: false));
        Assert.Equal(
            WhenUpdateAvailableModes.All,
            WhenUpdateAvailableModes.Visible(canApply: true));
    }

    [Fact]
    public void Label_drops_install_wording_when_unavailable()
    {
        Assert.Equal(
            "Tell me about it",
            WhenUpdateAvailableModes.Label(WhenUpdateAvailableModes.TellMe, canApply: false));
        Assert.Equal(
            "Tell me / prompt me to install it",
            WhenUpdateAvailableModes.Label(WhenUpdateAvailableModes.TellMe, canApply: true));
    }
}

public sealed class VelopackFeedPeekTests
{
    private const string FeedJson = """
        {"Assets":[{"PackageId":"Dodalu","Version":"2026.0.0-beta.16","Type":"Full","FileName":"Dodalu-full.nupkg","SHA1":"abc","Size":1}]}
        """;

    [Fact]
    public void FindNewerFromFeedJson_reports_newer_build()
    {
        var update = VelopackUpdateService.FindNewerFromFeedJson(FeedJson, "2026.0.0-beta.15");
        Assert.NotNull(update);
        Assert.Equal("2026.0.0-beta.16", update!.Version);
    }

    [Fact]
    public void FindNewerFromFeedJson_is_null_when_current_matches()
    {
        Assert.Null(VelopackUpdateService.FindNewerFromFeedJson(FeedJson, "2026.0.0-beta.16"));
    }

    [Fact]
    public void FindNewerFromFeedJson_treats_numeric_train_as_newer_than_legacy_beta()
    {
        const string mixed = """
            {"Assets":[
              {"PackageId":"Dodalu","Version":"2026.0.0-beta.18","Type":"Full","FileName":"old.nupkg","SHA1":"abc","Size":1},
              {"PackageId":"Dodalu","Version":"2026.0.0-19","Type":"Full","FileName":"new.nupkg","SHA1":"def","Size":1}
            ]}
            """;
        var update = VelopackUpdateService.FindNewerFromFeedJson(mixed, "2026.0.0-beta.18");
        Assert.NotNull(update);
        Assert.Equal("2026.0.0-19", update!.Version);
    }
}

public sealed class UpdateChecksPolicyTests
{
    [Fact]
    public void AreAllowed_is_false_when_sidecar_exists()
    {
        var dir = Path.Combine(Path.GetTempPath(), "dodalu-phone-home-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.True(UpdateChecksPolicy.AreAllowed(dir, []));
            File.WriteAllText(Path.Combine(dir, UpdateChecksPolicy.NoPhoneHomeSidecarFileName), "");
            Assert.False(UpdateChecksPolicy.AreAllowed(dir, []));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public void AreAllowed_honors_policy_dword(int value, bool expected)
    {
        Assert.Equal(expected, UpdateChecksPolicy.AreAllowed(null, [value]));
    }
}

public sealed class ManualInstallerNamingTests
{
    [Fact]
    public void FileName_uses_published_msi_convention()
    {
        Assert.Equal(
            "Dodalu-2026.0.0-beta.16-win-x64.msi",
            ManualInstallerNaming.FileName("2026.0.0-beta.16", isWindowsMsi: true, isMacAppBundle: false));
    }

    [Fact]
    public void CombineFeedLocation_joins_https_and_rejects_paths()
    {
        Assert.Equal(
            "https://dodalu.com/feed/Dodalu-2026.0.0-beta.16-win-x64.msi",
            ManualInstallerNaming.CombineFeedLocation(
                "https://dodalu.com/feed/",
                "Dodalu-2026.0.0-beta.16-win-x64.msi"));
        Assert.Throws<InvalidOperationException>(() =>
            ManualInstallerNaming.CombineFeedLocation("https://dodalu.com/feed/", "../evil.msi"));
    }
}
