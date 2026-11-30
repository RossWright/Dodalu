using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Views;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class ProjectStateWatcherControllerTests
{
    [Fact]
    public async Task ReloadCurrentProjectAsync_loads_state_and_schedules_reload_event()
    {
        var root = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(root);
            var state = await projects.LoadStateAsync(root);
            state.Cards.Add(new CardRecord
            {
                Id = "reload-card",
                Title = "Reload card",
                Stage = "to-do"
            });
            await projects.SaveStateAsync(root, state);
            var scheduled = new List<Func<Task>>();
            using var controller = new ProjectStateWatcherController(
                projects,
                scheduled.Add,
                TimeSpan.Zero);
            ProjectStateReloadedEventArgs? reloaded = null;
            controller.StateReloaded += (_, args) => reloaded = args;
            controller.WatchProject(root);

            await controller.ReloadCurrentProjectAsync();
            Assert.Single(scheduled);

            await scheduled.Single()();

            Assert.NotNull(reloaded);
            Assert.Equal(root, reloaded.ProjectRoot);
            Assert.Contains(reloaded.State.Cards, card => card.Id == "reload-card");
        }
        finally
        {
            DeleteTempProjectRoot(root);
        }
    }

    [Fact]
    public async Task ReloadCurrentProjectAsync_does_not_raise_event_after_project_is_cleared()
    {
        var root = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(root);
            var scheduled = new List<Func<Task>>();
            using var controller = new ProjectStateWatcherController(
                projects,
                scheduled.Add,
                TimeSpan.Zero);
            var reloadCount = 0;
            controller.StateReloaded += (_, _) => reloadCount++;
            controller.WatchProject(root);

            await controller.ReloadCurrentProjectAsync();
            controller.ClearProject();
            await scheduled.Single()();

            Assert.Equal(0, reloadCount);
        }
        finally
        {
            DeleteTempProjectRoot(root);
        }
    }

    [Fact]
    public void WatchProject_tracks_current_project_and_clear_removes_it()
    {
        var root = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            using var controller = new ProjectStateWatcherController(
                projects,
                _ => { },
                TimeSpan.Zero);

            controller.WatchProject(root);
            Assert.Equal(root, controller.ProjectRoot);

            controller.ClearProject();
            Assert.Null(controller.ProjectRoot);
        }
        finally
        {
            DeleteTempProjectRoot(root);
        }
    }

    private static string CreateTempProjectRoot()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-state-watcher-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        return projectRoot;
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        TempDodaluProject.Delete(projectRoot);
    }
}
