using RossWright.MetalOculus.Avalonia;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Services.Shell;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class AppOptionsServiceTests
{
    [Fact]
    public async Task EnrollKnownBoardAsync_publishes_shell_list_and_does_not_promote()
    {
        var settingsPath = CreateTempSettingsPath();
        var first = Path.Combine(Path.GetTempPath(), "dodalu-shell-list-tests", Guid.NewGuid().ToString("N"));
        var second = Path.Combine(Path.GetTempPath(), "dodalu-shell-list-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(first);
            Directory.CreateDirectory(second);
            var shell = new RecordingRecentProjectsShellList();
            var service = new AppOptionsService(new RecentFolderService(settingsPath), shell);
            await service.LoadAsync();
            shell.Publications.Clear();

            await service.EnrollKnownBoardAsync(first);
            await service.EnrollKnownBoardAsync(second);
            await service.EnrollKnownBoardAsync(first);

            Assert.Equal(
                [Path.GetFullPath(first), Path.GetFullPath(second)],
                service.Current.KnownBoards);
            Assert.Contains(
                shell.Publications,
                published => published.SequenceEqual(new[] { Path.GetFullPath(first), Path.GetFullPath(second) }));
            Assert.True(service.Current.BoardLastAccessUtc.ContainsKey(Path.GetFullPath(first)));
        }
        finally
        {
            DeleteTempSettings(settingsPath);
            if (Directory.Exists(first))
            {
                Directory.Delete(first, recursive: true);
            }

            if (Directory.Exists(second))
            {
                Directory.Delete(second, recursive: true);
            }
        }
    }

    [Fact]
    public async Task RemoveKnownBoardAsync_removes_matching_folder_case_insensitively()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.LoadAsync();
            await service.EnrollKnownBoardAsync(@"C:\Projects\Alpha");
            await service.EnrollKnownBoardAsync(@"C:\Projects\Beta");

            await service.RemoveKnownBoardAsync(@"c:\projects\alpha");

            Assert.Equal([Path.GetFullPath(@"C:\Projects\Beta")], service.Current.KnownBoards);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task RemoveMissingKnownBoardAsync_keeps_existing_folder_and_removes_missing_folder()
    {
        var settingsPath = CreateTempSettingsPath();
        var existingFolder = Path.Combine(Path.GetTempPath(), "dodalu-app-options-tests", Guid.NewGuid().ToString("N"));
        var missingFolder = Path.Combine(Path.GetTempPath(), "dodalu-app-options-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(existingFolder);
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.LoadAsync();
            await service.EnrollKnownBoardAsync(existingFolder);
            await service.EnrollKnownBoardAsync(missingFolder);

            await service.RemoveMissingKnownBoardAsync(existingFolder);
            await service.RemoveMissingKnownBoardAsync(missingFolder);

            Assert.Equal([Path.GetFullPath(existingFolder)], service.Current.KnownBoards);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
            if (Directory.Exists(existingFolder))
            {
                Directory.Delete(existingFolder, recursive: true);
            }
        }
    }

    [Fact]
    public async Task LoadAsync_ignores_unknown_recent_folders_property()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
            await File.WriteAllTextAsync(
                settingsPath,
                """
                {
                  "recentFolders": [
                    "C:\\Projects\\Alpha",
                    "C:\\Projects\\Beta"
                  ]
                }
                """);

            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.LoadAsync();

            Assert.Empty(                service.Current.KnownBoards);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task ReplaceKnownBoardPathAsync_keeps_catalog_slot()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.LoadAsync();
            await service.EnrollKnownBoardAsync(@"C:\boards\quick");
            await service.EnrollKnownBoardAsync(@"C:\boards\other");
            await service.ReplaceKnownBoardPathAsync(@"C:\boards\quick", @"C:\Projects\Research");

            Assert.Equal(
                [
                    Path.GetFullPath(@"C:\Projects\Research"),
                    Path.GetFullPath(@"C:\boards\other")
                ],
                service.Current.KnownBoards);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task ReorderKnownBoardsAsync_rewrites_catalog_order()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.LoadAsync();
            await service.EnrollKnownBoardAsync(@"C:\Projects\A");
            await service.EnrollKnownBoardAsync(@"C:\Projects\B");
            await service.EnrollKnownBoardAsync(@"C:\Projects\C");

            await service.ReorderKnownBoardsAsync(
            [
                Path.GetFullPath(@"C:\Projects\C"),
                Path.GetFullPath(@"C:\Projects\A"),
                Path.GetFullPath(@"C:\Projects\B")
            ]);

            Assert.Equal(
                [
                    Path.GetFullPath(@"C:\Projects\C"),
                    Path.GetFullPath(@"C:\Projects\A"),
                    Path.GetFullPath(@"C:\Projects\B")
                ],
                service.Current.KnownBoards);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task SetBoardSortPrefsAsync_persists()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.LoadAsync();

            await service.SetBoardSortPrefsAsync(true, BoardSortBy.LastAccess, descending: false);
            Assert.True(service.Current.BoardAutoSort);
            Assert.Equal("lastAccess", service.Current.BoardSortBy);
            Assert.False(service.Current.BoardSortDescending);

            await service.SetBoardSortPrefsAsync(true, BoardSortBy.AsArranged, descending: true);
            Assert.False(service.Current.BoardAutoSort);
            Assert.Equal("asArranged", service.Current.BoardSortBy);

            await service.LoadAsync();
            Assert.False(service.Current.BoardAutoSort);
            Assert.Equal("asArranged", service.Current.BoardSortBy);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task Locking_sorted_arrangement_writes_order_then_as_arranged()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.LoadAsync();
            await service.EnrollKnownBoardAsync(@"C:\boards\alpha");
            await service.EnrollKnownBoardAsync(@"C:\boards\beta");
            await service.EnrollKnownBoardAsync(@"C:\boards\gamma");
            await service.SetBoardSortPrefsAsync(true, BoardSortBy.Name, descending: false);

            // Simulate: sorted visually as gamma, alpha, beta then lock As Arranged.
            await service.ReorderKnownBoardsAsync(
            [
                @"C:\boards\gamma",
                @"C:\boards\alpha",
                @"C:\boards\beta"
            ]);
            await service.SetBoardSortPrefsAsync(false, BoardSortBy.AsArranged, descending: true);

            Assert.False(service.Current.BoardAutoSort);
            Assert.Equal("asArranged", service.Current.BoardSortBy);
            Assert.Equal(
                [
                    Path.GetFullPath(@"C:\boards\gamma"),
                    Path.GetFullPath(@"C:\boards\alpha"),
                    Path.GetFullPath(@"C:\boards\beta")
                ],
                service.Current.KnownBoards.ToArray());
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task LoadAsync_defaults_external_markdown_editor_to_code()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());

            await service.LoadAsync();

            Assert.Equal("code", service.Current.ExternalMarkdownEditorCommand);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task SaveAsync_preserves_main_window_placement_without_sharing_references()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.SaveAsync(new AppSettings
            {
                MainWindowPlacement = new MetalOculusWindowPlacementState
                {
                    X = 10,
                    Y = 20,
                    Width = 1200,
                    Height = 800,
                    IsMaximized = true
                }
            });

            var current = service.Current;
            current.MainWindowPlacement!.X = 999;

            Assert.Equal(10, service.Current.MainWindowPlacement!.X);
            Assert.Equal(20, service.Current.MainWindowPlacement.Y);
            Assert.Equal(1200, service.Current.MainWindowPlacement.Width);
            Assert.Equal(800, service.Current.MainWindowPlacement.Height);
            Assert.True(service.Current.MainWindowPlacement.IsMaximized);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task SetUiZoomAsync_normalizes_and_persists()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.LoadAsync();

            await service.SetUiZoomAsync(1.47);
            Assert.Equal(1.45, service.Current.UiZoom, precision: 3);

            await service.LoadAsync();
            Assert.Equal(1.45, service.Current.UiZoom, precision: 3);

            await service.SetUiZoomAsync(0.2);
            Assert.Equal(0.5, service.Current.UiZoom, precision: 3);
            Assert.Equal(0.5, service.Current.UiZoomMin, precision: 3);
            Assert.Equal(1.5, service.Current.UiZoomMax, precision: 3);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task SaveHelpPaneAsync_updates_geometry_without_wiping_known_boards()
    {
        var settingsPath = CreateTempSettingsPath();
        var board = Path.Combine(Path.GetTempPath(), "dodalu-help-pane-boards", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(board);
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.LoadAsync();
            await service.EnrollKnownBoardAsync(board);

            await service.SaveHelpPaneAsync(new HelpPaneLayout
            {
                Placement = "left",
                LeftWidth = 512,
                RightWidth = 480,
                FloatingWidth = 600,
                FloatingHeight = 700
            });

            Assert.Equal([Path.GetFullPath(board)], service.Current.KnownBoards);
            Assert.Equal("left", service.Current.HelpPane.Placement);
            Assert.Equal(512, service.Current.HelpPane.LeftWidth);

            await service.LoadAsync();
            Assert.Equal([Path.GetFullPath(board)], service.Current.KnownBoards);
            Assert.Equal("left", service.Current.HelpPane.Placement);
            Assert.Equal(512, service.Current.HelpPane.LeftWidth);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
            if (Directory.Exists(board))
            {
                Directory.Delete(board, recursive: true);
            }
        }
    }

    [Fact]
    public async Task SaveAsync_preserves_dialog_placement()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            var service = new AppOptionsService(new RecentFolderService(settingsPath), new NullRecentProjectsShellList());
            await service.SaveAsync(new AppSettings
            {
                DialogPlacement = DialogPlacementMode.CenterOwner
            });

            await service.LoadAsync();
            Assert.Equal(DialogPlacementMode.CenterOwner, service.Current.DialogPlacement);

            var mutated = service.Current;
            mutated.DialogPlacement = DialogPlacementMode.NearLauncher;
            Assert.Equal(DialogPlacementMode.CenterOwner, service.Current.DialogPlacement);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task LoadAsync_migrates_auto_check_false_to_dont_bother()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            await File.WriteAllTextAsync(
                settingsPath,
                """
                {
                  "autoCheckUpdatesOnStart": false
                }
                """);

            var service = new AppOptionsService(
                new RecentFolderService(settingsPath),
                new NullRecentProjectsShellList());
            await service.LoadAsync();

            Assert.Equal(WhenUpdateAvailableModes.DontBother, service.Current.WhenUpdateAvailable);
            Assert.False(service.Current.AutoCheckUpdatesOnStart);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    [Fact]
    public async Task LoadAsync_prefers_when_update_available_over_legacy_bool()
    {
        var settingsPath = CreateTempSettingsPath();
        try
        {
            await File.WriteAllTextAsync(
                settingsPath,
                """
                {
                  "autoCheckUpdatesOnStart": false,
                  "whenUpdateAvailable": "installNow"
                }
                """);

            var service = new AppOptionsService(
                new RecentFolderService(settingsPath),
                new NullRecentProjectsShellList());
            await service.LoadAsync();

            Assert.Equal(WhenUpdateAvailableModes.InstallNow, service.Current.WhenUpdateAvailable);
            Assert.True(service.Current.AutoCheckUpdatesOnStart);
        }
        finally
        {
            DeleteTempSettings(settingsPath);
        }
    }

    private static string CreateTempSettingsPath()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-app-options-tests", Guid.NewGuid().ToString("N"));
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

    private sealed class RecordingRecentProjectsShellList : IRecentProjectsShellList
    {
        public List<IReadOnlyList<string>> Publications { get; } = [];

        public void Publish(IReadOnlyList<string> projectRoots)
        {
            Publications.Add(projectRoots.ToList());
        }
    }
}
