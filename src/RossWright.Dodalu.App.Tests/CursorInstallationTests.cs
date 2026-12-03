using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class CursorInstallationTests
{
    [Fact]
    public void Rewritten_snap_home_is_not_the_cursor_config_path()
    {
        const string real = "/home/ross";
        const string rewritten = "/home/ross/snap/dodalu/x1";
        var home = SnapUserHome.Resolve(real, rewritten);
        var decoy = Path.Combine(rewritten, ".cursor");

        Assert.Equal("/home/ross/.cursor/mcp.json", CursorInstallation.ConfigFile(home));
        Assert.False(CursorInstallation.IsPresent(
            home,
            includeHostFs: true,
            pathExists: path => path == decoy || path == Path.Combine(decoy, "mcp.json")));
    }

    [Theory]
    [InlineData("/home/ross/.cursor")]
    [InlineData("/home/ross/.cursor/mcp.json")]
    [InlineData("/home/ross/.local/bin/cursor")]
    [InlineData("/home/ross/.local/bin/cursor-agent")]
    [InlineData("/usr/bin/cursor")]
    [InlineData("/usr/share/cursor/cursor")]
    [InlineData("/opt/Cursor/cursor")]
    [InlineData("/snap/bin/cursor")]
    [InlineData("/var/lib/snapd/hostfs/usr/bin/cursor")]
    [InlineData("/var/lib/snapd/hostfs/usr/share/cursor/cursor")]
    [InlineData("/var/lib/snapd/hostfs/opt/Cursor/cursor")]
    public void One_visible_candidate_counts_as_installed(string hit)
    {
        Assert.True(CursorInstallation.IsPresent(
            "/home/ross",
            includeHostFs: true,
            pathExists: path => path == hit));
    }

    [Fact]
    public void Hostfs_mirror_is_used_only_inside_a_snap()
    {
        var inside = CursorInstallation.CandidatePaths("/home/ross", includeHostFs: true);
        var outside = CursorInstallation.CandidatePaths("/home/ross", includeHostFs: false);

        Assert.Contains("/var/lib/snapd/hostfs/usr/bin/cursor", inside);
        Assert.Contains("/snap/bin/cursor", inside);
        Assert.DoesNotContain("/var/lib/snapd/hostfs/snap/bin/cursor", inside);
        Assert.DoesNotContain("/var/lib/snapd/hostfs/usr/bin/cursor", outside);
        Assert.False(CursorInstallation.IsPresent(
            "/home/ross",
            includeHostFs: false,
            pathExists: path => path == "/var/lib/snapd/hostfs/usr/bin/cursor"));
    }

    [Fact]
    public void Nothing_visible_is_not_installed()
    {
        Assert.False(CursorInstallation.IsPresent("/home/ross", includeHostFs: true, _ => false));
    }

    [Fact]
    public void Explicit_missing_config_stays_undetected_without_a_probe()
    {
        var missing = Path.Combine(Path.GetTempPath(), "dodalu-no-cursor-" + Guid.NewGuid().ToString("N"), "mcp.json");
        var adapter = new CursorMcpClientAdapter(missing);

        Assert.False(adapter.IsDetected);
    }

    [Fact]
    public void Binary_probe_marks_cursor_detected_when_the_config_file_is_missing()
    {
        var missing = Path.Combine(Path.GetTempPath(), "dodalu-no-cursor-" + Guid.NewGuid().ToString("N"), "mcp.json");
        var adapter = new CursorMcpClientAdapter(missing, () => true);

        Assert.True(adapter.IsDetected);
    }

    [Fact]
    public void Default_client_paths_use_the_real_home()
    {
        var home = SnapUserHome.Current();

        Assert.Equal(CursorInstallation.ConfigFile(home), new CursorMcpClientAdapter().ConfigPath);
        Assert.Equal(Path.Combine(home, ".codex", "config.toml"), new CodexMcpClientAdapter().ConfigPath);
        var configHome = AgentConfigLocations.CurrentConfigHome();
        Assert.Equal(AgentConfigLocations.CopilotMcpFile(configHome), new CopilotMcpClientAdapter().ConfigPath);
        Assert.Equal(AgentConfigLocations.ClaudeConfigFile(configHome), new ClaudeMcpClientAdapter().ConfigPath);
    }

    [Fact]
    public void Snap_config_message_names_the_dot_cursor_plug()
    {
        var message = CursorInstallation.SnapConfigAccessMessage("dodalu");

        Assert.Contains("sudo snap connect dodalu:dot-cursor", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Unreadable_cursor_directory_counts_as_absent()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var root = Path.Combine(Path.GetTempPath(), "dodalu-cursor-deny-" + Guid.NewGuid().ToString("N"));
        var cursor = Path.Combine(root, ".cursor");
        Directory.CreateDirectory(cursor);
        File.WriteAllText(Path.Combine(cursor, "mcp.json"), "{}");
        var previous = File.GetUnixFileMode(root);
        try
        {
            File.SetUnixFileMode(root, UnixFileMode.None);
            Assert.False(CursorInstallation.IsPresent(
                root,
                includeHostFs: false,
                pathExists: path =>
                    path.StartsWith(root, StringComparison.Ordinal)
                    && CursorInstallation.PathExists(path)));
        }
        finally
        {
            File.SetUnixFileMode(
                root,
                previous | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Snapcraft_grants_the_paths_detection_reads()
    {
        var yaml = File.ReadAllText(FindRepoFile(Path.Combine("snap", "snapcraft.yaml")));

        Assert.Contains("dot-cursor:", yaml, StringComparison.Ordinal);
        Assert.Contains("cursor-local-bin:", yaml, StringComparison.Ordinal);
        Assert.Contains("cursor-host-files:", yaml, StringComparison.Ordinal);
        Assert.Contains("- dot-cursor", yaml, StringComparison.Ordinal);
        Assert.Contains("- cursor-local-bin", yaml, StringComparison.Ordinal);
        Assert.Contains("- cursor-host-files", yaml, StringComparison.Ordinal);
        Assert.Contains("$HOME/.cursor", yaml, StringComparison.Ordinal);
        Assert.Contains("$HOME/.local/bin/cursor", yaml, StringComparison.Ordinal);
        Assert.Contains("$HOME/.local/bin/cursor-agent", yaml, StringComparison.Ordinal);
        Assert.Contains("/var/lib/snapd/hostfs/usr/bin/cursor", yaml, StringComparison.Ordinal);
        Assert.Contains("/var/lib/snapd/hostfs/usr/share/cursor", yaml, StringComparison.Ordinal);
        Assert.Contains("/var/lib/snapd/hostfs/opt/Cursor", yaml, StringComparison.Ordinal);
        Assert.Contains("/snap/bin/cursor", yaml, StringComparison.Ordinal);
        Assert.Contains("dot-codex:", yaml, StringComparison.Ordinal);
        Assert.Contains("dot-config-copilot:", yaml, StringComparison.Ordinal);
        Assert.Contains("dot-config-claude:", yaml, StringComparison.Ordinal);
        Assert.Contains("$HOME/.codex", yaml, StringComparison.Ordinal);
        Assert.Contains("$HOME/.config/Code", yaml, StringComparison.Ordinal);
        Assert.Contains("$HOME/.config/Claude", yaml, StringComparison.Ordinal);
        Assert.Contains("- dot-codex", yaml, StringComparison.Ordinal);
        Assert.Contains("- dot-config-copilot", yaml, StringComparison.Ordinal);
        Assert.DoesNotContain("dot-config-code", yaml, StringComparison.Ordinal);
        Assert.Contains("- dot-config-claude", yaml, StringComparison.Ordinal);
    }

    private static string FindRepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException($"Could not find {relative} from {AppContext.BaseDirectory}.");
    }
}
