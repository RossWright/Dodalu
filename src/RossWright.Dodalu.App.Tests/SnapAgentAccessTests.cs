using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class SnapAgentAccessTests
{
    [Fact]
    public void Nothing_connected_lists_every_paste_line()
    {
        var prompt = SnapAgentAccess.BuildPrompt(_ => false, " dodalu ");

        Assert.NotNull(prompt);
        Assert.Equal(
            string.Join(Environment.NewLine,
            [
                "sudo snap connect dodalu:dot-cursor",
                "sudo snap connect dodalu:cursor-local-bin",
                "sudo snap connect dodalu:cursor-host-files",
                "sudo snap connect dodalu:dot-codex",
                "sudo snap connect dodalu:dot-config-code",
                "sudo snap connect dodalu:dot-config-claude"
            ]),
            prompt.CopyText);
        Assert.Contains("Cursor — read and write ~/.cursor", prompt.Message, StringComparison.Ordinal);
        Assert.Contains("Codex — read and write ~/.codex", prompt.Message, StringComparison.Ordinal);
        Assert.Contains("Copilot / VS Code — read and write ~/.config/Code", prompt.Message, StringComparison.Ordinal);
        Assert.Contains("Claude Desktop — read and write ~/.config/Claude", prompt.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Connected_plugs_are_left_out_of_the_paste_lines()
    {
        var prompt = SnapAgentAccess.BuildPrompt(
            name => name is SnapAgentAccess.DotCursor or SnapAgentAccess.CursorLocalBin,
            "dodalu");

        Assert.NotNull(prompt);
        Assert.DoesNotContain("dodalu:dot-cursor", prompt.CopyText, StringComparison.Ordinal);
        Assert.DoesNotContain("dodalu:cursor-local-bin", prompt.CopyText, StringComparison.Ordinal);
        Assert.Contains("sudo snap connect dodalu:cursor-host-files", prompt.CopyText, StringComparison.Ordinal);
        Assert.Contains("sudo snap connect dodalu:dot-codex", prompt.CopyText, StringComparison.Ordinal);
        Assert.Contains("sudo snap connect dodalu:dot-config-code", prompt.CopyText, StringComparison.Ordinal);
        Assert.Contains("sudo snap connect dodalu:dot-config-claude", prompt.CopyText, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_plug_connected_has_no_dialog()
    {
        Assert.Null(SnapAgentAccess.BuildPrompt(_ => true, "dodalu"));
    }

    [Fact]
    public void Blank_snap_name_uses_dodalu()
    {
        Assert.Equal(
            "sudo snap connect dodalu:dot-codex",
            SnapAgentAccess.ConnectCommand("  ", SnapAgentAccess.DotCodex));
    }

    [Fact]
    public void Snap_config_home_is_the_real_home_not_the_redirected_xdg_path()
    {
        Assert.Equal(
            "/home/ross/.config",
            AgentConfigLocations.ConfigHome(
                insideSnap: true,
                realHome: "/home/ross",
                applicationData: "/home/ross/snap/dodalu/x1/.config"));
        Assert.Equal(
            "/home/ross/.config/Code/User/mcp.json",
            AgentConfigLocations.CopilotMcpFile("/home/ross/.config"));
        Assert.Equal(
            "/home/ross/.config/Claude/claude_desktop_config.json",
            AgentConfigLocations.ClaudeConfigFile("/home/ross/.config"));
    }

    [Fact]
    public void Outside_a_snap_config_home_stays_on_application_data()
    {
        Assert.Equal(
            "/home/ross/snap/dodalu/x1/.config",
            AgentConfigLocations.ConfigHome(
                insideSnap: false,
                realHome: "/home/ross",
                applicationData: "/home/ross/snap/dodalu/x1/.config"));
    }
}
