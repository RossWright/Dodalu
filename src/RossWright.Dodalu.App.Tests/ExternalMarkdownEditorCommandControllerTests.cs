using System.Diagnostics;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Services.Shell;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class ExternalMarkdownEditorCommandControllerTests
{
    [Fact]
    public void BuildEditorStartInfo_appends_quoted_file_when_command_has_no_placeholder()
    {
        var startInfo = ExternalMarkdownEditorCommandController.BuildEditorStartInfo(
            "code --reuse-window",
            @"C:\Projects\Dodalu Docs\card.md");

        Assert.Equal("code", startInfo.FileName);
        Assert.Equal(@"--reuse-window ""C:\Projects\Dodalu Docs\card.md""", startInfo.Arguments);
        Assert.True(startInfo.UseShellExecute);
    }

    [Fact]
    public void BuildEditorStartInfo_replaces_file_placeholder()
    {
        var startInfo = ExternalMarkdownEditorCommandController.BuildEditorStartInfo(
            @"""C:\Tools\Editor.exe"" --goto {file}",
            @"C:\Projects\Dodalu Docs\card.md");

        Assert.Equal(@"C:\Tools\Editor.exe", startInfo.FileName);
        Assert.Equal(@"--goto ""C:\Projects\Dodalu Docs\card.md""", startInfo.Arguments);
    }

    [Fact]
    public async Task OpenAsync_starts_editor_with_configured_command()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var appOptions = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await appOptions.SaveAsync(new AppSettings
            {
                ExternalMarkdownEditorCommand = "code --reuse-window"
            });
            ProcessStartInfo? started = null;
            var controller = new ExternalMarkdownEditorCommandController(
                appOptions,
                startInfo =>
                {
                    started = startInfo;
                    return null;
                });
            var document = new CardDocumentInfo("card", "Card", "docs/card.md", @"C:\Projects\Docs\card.md");

            var result = await controller.OpenAsync(document);

            Assert.Equal(ExternalMarkdownEditorCommandOutcome.Opened, result.Outcome);
            Assert.NotNull(started);
            Assert.Equal("code", started.FileName);
            Assert.Equal(@"--reuse-window ""C:\Projects\Docs\card.md""", started.Arguments);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task OpenAsync_returns_failed_when_process_start_fails()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var appOptions = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await appOptions.LoadAsync();
            var controller = new ExternalMarkdownEditorCommandController(
                appOptions,
                _ => throw new InvalidOperationException("no editor"));
            var document = new CardDocumentInfo("card", "Card", "docs/card.md", @"C:\Projects\Docs\card.md");

            var result = await controller.OpenAsync(document);

            Assert.Equal(ExternalMarkdownEditorCommandOutcome.Failed, result.Outcome);
            Assert.Equal(document, result.Document);
            Assert.Equal("no editor", result.ErrorMessage);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    private static string CreateTempSettingsPath()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-external-editor-command-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return Path.Combine(root, "settings.json");
    }

    private static void DeleteTempSettings(string settingsPath)
    {
        var root = Path.GetDirectoryName(settingsPath);
        if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
