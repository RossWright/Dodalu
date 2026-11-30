using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class LaunchArgumentsTests
{
    [Theory]
    [InlineData(new[] { "--open", @"C:\Work\Alpha" }, @"C:\Work\Alpha")]
    [InlineData(new[] { "-open", @"C:\Work\Beta" }, @"C:\Work\Beta")]
    [InlineData(new[] { "--OPEN", @"""C:\Work\Gamma""" }, @"C:\Work\Gamma")]
    [InlineData(new[] { "--unrelated", "--open", @"/home/me/proj" }, @"/home/me/proj")]
    public void TryGetOpenProjectRoot_reads_flag(string[] args, string expected)
    {
        Assert.Equal(expected, LaunchArguments.TryGetOpenProjectRoot(args));
    }

    [Fact]
    public void TryGetOpenProjectRoot_returns_null_when_missing_path()
    {
        Assert.Null(LaunchArguments.TryGetOpenProjectRoot(["--open"]));
        Assert.Null(LaunchArguments.TryGetOpenProjectRoot(["--unrelated"]));
    }

    [Fact]
    public void FormatOpenProjectArguments_quotes_path()
    {
        Assert.Equal(
            @"--open ""C:\Work\Alpha""",
            LaunchArguments.FormatOpenProjectArguments(@"C:\Work\Alpha"));
    }

    [Fact]
    public void Configure_sets_OpenProjectRoot()
    {
        LaunchArguments.Configure(["--open", @"C:\Work\Configured"]);
        Assert.Equal(@"C:\Work\Configured", LaunchArguments.OpenProjectRoot);

        LaunchArguments.Configure(["--unrelated"]);
        Assert.Null(LaunchArguments.OpenProjectRoot);
    }

    [Theory]
    [InlineData(new[] { "--leave-mcp" }, true)]
    [InlineData(new[] { "--no-mcp-repair" }, true)]
    [InlineData(new[] { "leave-mcp" }, true)]
    [InlineData(new[] { "--open", @"C:\Work\X", "--leave-mcp" }, true)]
    [InlineData(new[] { "--open", @"C:\Work\X" }, false)]
    [InlineData(new string[0], false)]
    public void Configure_sets_LeaveMcp(string[] args, bool expected)
    {
        LaunchArguments.Configure(args);
        Assert.Equal(expected, LaunchArguments.LeaveMcp);
    }

    [Theory]
    [InlineData(new[] { "--uninstall-cleanup" }, true)]
    [InlineData(new[] { "uninstall-cleanup" }, true)]
    [InlineData(new[] { "--open", @"C:\Work\X" }, false)]
    public void HasUninstallCleanupFlag_reads_flag(string[] args, bool expected)
    {
        Assert.Equal(expected, LaunchArguments.HasUninstallCleanupFlag(args));
    }
}
