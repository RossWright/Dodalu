using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class DodaluLookSeedServiceTests
{
    [Fact]
    public async Task PublishAsync_writes_look_and_marks_as_already_adopted()
    {
        var (projectRoot, lookStore, seeds) = CreateHarness();
        try
        {
            var look = await lookStore.LoadAsync(projectRoot);
            look.Appearance.BackgroundColor = "#123456";
            look.ThemeMode = "dark";
            look.SummaryDisplayLength = 222;
            await lookStore.SaveAsync(projectRoot, look);

            var seed = await seeds.PublishAsync(projectRoot);

            Assert.True(File.Exists(seeds.GetSeedPath(projectRoot)));
            Assert.Equal("#123456", seed.Appearance.BackgroundColor);
            Assert.Equal("dark", seed.ThemeMode);
            Assert.Equal(222, seed.SummaryDisplayLength);
            Assert.False(string.IsNullOrWhiteSpace(seed.SeedHash));

            var afterPublish = await lookStore.LoadAsync(projectRoot);
            afterPublish.UseSharedLook = true;
            await lookStore.SaveAsync(projectRoot, afterPublish);
            Assert.False(await seeds.HasUpdateAsync(projectRoot));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task PublishAsync_copies_user_wallpaper_to_dodalu_wp_sidecar()
    {
        var (projectRoot, lookStore, seeds) = CreateHarness();
        try
        {
            var wallpaperPath = Path.Combine(Path.GetTempPath(), $"seed-wallpaper-{Guid.NewGuid():N}.png");
            await File.WriteAllBytesAsync(wallpaperPath, [1, 2, 3, 4]);
            try
            {
                var wallpaperFile = await lookStore.ImportWallpaperAsync(wallpaperPath);
                var look = await lookStore.LoadAsync(projectRoot);
                look.Appearance.BackgroundColor = "#abcdef";
                look.Appearance.WallpaperFile = wallpaperFile;
                look.ThemeMode = "light";
                await lookStore.SaveAsync(projectRoot, look);

                var published = await seeds.PublishAsync(projectRoot);
                Assert.Equal("dodalu.wp.png", published.Appearance.WallpaperFile);
                Assert.True(File.Exists(Path.Combine(projectRoot, "dodalu.wp.png")));
                Assert.False(Directory.Exists(Path.Combine(projectRoot, "dodalu.ui")));
            }
            finally
            {
                File.Delete(wallpaperPath);
            }

            var adopted = await seeds.AdoptSeedAsync(projectRoot);
            Assert.True(adopted);

            var reloaded = await lookStore.LoadAsync(projectRoot);
            Assert.Equal("#abcdef", reloaded.Appearance.BackgroundColor);
            Assert.Equal("light", reloaded.ThemeMode);
            Assert.Equal("dodalu.wp.png", reloaded.Appearance.WallpaperFile);
            var resolvedWallpaper = lookStore.ResolveWallpaperAbsolutePath(
                projectRoot,
                reloaded.Appearance.WallpaperFile);
            Assert.NotNull(resolvedWallpaper);
            Assert.True(File.Exists(resolvedWallpaper));
            Assert.False(await seeds.HasUpdateAsync(projectRoot));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task PublishAsync_uses_project_relative_path_when_wallpaper_already_in_tree()
    {
        var (projectRoot, lookStore, seeds) = CreateHarness();
        try
        {
            var artDir = Path.Combine(projectRoot, "art");
            Directory.CreateDirectory(artDir);
            var projectWallpaper = Path.Combine(artDir, "wallpaper.png");
            await File.WriteAllBytesAsync(projectWallpaper, [9, 8, 7, 6]);

            var look = await lookStore.LoadAsync(projectRoot);
            look.Appearance.WallpaperFile = "art/wallpaper.png";
            await lookStore.SaveAsync(projectRoot, look);

            var published = await seeds.PublishAsync(projectRoot);
            Assert.Equal("art/wallpaper.png", published.Appearance.WallpaperFile);
            Assert.False(File.Exists(Path.Combine(projectRoot, "dodalu.wp.png")));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task PublishAsync_does_not_copy_default_wallpaper_into_project()
    {
        var (projectRoot, lookStore, seeds) = CreateHarness();
        try
        {
            var look = await lookStore.LoadAsync(projectRoot);
            look.Appearance.WallpaperFile = BoardAppearance.DefaultWallpaperFile;
            await lookStore.SaveAsync(projectRoot, look);

            var published = await seeds.PublishAsync(projectRoot);
            Assert.Equal(BoardAppearance.DefaultWallpaperFile, published.Appearance.WallpaperFile);
            Assert.Empty(Directory.EnumerateFiles(projectRoot, "dodalu.wp.*"));
            Assert.Null(lookStore.ResolveWallpaperAbsolutePath(projectRoot, BoardAppearance.DefaultWallpaperFile));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task HasUpdateAsync_is_false_when_look_does_not_use_shared_look()
    {
        var (projectRoot, lookStore, seeds) = CreateHarness();
        try
        {
            await seeds.PublishAsync(projectRoot);
            var look = await lookStore.LoadAsync(projectRoot);
            look.UseSharedLook = false;
            look.SeedHash = "different";
            await lookStore.SaveAsync(projectRoot, look);

            Assert.False(await seeds.HasUpdateAsync(projectRoot));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task EnsureInitialLookAsync_loads_existing_dodalu_ui()
    {
        var (projectRoot, lookStore, seeds) = CreateHarness();
        try
        {
            var look = await lookStore.LoadAsync(projectRoot);
            look.Appearance.BackgroundColor = "#080805";
            look.Appearance.WallpaperMode = "zoom";
            look.SummaryDisplayLength = 200;
            look.ThemeMode = "dark";
            await lookStore.SaveAsync(projectRoot, look);

            var loaded = await seeds.EnsureInitialLookAsync(projectRoot);
            Assert.Equal("#080805", loaded.Appearance.BackgroundColor);
            Assert.Equal("zoom", loaded.Appearance.WallpaperMode);
            Assert.Equal(200, loaded.SummaryDisplayLength);
            Assert.Equal("dark", loaded.ThemeMode);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task LoadStateAsync_uses_project_dodalu_ui()
    {
        var (projectRoot, lookStore, seeds) = CreateHarness();
        try
        {
            var store = new DodaluBoardStore(lookStore, seeds);
            var projectId = DodaluBoardRules.CreateProjectId(projectRoot);
            var content = DodaluContent.CreateDefault(projectId);
            content.DisplayName = "Seeded Board";
            await File.WriteAllBytesAsync(
                store.GetContentPath(projectRoot),
                System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
                    content,
                    DodaluJsonOptions.Create(indented: true)));

            var look = await lookStore.LoadAsync(projectRoot);
            look.Appearance.BackgroundColor = "#080805";
            look.Appearance.WallpaperFile = BoardAppearance.DefaultWallpaperFile;
            await lookStore.SaveAsync(projectRoot, look);

            var state = await store.LoadStateAsync(projectRoot);
            Assert.Equal("#080805", state.Appearance.BackgroundColor);
            Assert.True(lookStore.Exists(projectRoot, projectId));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Folder_project_without_shared_look_stores_under_boards()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-look-shadow-tests", Guid.NewGuid().ToString("N"));
        var boards = Path.Combine(root, "boards");
        var project = Path.Combine(root, "MyRepo");
        Directory.CreateDirectory(boards);
        Directory.CreateDirectory(project);
        try
        {
            var lookStore = new DodaluLookStore(Path.Combine(root, "wallpapers"), boards);
            var look = await lookStore.LoadAsync(project, "my-repo");
            look.UseSharedLook = false;
            look.Appearance.BackgroundColor = "#111111";
            await lookStore.SaveAsync(project, look);

            Assert.True(File.Exists(Path.Combine(boards, "my-repo", DodaluLookStore.LookFileName)));
            Assert.False(File.Exists(Path.Combine(project, DodaluLookStore.LookFileName)));

            look.UseSharedLook = true;
            await lookStore.SaveAsync(project, look);
            Assert.True(File.Exists(Path.Combine(project, DodaluLookStore.LookFileName)));
            Assert.False(File.Exists(Path.Combine(boards, "my-repo", DodaluLookStore.LookFileName)));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Folder_project_moves_leftover_unshared_look_out_of_project_tree()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-look-leftover-tests", Guid.NewGuid().ToString("N"));
        var boards = Path.Combine(root, "boards");
        var project = Path.Combine(root, "SampleRepo");
        Directory.CreateDirectory(boards);
        Directory.CreateDirectory(project);
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(project, DodaluLookStore.LookFileName),
                """{"schemaVersion":1,"projectId":"sample-repo","appearance":{"backgroundColor":"#ff0000"},"useSharedLook":false}""");

            var lookStore = new DodaluLookStore(Path.Combine(root, "wallpapers"), boards);
            var look = await lookStore.LoadAsync(project, "sample-repo");
            Assert.Equal("#ff0000", look.Appearance.BackgroundColor);
            Assert.False(look.UseSharedLook);
            Assert.True(File.Exists(Path.Combine(boards, "sample-repo", DodaluLookStore.LookFileName)));
            Assert.False(File.Exists(Path.Combine(project, DodaluLookStore.LookFileName)));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task UnshareAsync_moves_look_and_wallpaper_sidecar_out_of_project()
    {
        var (projectRoot, lookStore, seeds) = CreateHarness();
        try
        {
            var wallpaperPath = Path.Combine(Path.GetTempPath(), $"unshare-wallpaper-{Guid.NewGuid():N}.png");
            await File.WriteAllBytesAsync(wallpaperPath, [5, 6, 7, 8]);
            try
            {
                var wallpaperFile = await lookStore.ImportWallpaperAsync(wallpaperPath);
                var look = await lookStore.LoadAsync(projectRoot);
                look.Appearance.WallpaperFile = wallpaperFile;
                look.Appearance.BackgroundColor = "#222222";
                await lookStore.SaveAsync(projectRoot, look);
                await seeds.PublishAsync(projectRoot);
                Assert.True(File.Exists(Path.Combine(projectRoot, DodaluLookStore.LookFileName)));
                Assert.True(File.Exists(Path.Combine(projectRoot, "dodalu.wp.png")));

                await seeds.UnshareAsync(projectRoot);

                Assert.False(File.Exists(Path.Combine(projectRoot, DodaluLookStore.LookFileName)));
                Assert.Empty(Directory.EnumerateFiles(projectRoot, "dodalu.wp.*"));
                var local = await lookStore.LoadAsync(projectRoot);
                Assert.False(local.UseSharedLook);
                Assert.Equal("#222222", local.Appearance.BackgroundColor);
                Assert.False(string.Equals(
                    local.Appearance.WallpaperFile,
                    "dodalu.wp.png",
                    StringComparison.OrdinalIgnoreCase));
                var resolved = lookStore.ResolveWallpaperAbsolutePath(projectRoot, local.Appearance.WallpaperFile);
                Assert.NotNull(resolved);
                Assert.True(File.Exists(resolved));
            }
            finally
            {
                File.Delete(wallpaperPath);
            }
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    private static (string ProjectRoot, DodaluLookStore LookStore, DodaluLookSeedService Seeds) CreateHarness()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-look-seed-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        var wallpapers = Path.Combine(projectRoot, ".wallpapers");
        var lookStore = new DodaluLookStore(wallpapers, Path.Combine(projectRoot, ".boards"));
        return (projectRoot, lookStore, new DodaluLookSeedService(lookStore));
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        if (Directory.Exists(projectRoot))
        {
            Directory.Delete(projectRoot, recursive: true);
        }
    }
}
