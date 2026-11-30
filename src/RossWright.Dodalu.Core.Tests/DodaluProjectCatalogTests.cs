using RossWright.Dodalu.Core;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class DodaluProjectCatalogTests
{
    [Fact]
    public async Task Register_Heartbeat_List_And_Unregister()
    {
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var catalog = new DodaluProjectCatalog(catalogPath, TimeSpan.FromMinutes(5));
            await catalog.RegisterAsync("a", Path.GetTempPath(), "Temp A");
            await catalog.HeartbeatAsync("a");

            var open = await catalog.ListOpenProjectsAsync();
            Assert.Contains(open, item => item.InstanceId == "a");

            await catalog.UnregisterAsync("a");
            open = await catalog.ListOpenProjectsAsync();
            Assert.DoesNotContain(open, item => item.InstanceId == "a");
        }
        finally
        {
            var folder = Path.GetDirectoryName(catalogPath)!;
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ListOpenProjects_ExpiresStaleEntries()
    {
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var catalog = new DodaluProjectCatalog(catalogPath, TimeSpan.FromMilliseconds(1));
            await catalog.RegisterAsync("stale", Path.GetTempPath(), "Stale");
            await Task.Delay(20);

            var open = await catalog.ListOpenProjectsAsync();
            Assert.Empty(open);
        }
        finally
        {
            var folder = Path.GetDirectoryName(catalogPath)!;
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void FindProjectRoot_WalksUpToWorkspace()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-locator-tests", Guid.NewGuid().ToString("N"));
        var nested = Path.Combine(projectRoot, "docs", "nested");
        try
        {
            Directory.CreateDirectory(nested);
            File.WriteAllText(Path.Combine(projectRoot, "dodalu.json"), "{}");

            Assert.Equal(
                Path.GetFullPath(projectRoot),
                DodaluProjectLocator.FindProjectRoot(nested));
            Assert.Null(DodaluProjectLocator.FindProjectRoot(Path.GetTempPath()));
        }
        finally
        {
            if (Directory.Exists(projectRoot))
            {
                Directory.Delete(projectRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void RequireExistingDodaluProject_RejectsMissingWorkspace()
    {
        var folder = Path.Combine(Path.GetTempPath(), "dodalu-locator-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            var ex = Assert.Throws<InvalidOperationException>(() =>
                DodaluProjectLocator.RequireExistingDodaluProject(folder));
            Assert.Contains("dodalu.json", ex.Message, StringComparison.OrdinalIgnoreCase);

            ex = Assert.Throws<InvalidOperationException>(() =>
                DodaluProjectLocator.RequireExistingDodaluProject(null));
            Assert.Contains("projectRoot", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    private static string CreateTempCatalogPath()
    {
        var folder = Path.Combine(Path.GetTempPath(), "dodalu-catalog-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "project-catalog.json");
    }
}
