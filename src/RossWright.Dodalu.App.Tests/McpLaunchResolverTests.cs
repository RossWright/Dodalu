using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class McpLaunchResolverTests
{
    [Fact]
    public void BuildAppImageShimScript_quotes_spaces_and_quotes()
    {
        var script = McpLaunchResolver.BuildAppImageShimScript("/home/me/My App/Dodalu.AppImage");

        Assert.StartsWith("#!/bin/sh", script);
        Assert.Contains("exec '/home/me/My App/Dodalu.AppImage' --mcp \"$@\"", script);

        var withQuote = McpLaunchResolver.BuildAppImageShimScript("/tmp/o'reilly/Dodalu.AppImage");
        Assert.Contains(@"exec '/tmp/o'\''reilly/Dodalu.AppImage' --mcp ""$@""", withQuote);
    }

    [Fact]
    public void SnapMcpWrapperPath_uses_snap_bin_command()
    {
        Assert.Equal("/snap/bin/dodalu.mcp", McpLaunchResolver.SnapMcpWrapperPath("dodalu"));
        Assert.Equal("/snap/bin/dodalu.mcp", McpLaunchResolver.SnapMcpWrapperPath(" dodalu "));
    }

    [Fact]
    public void IsEphemeralAppImageMount_detects_fuse_mount()
    {
        Assert.True(McpLaunchResolver.IsEphemeralAppImageMount(
            "/tmp/.mount_DodalumaMCOO/usr/bin/RossWright.Dodalu.Mcp"));
        Assert.False(McpLaunchResolver.IsEphemeralAppImageMount("/opt/Dodalu/dodalu-mcp"));
        Assert.False(McpLaunchResolver.IsEphemeralAppImageMount(
            "/home/me/src/RossWright.Dodalu.App/bin/Debug/net10.0/RossWright.Dodalu.Mcp"));
    }

    [Fact]
    public void EnsureUserAppImageShim_writes_executable_script()
    {
        var folder = Path.Combine(Path.GetTempPath(), "dodalu-mcp-shim-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            DodaluLocalState.SetRootOverride(folder);
            var appImage = Path.Combine(folder, "Dodalu-linux-beta.AppImage");
            File.WriteAllText(appImage, "fake");

            var shim = McpLaunchResolver.EnsureUserAppImageShim(appImage);

            Assert.Equal(McpLaunchResolver.UserMcpShimPath, shim);
            Assert.True(File.Exists(shim));
            var text = File.ReadAllText(shim);
            Assert.Contains(appImage, text);
            Assert.Contains("--mcp", text);
            if (!OperatingSystem.IsWindows())
            {
                var mode = File.GetUnixFileMode(shim);
                Assert.True(mode.HasFlag(UnixFileMode.UserExecute));
            }

            var again = McpLaunchResolver.EnsureUserAppImageShim(appImage);
            Assert.Equal(shim, again);
        }
        finally
        {
            DodaluLocalState.SetRootOverride(null);
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(new[] { "--mcp" }, true)]
    [InlineData(new[] { "--MCP" }, true)]
    [InlineData(new[] { "mcp" }, true)]
    [InlineData(new[] { "--open", "/tmp/p" }, false)]
    [InlineData(new string[0], false)]
    public void HasMcpStdioFlag_reads_dispatch_switch(string[] args, bool expected)
    {
        Assert.Equal(expected, McpLaunchResolver.HasMcpStdioFlag(args));
    }
}
