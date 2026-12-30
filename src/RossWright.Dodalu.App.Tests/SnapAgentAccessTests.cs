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
                "sudo snap connect dodalu:dot-config-copilot",
                "sudo snap connect dodalu:dot-config-claude"
            ]),
            prompt.CopyText);
        Assert.Contains("Snap Store", prompt.Message, StringComparison.Ordinal);
        Assert.Contains("Ubuntu App Center", prompt.Message, StringComparison.Ordinal);
        Assert.Contains("AppImage", prompt.Message, StringComparison.Ordinal);
        Assert.Contains("deb package", prompt.Message, StringComparison.Ordinal);
        var appCenter = prompt.Message.IndexOf("Ubuntu App Center", StringComparison.Ordinal);
        var reinstall = prompt.Message.IndexOf("You can instead reinstall", StringComparison.Ordinal);
        Assert.True(appCenter >= 0 && reinstall > appCenter);
        Assert.DoesNotContain("Run each command", prompt.Message, StringComparison.Ordinal);
        Assert.Equal(
            "To continue to setup your AI apps to work with Dodalu, you need to run each command below in a terminal.",
            prompt.CommandIntro);
        Assert.Equal(SnapAgentAccess.StoreCommandIntro, prompt.CommandIntro);
        Assert.Equal(SnapAgentAccess.DownloadLinkText, prompt.LinkText);
        Assert.Equal(SnapAgentAccess.DownloadSectionUrl, prompt.LinkUrl);
        Assert.Equal("https://dodalu.com/#download", prompt.LinkUrl);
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
        Assert.Contains("sudo snap connect dodalu:dot-config-copilot", prompt.CopyText, StringComparison.Ordinal);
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

    [Fact]
    public void Cursor_setup_lists_its_three_plugs_and_no_other_client()
    {
        var prompt = SnapAgentAccess.BuildClientPrompt(
            McpClientKind.Cursor,
            _ => false,
            "dodalu",
            insideSnap: true);

        Assert.NotNull(prompt);
        Assert.Equal(
            string.Join(Environment.NewLine,
            [
                "sudo snap connect dodalu:dot-cursor",
                "sudo snap connect dodalu:cursor-local-bin",
                "sudo snap connect dodalu:cursor-host-files"
            ]),
            prompt!.CopyText);
        Assert.Contains("integrate with Grok Build", prompt.Message, StringComparison.Ordinal);
        Assert.Null(prompt.LinkUrl);
        Assert.DoesNotContain("dot-codex", prompt.CopyText, StringComparison.Ordinal);
        Assert.DoesNotContain("dot-config-copilot", prompt.CopyText, StringComparison.Ordinal);
        Assert.DoesNotContain("dot-config-claude", prompt.CopyText, StringComparison.Ordinal);
    }

    [Fact]
    public void Cursor_setup_omits_plugs_that_are_already_connected()
    {
        var prompt = SnapAgentAccess.BuildClientPrompt(
            McpClientKind.Cursor,
            name => name == SnapAgentAccess.DotCursor,
            "dodalu",
            insideSnap: true);

        Assert.NotNull(prompt);
        Assert.DoesNotContain("dot-cursor", prompt!.CopyText, StringComparison.Ordinal);
        Assert.Contains("sudo snap connect dodalu:cursor-local-bin", prompt.CopyText, StringComparison.Ordinal);
        Assert.Contains("sudo snap connect dodalu:cursor-host-files", prompt.CopyText, StringComparison.Ordinal);
        Assert.False(SnapAgentAccess.ClientIsReady(
            McpClientKind.Cursor,
            name => name == SnapAgentAccess.DotCursor,
            insideSnap: true));
    }

    [Fact]
    public void Codex_setup_is_only_dot_codex()
    {
        var prompt = SnapAgentAccess.BuildClientPrompt(
            McpClientKind.Codex,
            _ => false,
            "dodalu",
            insideSnap: true);

        Assert.Equal("sudo snap connect dodalu:dot-codex", prompt!.CopyText);
        Assert.Contains("integrate with Codex", prompt.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("dot-cursor", prompt.CopyText, StringComparison.Ordinal);
    }

    [Fact]
    public void Copilot_setup_is_only_dot_config_copilot()
    {
        var prompt = SnapAgentAccess.BuildClientPrompt(
            McpClientKind.Copilot,
            _ => false,
            "dodalu",
            insideSnap: true);

        Assert.Equal("sudo snap connect dodalu:dot-config-copilot", prompt!.CopyText);
        Assert.Contains("integrate with Copilot / VS Code", prompt.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("dot-config-claude", prompt.CopyText, StringComparison.Ordinal);
    }

    [Fact]
    public void Claude_setup_is_only_dot_config_claude()
    {
        var prompt = SnapAgentAccess.BuildClientPrompt(
            McpClientKind.Claude,
            _ => false,
            "dodalu",
            insideSnap: true);

        Assert.Equal("sudo snap connect dodalu:dot-config-claude", prompt!.CopyText);
        Assert.Contains("integrate with Claude Desktop", prompt.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("dot-config-copilot", prompt.CopyText, StringComparison.Ordinal);
    }

    [Fact]
    public void Client_setup_dialog_is_hidden_outside_a_snap_and_when_that_client_is_connected()
    {
        Assert.Null(SnapAgentAccess.BuildClientPrompt(
            McpClientKind.Cursor,
            _ => false,
            "dodalu",
            insideSnap: false));
        Assert.True(SnapAgentAccess.ClientIsReady(McpClientKind.Cursor, _ => false, insideSnap: false));

        Assert.Null(SnapAgentAccess.BuildClientPrompt(
            McpClientKind.Codex,
            _ => true,
            "dodalu",
            insideSnap: true));
        Assert.True(SnapAgentAccess.ClientIsReady(
            McpClientKind.Copilot,
            name => name == SnapAgentAccess.DotConfigCopilot,
            insideSnap: true));
        Assert.Null(SnapAgentAccess.BuildClientPrompt(
            McpClientKind.Copilot,
            name => name == SnapAgentAccess.DotConfigCopilot,
            "dodalu",
            insideSnap: true));
        Assert.False(SnapAgentAccess.ClientIsReady(
            McpClientKind.Claude,
            name => name == SnapAgentAccess.DotConfigCopilot,
            insideSnap: true));
    }

    [Fact]
    public void Setup_install_lists_the_union_of_the_selected_clients_only()
    {
        var prompt = SnapAgentAccess.BuildSelectionPrompt(
            [McpClientKind.Copilot, McpClientKind.Cursor],
            _ => false,
            "dodalu",
            insideSnap: true);

        Assert.NotNull(prompt);
        Assert.Equal(
            string.Join(Environment.NewLine,
            [
                "sudo snap connect dodalu:dot-cursor",
                "sudo snap connect dodalu:cursor-local-bin",
                "sudo snap connect dodalu:cursor-host-files",
                "sudo snap connect dodalu:dot-config-copilot"
            ]),
            prompt!.CopyText);
        Assert.DoesNotContain("dot-codex", prompt.CopyText, StringComparison.Ordinal);
        Assert.DoesNotContain("dot-config-claude", prompt.CopyText, StringComparison.Ordinal);
        Assert.Contains("Ubuntu App Center", prompt.Message, StringComparison.Ordinal);
        Assert.Equal("https://dodalu.com/#download", prompt.LinkUrl);
        Assert.Equal(SnapAgentAccess.StoreCommandIntro, prompt.CommandIntro);
    }

    [Fact]
    public void Setup_install_skips_the_grant_dialog_when_the_selection_is_already_connected()
    {
        Assert.Null(SnapAgentAccess.BuildSelectionPrompt(
            [McpClientKind.Cursor, McpClientKind.Copilot],
            name => name is SnapAgentAccess.DotCursor
                or SnapAgentAccess.CursorLocalBin
                or SnapAgentAccess.CursorHostFiles
                or SnapAgentAccess.DotConfigCopilot,
            "dodalu",
            insideSnap: true));
        Assert.True(SnapAgentAccess.SelectionIsReady(
            [McpClientKind.Cursor, McpClientKind.Copilot],
            name => name is SnapAgentAccess.DotCursor
                or SnapAgentAccess.CursorLocalBin
                or SnapAgentAccess.CursorHostFiles
                or SnapAgentAccess.DotConfigCopilot,
            insideSnap: true));
        Assert.False(SnapAgentAccess.SelectionIsReady(
            [McpClientKind.Cursor, McpClientKind.Copilot],
            name => name == SnapAgentAccess.DotConfigCopilot,
            insideSnap: true));
        Assert.Null(SnapAgentAccess.BuildSelectionPrompt(
            [McpClientKind.Cursor],
            _ => false,
            "dodalu",
            insideSnap: false));
    }

    [Fact]
    public void Setup_install_drops_a_plug_that_is_already_connected()
    {
        var prompt = SnapAgentAccess.BuildSelectionPrompt(
            [McpClientKind.Cursor, McpClientKind.Copilot],
            name => name == SnapAgentAccess.DotCursor,
            "dodalu",
            insideSnap: true);

        Assert.NotNull(prompt);
        Assert.DoesNotContain("dodalu:dot-cursor", prompt!.CopyText, StringComparison.Ordinal);
        Assert.Contains("sudo snap connect dodalu:cursor-local-bin", prompt.CopyText, StringComparison.Ordinal);
        Assert.Contains("sudo snap connect dodalu:cursor-host-files", prompt.CopyText, StringComparison.Ordinal);
        Assert.Contains("sudo snap connect dodalu:dot-config-copilot", prompt.CopyText, StringComparison.Ordinal);
        Assert.DoesNotContain("dot-codex", prompt.CopyText, StringComparison.Ordinal);
        Assert.DoesNotContain("dot-config-claude", prompt.CopyText, StringComparison.Ordinal);
    }

    [Fact]
    public void Detected_client_with_a_missing_plug_is_blocked()
    {
        Assert.True(SnapAgentAccess.ClientIsBlocked(
            isDetected: true,
            McpClientKind.Copilot,
            _ => false,
            insideSnap: true));
        Assert.False(SnapAgentAccess.ClientIsBlocked(
            isDetected: false,
            McpClientKind.Copilot,
            _ => false,
            insideSnap: true));
        Assert.False(SnapAgentAccess.ClientIsBlocked(
            isDetected: true,
            McpClientKind.Copilot,
            name => name == SnapAgentAccess.DotConfigCopilot,
            insideSnap: true));
        Assert.False(SnapAgentAccess.ClientIsBlocked(
            isDetected: true,
            McpClientKind.Copilot,
            _ => false,
            insideSnap: false));
    }

    [Fact]
    public void Partial_plug_connect_stays_blocked_and_on_the_launch_checklist()
    {
        foreach (var only in new[]
        {
            SnapAgentAccess.DotCursor,
            SnapAgentAccess.CursorLocalBin,
            SnapAgentAccess.CursorHostFiles
        })
        {
            bool Connected(string name) => name == only;
            Assert.False(SnapAgentAccess.ClientIsReady(
                McpClientKind.Cursor,
                Connected,
                insideSnap: true));
            Assert.True(SnapAgentAccess.ClientIsBlocked(
                isDetected: true,
                McpClientKind.Cursor,
                Connected,
                insideSnap: true));
            Assert.True(SnapAgentAccess.IncludeInLaunchChecklist(
                isDetected: true,
                hasRegistration: true,
                McpClientKind.Cursor,
                Connected,
                insideSnap: true));
            var prompt = SnapAgentAccess.BuildSelectionPrompt(
                [McpClientKind.Cursor],
                Connected,
                "dodalu",
                insideSnap: true);
            Assert.NotNull(prompt);
            Assert.DoesNotContain($"dodalu:{only}", prompt!.CopyText, StringComparison.Ordinal);
            Assert.Contains("sudo snap connect dodalu:", prompt.CopyText, StringComparison.Ordinal);
        }

        Assert.True(SnapAgentAccess.IncludeInLaunchChecklist(
            isDetected: true,
            hasRegistration: true,
            McpClientKind.Copilot,
            _ => false,
            insideSnap: true));
        Assert.False(SnapAgentAccess.IncludeInLaunchChecklist(
            isDetected: true,
            hasRegistration: true,
            McpClientKind.Cursor,
            _ => true,
            insideSnap: true));
    }

    [Fact]
    public void Filesystem_probe_miss_does_not_omit_a_client_with_a_disconnected_plug()
    {
        // Copilot stays visible through ~/.config/Code. Cursor's probe stays false
        // when the granted path is not one IsDetected checks, or after a reinstall
        // drops the plug. The checklist used to return before looking at plugs.
        Assert.True(SnapAgentAccess.IncludeInLaunchChecklist(
            isDetected: false,
            hasRegistration: false,
            McpClientKind.Cursor,
            name => name == SnapAgentAccess.DotCursor,
            insideSnap: true));
        Assert.True(SnapAgentAccess.IncludeInLaunchChecklist(
            isDetected: false,
            hasRegistration: true,
            McpClientKind.Cursor,
            _ => false,
            insideSnap: true));
        Assert.True(SnapAgentAccess.IncludeInLaunchChecklist(
            isDetected: false,
            hasRegistration: false,
            McpClientKind.Codex,
            _ => false,
            insideSnap: true));
        Assert.False(SnapAgentAccess.IncludeInLaunchChecklist(
            isDetected: false,
            hasRegistration: false,
            McpClientKind.Cursor,
            _ => false,
            insideSnap: false));
        Assert.False(SnapAgentAccess.ClientIsReady(
            McpClientKind.Cursor,
            name => name == SnapAgentAccess.CursorHostFiles,
            insideSnap: true));
    }
}
