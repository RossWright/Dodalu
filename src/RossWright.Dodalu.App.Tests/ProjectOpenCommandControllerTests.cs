using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Services.Shell;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class ProjectOpenCommandControllerTests
{
    [Fact]
    public async Task OpenProjectAsync_returns_cancelled_when_missing_workspace_is_declined()
    {
        var root = CreateTempRoot();
        try
        {
            var controller = CreateController(root, out _);

            var result = await controller.OpenProjectAsync(root, _ => Task.FromResult(false));

            Assert.Equal(ProjectOpenCommandOutcome.Cancelled, result.Outcome);
            Assert.Null(result.OpenedProject);
            Assert.False(Directory.Exists(Path.Combine(root, ".dodalu")));
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public async Task OpenProjectAsync_repairs_and_opens_when_missing_workspace_is_accepted()
    {
        var root = CreateTempRoot();
        try
        {
            var controller = CreateController(root, out var appOptions);

            var result = await controller.OpenProjectAsync(root, _ => Task.FromResult(true));

            Assert.Equal(ProjectOpenCommandOutcome.Opened, result.Outcome);
            Assert.NotNull(result.OpenedProject);
            Assert.Equal(root, result.OpenedProject.ProjectRoot);
            Assert.True(File.Exists(Path.Combine(root, "dodalu.json")));
            Assert.Equal([Path.GetFullPath(root)], appOptions.Current.KnownBoards);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public async Task OpenRecentProjectAsync_returns_missing_when_folder_no_longer_exists()
    {
        var root = CreateTempRoot();
        var missing = Path.Combine(root, "missing");
        try
        {
            var controller = CreateController(root, out var appOptions);
            await appOptions.LoadAsync();
            await appOptions.EnrollKnownBoardAsync(missing);

            var result = await controller.OpenRecentProjectAsync(missing);

            Assert.Equal(ProjectOpenCommandOutcome.MissingRecent, result.Outcome);
            Assert.Null(result.OpenedProject);
            Assert.Empty(appOptions.Current.KnownBoards);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public async Task Known_board_methods_delegate_to_project_shell()
    {
        var root = CreateTempRoot();
        try
        {
            var controller = CreateController(root, out var appOptions);
            await appOptions.LoadAsync();
            await appOptions.EnrollKnownBoardAsync(@"C:\Projects\Alpha");
            await appOptions.EnrollKnownBoardAsync(@"C:\Projects\Beta");

            await controller.RemoveKnownBoardAsync(@"C:\Projects\Alpha");
            var known = await controller.LoadKnownBoardsAsync();

            Assert.Equal([Path.GetFullPath(@"C:\Projects\Beta")], known);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    private static ProjectOpenCommandController CreateController(
        string root,
        out AppOptionsService appOptions)
    {
        var projects = new DodaluProjectService();
        appOptions = new AppOptionsService(
            new RecentFolderService(Path.Combine(root, "app-settings.json")),
            new NullRecentProjectsShellList());
        var projectOptions = new ProjectOptionsService(projects);
        var shell = new ProjectShellController(appOptions, projects, projectOptions);
        return new ProjectOpenCommandController(shell);
    }

    private static string CreateTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-project-open-command-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteTempRoot(string root)
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
