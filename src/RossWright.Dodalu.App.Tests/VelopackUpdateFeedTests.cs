using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services.Updates;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class VelopackUpdateFeedTests
{
    [Fact]
    public void ResolveFeedLocation_prefers_settings_over_default()
    {
        var settings = new AppSettings { UpdateFeedUrl = @"C:\feeds\dodalu" };
        Assert.Equal(@"C:\feeds\dodalu", VelopackUpdateService.ResolveFeedLocation(settings));
    }

    [Fact]
    public void ResolveFeedLocation_falls_back_to_public_default_when_empty()
    {
        var settings = new AppSettings { UpdateFeedUrl = "   " };
        Assert.Equal(
            VelopackUpdateService.DefaultReleasesUrl,
            VelopackUpdateService.ResolveFeedLocation(settings));
    }

    [Theory]
    [InlineData(null, false, null)]
    [InlineData("linux-stable", false, null)]
    [InlineData("linux-beta", false, null)]
    [InlineData(null, true, null)]
    [InlineData("", true, null)]
    [InlineData("linux-stable", true, "linux-stable")]
    [InlineData("linux-beta", true, "linux-beta")]
    [InlineData("win-beta", true, "win-beta")]
    public void ResolveExplicitChannelOverride_requires_user_set(
        string? settingsChannel,
        bool userSet,
        string? expected)
    {
        Assert.Equal(
            expected,
            VelopackUpdateService.ResolveExplicitChannelOverride(settingsChannel, userSet));
    }
}

public sealed class GitHubReleaseAssetsTests
{
    [Theory]
    [InlineData("https://github.com/RossWright/Dodalu", "RossWright", "Dodalu")]
    [InlineData("https://github.com/RossWright/Dodalu/", "RossWright", "Dodalu")]
    [InlineData("https://github.com/RossWright/Dodalu.git", "RossWright", "Dodalu")]
    public void TryParseRepository_accepts_a_repo_url(string url, string owner, string name)
    {
        Assert.True(GitHubReleaseAssets.TryParseRepository(url, out var parsedOwner, out var parsedName));
        Assert.Equal(owner, parsedOwner);
        Assert.Equal(name, parsedName);
    }

    [Theory]
    [InlineData("https://dodalu.com/feed/")]
    [InlineData("https://github.com/RossWright/Dodalu/releases")]
    [InlineData(@"C:\feeds\dodalu")]
    public void TryParseRepository_rejects_feeds_and_extra_paths(string url)
    {
        Assert.False(GitHubReleaseAssets.TryParseRepository(url, out _, out _));
    }

    [Theory]
    [InlineData("win-stable", false)]
    [InlineData("linux-beta", true)]
    [InlineData("osx-alpha", true)]
    [InlineData(null, false)]
    public void ChannelIsPrerelease_follows_the_lane(string? channel, bool expected)
    {
        Assert.Equal(expected, GitHubReleaseAssets.ChannelIsPrerelease(channel));
    }

    [Fact]
    public void FindAssetUrl_skips_drafts_and_the_other_lane()
    {
        const string json = """
            [
              {
                "draft": true,
                "prerelease": false,
                "assets": [{ "name": "releases.win-stable.json", "browser_download_url": "https://example.invalid/draft" }]
              },
              {
                "draft": false,
                "prerelease": true,
                "assets": [{ "name": "releases.win-stable.json", "browser_download_url": "https://example.invalid/beta" }]
              },
              {
                "draft": false,
                "prerelease": false,
                "assets": [{ "name": "releases.win-stable.json", "browser_download_url": "https://example.invalid/stable" }]
              }
            ]
            """;

        Assert.Equal(
            "https://example.invalid/stable",
            GitHubReleaseAssets.FindAssetUrl(json, "releases.win-stable.json", prerelease: false));
        Assert.Equal(
            "https://example.invalid/beta",
            GitHubReleaseAssets.FindAssetUrl(json, "releases.win-stable.json", prerelease: true));
    }
}
