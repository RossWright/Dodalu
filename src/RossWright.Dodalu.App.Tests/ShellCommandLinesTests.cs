using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class ShellCommandLinesTests
{
    [Fact]
    public void Registration_denial_lifts_the_connect_command_beside_the_copy_icon()
    {
        var message = SnapAgentAccess.WriteDeniedMessage(SnapAgentAccess.DotConfigCopilot, "dodalu");

        var split = ShellCommandLines.Split(message, copyText: null);

        Assert.Equal(
            "This Snap cannot update that client's config until the dot-config-copilot plug is connected. Run this, then try again:",
            split.Message);
        Assert.Equal(["sudo snap connect dodalu:dot-config-copilot"], split.Commands);
    }

    [Fact]
    public void Connect_plugs_dialog_keeps_one_command_per_line()
    {
        var prompt = SnapAgentAccess.BuildPrompt(_ => false, "dodalu");

        var split = ShellCommandLines.Split(prompt!.Message, prompt.CopyText);

        Assert.Equal(
            [
                "sudo snap connect dodalu:dot-cursor",
                "sudo snap connect dodalu:cursor-local-bin",
                "sudo snap connect dodalu:cursor-host-files",
                "sudo snap connect dodalu:dot-codex",
                "sudo snap connect dodalu:dot-config-copilot",
                "sudo snap connect dodalu:dot-config-claude"
            ],
            split.Commands);
        Assert.DoesNotContain("sudo ", split.Message, StringComparison.Ordinal);
        Assert.Contains("Snap Store", split.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Removable_media_denial_lifts_the_command_out_of_the_exception_text()
    {
        var message =
            "This folder is on a drive mounted under /media, /mnt, or /run/media. "
            + "Run this once in a terminal, then open the board again:"
            + Environment.NewLine
            + Environment.NewLine
            + "sudo snap connect dodalu:removable-media";

        var split = ShellCommandLines.Split(message, copyText: null);

        Assert.EndsWith("open the board again:", split.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("sudo ", split.Message, StringComparison.Ordinal);
        Assert.Equal(["sudo snap connect dodalu:removable-media"], split.Commands);
    }

    [Fact]
    public void Explicit_copy_text_is_not_repeated_when_the_message_includes_it()
    {
        var split = ShellCommandLines.Split(
            "Run this, then try again:" + Environment.NewLine + Environment.NewLine + "sudo snap connect dodalu:dot-codex",
            "sudo snap connect dodalu:dot-codex");

        Assert.Equal(["sudo snap connect dodalu:dot-codex"], split.Commands);
        Assert.Equal("Run this, then try again:", split.Message);
    }

    [Fact]
    public void Ordinary_dialog_text_stays_prose()
    {
        var split = ShellCommandLines.Split(
            "Could not copy cards. Ask an admin to run sudo snap connect dodalu:dot-cursor if needed.",
            copyText: null);

        Assert.Equal(
            "Could not copy cards. Ask an admin to run sudo snap connect dodalu:dot-cursor if needed.",
            split.Message);
        Assert.Empty(split.Commands);
    }
}
