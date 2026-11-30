using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class ProjectOptionsServiceTests
{
    [Fact]
    public async Task Save_updates_cached_options_and_disk()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluProjectService();
            await store.InitializeAsync(projectRoot);
            var options = new ProjectOptionsService(store);

            var project = await options.LoadAsync(projectRoot);
            project.DisplayName = "Saved Board";
            await options.SaveAsync(projectRoot, project);

            var cached = await options.GetAsync(projectRoot);
            var fromDisk = await store.LoadProjectAsync(projectRoot);

            Assert.Equal("Saved Board", cached.DisplayName);
            Assert.Equal("Saved Board", fromDisk.DisplayName);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Save_preserves_agent_clients_written_outside_options_cache()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluProjectService();
            await store.InitializeAsync(projectRoot);
            var options = new ProjectOptionsService(store);

            // UI loads project while agents are not enabled yet.
            var project = await options.LoadAsync(projectRoot);
            Assert.Empty(project.AgentClients.EnabledClients);

            // Agents flyout Setup writes enabledClients via the project store.
            var guidance = new AgentGuidanceService();
            await guidance.SaveEnabledClientsAsync(store, projectRoot, [McpClientKind.Codex]);

            // Later UI save (display name, etc.) must not wipe agent clients.
            project.DisplayName = "After Agents Setup";
            await options.SaveAsync(projectRoot, project);

            var fromDisk = await store.LoadProjectAsync(projectRoot);
            Assert.Equal(["codex"], fromDisk.AgentClients.EnabledClients);
            Assert.Equal(AgentGuidanceService.CurrentGuidanceVersion, fromDisk.AgentClients.GuidanceVersion);
            Assert.Equal("After Agents Setup", (await options.GetAsync(projectRoot)).DisplayName);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Cached_options_do_not_re_read_disk_until_reload()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluProjectService();
            await store.InitializeAsync(projectRoot);
            var options = new ProjectOptionsService(store);

            var project = await options.LoadAsync(projectRoot);
            project.DisplayName = "Cached Name";
            await options.SaveAsync(projectRoot, project);

            var externalMutation = await store.LoadProjectAsync(projectRoot);
            externalMutation.DisplayName = "Disk Name";
            await store.SaveProjectAsync(projectRoot, externalMutation);

            Assert.Equal("Cached Name", (await options.GetAsync(projectRoot)).DisplayName);

            await options.ReloadAsync(projectRoot);

            Assert.Equal("Disk Name", (await options.GetAsync(projectRoot)).DisplayName);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    private static string CreateTempProjectRoot()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-options-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        return projectRoot;
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        TempDodaluProject.Delete(projectRoot);
    }
}
