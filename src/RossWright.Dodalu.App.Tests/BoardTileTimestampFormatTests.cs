using RossWright;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Views;
using RossWright.Dodalu.Core;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class BoardTileTimestampFormatTests
{
    [Fact]
    public void FormatTimestampLine_uses_metalcore_relative_time()
    {
        var utc = DateTimeOffset.UtcNow.AddHours(-2);
        var expected = utc.UtcDateTime.ToRelativeTime();
        var line = WelcomeView.FormatTimestampLine("Last Accessed", utc);

        Assert.Equal($"Last Accessed {expected}", line);
        Assert.DoesNotContain(":", line);
        Assert.DoesNotContain("(", line);
    }

    [Fact]
    public void FormatTimestampLine_does_not_use_raw_day_counts_for_old_dates()
    {
        var utc = DateTimeOffset.UtcNow.AddDays(-101);
        var relative = utc.UtcDateTime.ToRelativeTime();
        var line = WelcomeView.FormatTimestampLine("Created", utc);

        Assert.Equal($"Created {relative}", line);
        Assert.DoesNotContain("101 days", relative, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FormatTimestampTooltip_is_absolute_local_time()
    {
        var utc = DateTimeOffset.UtcNow.AddHours(-2);
        var tip = WelcomeView.FormatTimestampTooltip(utc);
        Assert.Equal(utc.ToLocalTime().ToString("MMM. d, yyyy h:mm tt"), tip);
    }

    [Fact]
    public void FormatTimestampLine_handles_missing()
    {
        Assert.Equal("Created —", WelcomeView.FormatTimestampLine("Created", null));
        Assert.Null(WelcomeView.FormatTimestampTooltip(null));
    }

    [Fact]
    public void ProjectPathDisplay_shortens_local_boards_root()
    {
        var boardPath = Path.Combine(DodaluLocalState.BoardsDirectory, "personal-todo");
        Assert.Equal("personal-todo", ProjectPathDisplay.Format(boardPath));
    }

    [Fact]
    public void ProjectPathDisplay_IsAppDataBoard_detects_local_boards()
    {
        var boardPath = Path.Combine(DodaluLocalState.BoardsDirectory, "personal-todo");
        Assert.True(ProjectPathDisplay.IsAppDataBoard(boardPath));
        Assert.False(ProjectPathDisplay.IsAppDataBoard(Path.Combine(Path.GetTempPath(), "some-repo")));
    }

    [Fact]
    public void ProjectPathDisplay_keeps_external_paths()
    {
        var external = Path.Combine(Path.GetTempPath(), "some-repo");
        Assert.Equal(Path.GetFullPath(external), ProjectPathDisplay.Format(external));
    }
}
