using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Services.Shell;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class ProjectShellControllerTests
{
    [Fact]
    public async Task OpenProjectAsync_repairs_workspace_and_enrolls_known_board()
    {
        var root = CreateTempRoot();
        try
        {
            var controller = CreateController(root, out var appOptions, out _);

            var result = await controller.OpenProjectAsync(root);

            Assert.Equal(root, result.ProjectRoot);
            Assert.True(File.Exists(Path.Combine(root, "dodalu.json")));
            Assert.Equal(["to-do", "doing", "done"], result.State.Stages.OrderBy(stage => stage.Index).Select(stage => stage.Id).ToArray());
            Assert.Equal([Path.GetFullPath(root)], appOptions.Current.KnownBoards);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public async Task OpenRecentProjectAsync_removes_missing_folder_without_opening_project()
    {
        var root = CreateTempRoot();
        var missing = Path.Combine(root, "missing-project");
        try
        {
            var controller = CreateController(root, out var appOptions, out _);
            await appOptions.LoadAsync();
            await appOptions.EnrollKnownBoardAsync(missing);

            var result = await controller.OpenRecentProjectAsync(missing);

            Assert.True(result.IsMissing);
            Assert.Null(result.OpenedProject);
            Assert.Empty(appOptions.Current.KnownBoards);
            Assert.False(Directory.Exists(Path.Combine(missing, ".dodalu")));
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public async Task LoadKnownBoardsAsync_returns_catalog()
    {
        var root = CreateTempRoot();
        try
        {
            var controller = CreateController(root, out var appOptions, out _);
            await appOptions.LoadAsync();
            await appOptions.EnrollKnownBoardAsync(@"C:\Projects\Dodalu");

            var known = await controller.LoadKnownBoardsAsync();

            Assert.Equal([Path.GetFullPath(@"C:\Projects\Dodalu")], known);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    private static ProjectShellController CreateController(
        string root,
        out AppOptionsService appOptions,
        out DodaluProjectService projects)
    {
        projects = new DodaluProjectService();
        appOptions = new AppOptionsService(
            new RecentFolderService(Path.Combine(root, "app-settings.json")),
            new NullRecentProjectsShellList());
        var projectOptions = new ProjectOptionsService(projects);
        return new ProjectShellController(appOptions, projects, projectOptions);
    }

    private static string CreateTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-project-shell-controller-tests", Guid.NewGuid().ToString("N"));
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
