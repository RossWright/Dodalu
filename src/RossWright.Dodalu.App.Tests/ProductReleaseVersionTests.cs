using RossWright.Dodalu.App.Services.Updates;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class ProductReleaseVersionTests
{
    [Theory]
    [InlineData("2026.0.0-19.0", ReleaseLane.Alpha, 19, 0)]
    [InlineData("v2026.0.0-19.1", ReleaseLane.Alpha, 19, 1)]
    [InlineData("2026.0.0-19", ReleaseLane.Beta, 19, 0)]
    [InlineData("2026.0.0-beta.18", ReleaseLane.Beta, 18, 0)]
    [InlineData("2026.0.0-alpha.1", ReleaseLane.Alpha, 1, 0)]
    [InlineData("2026.0.0", ReleaseLane.Stable, 0, 0)]
    public void Parse_recognizes_numeric_and_legacy_labels(
        string version,
        ReleaseLane lane,
        int train,
        int attempt)
    {
        var parsed = ProductReleaseVersion.Parse(version);
        Assert.Equal(2026, parsed.Year);
        Assert.Equal(0, parsed.Major);
        Assert.Equal(0, parsed.Minor);
        Assert.Equal(lane, parsed.Lane);
        Assert.Equal(train, parsed.Train);
        Assert.Equal(attempt, parsed.Attempt);
    }

    [Fact]
    public void Canonical_string_drops_legacy_words()
    {
        Assert.Equal("2026.0.0-19.0", ProductReleaseVersion.Parse("2026.0.0-19.0").ToCanonicalString());
        Assert.Equal("2026.0.0-19", ProductReleaseVersion.Parse("2026.0.0-19").ToCanonicalString());
        Assert.Equal("2026.0.0-18", ProductReleaseVersion.Parse("2026.0.0-beta.18").ToCanonicalString());
        Assert.Equal("2026.0.0", ProductReleaseVersion.Parse("2026.0.0").ToCanonicalString());
    }

    [Fact]
    public void Compare_follows_train_then_lane_not_semver()
    {
        Assert.True(ProductReleaseVersion.Compare("2026.0.0-19", "2026.0.0-beta.18") > 0);
        Assert.True(ProductReleaseVersion.Compare("2026.0.0-19", "2026.0.0-19.0") > 0);
        Assert.True(ProductReleaseVersion.Compare("2026.0.0-19.1", "2026.0.0-19.0") > 0);
        Assert.True(ProductReleaseVersion.Compare("2026.0.0-20.0", "2026.0.0-19") > 0);
        Assert.True(ProductReleaseVersion.Compare("2026.0.0", "2026.0.0-19") > 0);
        Assert.Equal(0, ProductReleaseVersion.Compare("2026.0.0-beta.18", "2026.0.0-18"));
    }

    [Fact]
    public void NextAlpha_continues_the_open_train()
    {
        Assert.Equal(
            "2026.0.0-19.0",
            ProductReleaseVersion.NextAlpha(["2026.0.0-beta.18"]).ToCanonicalString());
        Assert.Equal(
            "2026.0.0-19.1",
            ProductReleaseVersion.NextAlpha(["2026.0.0-beta.18", "2026.0.0-19.0"]).ToCanonicalString());
        Assert.Equal(
            "2026.0.0-20.0",
            ProductReleaseVersion.NextAlpha(["2026.0.0-19", "2026.0.0-19.2"]).ToCanonicalString());
        Assert.Equal(
            "2026.0.0-19.0",
            ProductReleaseVersion.NextAlpha(["2026.0.0-beta.18", "2026.0.0-alpha.1"]).ToCanonicalString());
    }

    [Fact]
    public void Promote_strips_the_attempt_then_the_train()
    {
        Assert.Equal("2026.0.0-19", ProductReleaseVersion.Parse("2026.0.0-19.2").ToBeta().ToCanonicalString());
        Assert.Equal("2026.0.0", ProductReleaseVersion.Parse("2026.0.0-19").ToStable().ToCanonicalString());
        Assert.Equal("2026.0.0", ProductReleaseVersion.Parse("2026.0.0-beta.18").ToStable().ToCanonicalString());
    }

    [Theory]
    [InlineData("2026.0.0-beta.18", "26.0.18")]
    [InlineData("2026.0.0-19.0", "26.0.1900")]
    [InlineData("2026.0.0-19.1", "26.0.1901")]
    [InlineData("2026.0.0-19", "26.0.1999")]
    [InlineData("2026.0.0", "26.0.50000")]
    public void Msi_product_version_stays_ordered(string market, string msi)
    {
        Assert.Equal(msi, ProductReleaseVersion.ToMsiProductVersion(market));
    }
}
