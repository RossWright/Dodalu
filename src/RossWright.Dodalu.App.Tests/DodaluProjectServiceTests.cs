using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class DodaluProjectServiceTests
{
    [Fact]
    public async Task InitializeAsync_creates_content_without_dodalu_folder()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var service = new DodaluProjectService();
            await service.InitializeAsync(projectRoot);

            Assert.True(File.Exists(Path.Combine(projectRoot, "dodalu.json")));
            Assert.False(Directory.Exists(Path.Combine(projectRoot, ".dodalu")));
            Assert.False(File.Exists(Path.Combine(projectRoot, ".gitignore")));

            var project = await service.LoadProjectAsync(projectRoot);
            var state = await service.LoadStateAsync(projectRoot);
            Assert.False(string.IsNullOrWhiteSpace(project.ProjectId));
            Assert.Equal(new DirectoryInfo(projectRoot).Name, project.DisplayName);
            Assert.Equal(project.DisplayName, state.DisplayName);
            Assert.Equal(project.CreatedUtc, state.CreatedUtc);
            Assert.Equal(
                ["to-do", "doing", "done"],
                state.Stages.OrderBy(stage => stage.Index).Select(stage => stage.Id).ToArray());
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task DisplayName_and_CreatedUtc_round_trip_in_content()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var service = new DodaluProjectService();
            await service.InitializeAsync(projectRoot);

            var project = await service.LoadProjectAsync(projectRoot);
            project.DisplayName = "Round Trip Board";
            var created = project.CreatedUtc.AddDays(-2);
            project.CreatedUtc = created;
            await service.SaveProjectAsync(projectRoot, project);

            Assert.False(Directory.Exists(Path.Combine(projectRoot, ".dodalu")));

            var reloaded = await service.LoadProjectAsync(projectRoot);
            var state = await service.LoadStateAsync(projectRoot);
            Assert.Equal("Round Trip Board", reloaded.DisplayName);
            Assert.Equal("Round Trip Board", state.DisplayName);
            Assert.Equal(created, reloaded.CreatedUtc);
            Assert.Equal(created, state.CreatedUtc);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task AgentClients_round_trip_in_appdata_shell()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var service = new DodaluProjectService();
            await service.InitializeAsync(projectRoot);

            var project = await service.LoadProjectAsync(projectRoot);
            project.AgentClients = new AgentClientSettings
            {
                EnabledClients = ["codex", "cursor"],
                GuidanceVersion = AgentGuidanceService.CurrentGuidanceVersion
            };
            await service.SaveProjectAsync(projectRoot, project);

            Assert.False(Directory.Exists(Path.Combine(projectRoot, ".dodalu")));

            var shell = await service.LoadShellSessionAsync(projectRoot);
            Assert.Equal(["codex", "cursor"], shell.AgentClients.EnabledClients);
            Assert.Equal(AgentGuidanceService.CurrentGuidanceVersion, shell.AgentClients.GuidanceVersion);

            var reloaded = await service.LoadProjectAsync(projectRoot);
            Assert.Equal(["codex", "cursor"], reloaded.AgentClients.EnabledClients);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task GetThemeModeAsync_reads_and_writes_appdata_look()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var service = new DodaluProjectService();
            await service.InitializeAsync(projectRoot);

            Assert.Equal(ProjectThemeModes.System, await service.GetThemeModeAsync(projectRoot));

            await service.SetThemeModeAsync(projectRoot, ProjectThemeModes.Dark);
            Assert.Equal(ProjectThemeModes.Dark, await service.GetThemeModeAsync(projectRoot));

            await service.SetThemeModeAsync(projectRoot, ProjectThemeModes.Light);
            Assert.Equal(ProjectThemeModes.Light, await service.GetThemeModeAsync(projectRoot));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task RepairWorkspaceAsync_does_not_rewrite_unchanged_content_mtime()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var service = new DodaluProjectService();
            await service.InitializeAsync(projectRoot);
            // Stabilize after create (create + normalize write).
            await service.RepairWorkspaceAsync(projectRoot);

            var contentPath = Path.Combine(projectRoot, "dodalu.json");
            var contentBefore = File.GetLastWriteTimeUtc(contentPath);
            await Task.Delay(40);

            var result = await service.RepairWorkspaceAsync(projectRoot);

            Assert.Equal(contentBefore, File.GetLastWriteTimeUtc(contentPath));
            Assert.DoesNotContain("dodalu.json", result.Updated);
            Assert.Contains("dodalu.json", result.Existing);
            Assert.False(Directory.Exists(Path.Combine(projectRoot, ".dodalu")));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task MoveCardStageAsync_moves_card_to_target_column()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var service = new DodaluProjectService();
            await service.InitializeAsync(projectRoot);
            var state = await service.LoadStateAsync(projectRoot);
            state.Cards.Add(new CardRecord
            {
                Id = "existing-doing",
                Title = "Existing doing",
                Stage = "doing",
                Index = 20
            });
            state.Cards.Add(new CardRecord
            {
                Id = "new-todo",
                Title = "New todo",
                Stage = "to-do",
                Index = 10
            });
            await service.SaveStateAsync(projectRoot, state);

            var moved = await service.MoveCardStageAsync(projectRoot, "new-todo", "doing");
            var updated = await service.LoadStateAsync(projectRoot);
            var card = updated.Cards.Single(candidate => candidate.Id == "new-todo");

            Assert.True(moved.Moved);
            Assert.Equal("doing", card.StageId);
            Assert.Equal(30, card.Index);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task MoveCardStageAsync_returns_not_moved_when_required_stage_mismatches()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var service = new DodaluProjectService();
            await service.InitializeAsync(projectRoot);
            var state = await service.LoadStateAsync(projectRoot);
            state.Cards.Add(new CardRecord
            {
                Id = "todo-card",
                Title = "Todo card",
                Stage = "to-do",
                Index = 10
            });
            await service.SaveStateAsync(projectRoot, state);

            var result = await service.MoveCardStageAsync(
                projectRoot,
                "todo-card",
                "doing",
                requiredCurrentStage: "done");
            var card = (await service.LoadStateAsync(projectRoot)).Cards.Single();

            Assert.False(result.Moved);
            Assert.Equal("to-do", card.StageId);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public void ResolveCreatedUtc_prefers_folder_birth_when_stored_stamp_is_newer()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var folderCreated = new DateTimeOffset(Directory.GetCreationTimeUtc(projectRoot));
            var rewritten = folderCreated.AddHours(2);

            var resolved = DodaluProjectService.ResolveCreatedUtc(projectRoot, rewritten);

            Assert.Equal(folderCreated, resolved);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public void ResolveCreatedUtc_keeps_stored_stamp_when_older_than_folder()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var folderCreated = new DateTimeOffset(Directory.GetCreationTimeUtc(projectRoot));
            var original = folderCreated.AddDays(-3);

            var resolved = DodaluProjectService.ResolveCreatedUtc(projectRoot, original);

            Assert.Equal(original, resolved);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task LoadProjectAsync_heals_rewritten_created_utc()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var service = new DodaluProjectService();
            await service.InitializeAsync(projectRoot);
            var folderCreated = new DateTimeOffset(Directory.GetCreationTimeUtc(projectRoot));

            // Force a bad stamp onto content, then reload.
            var path = Path.Combine(projectRoot, "dodalu.json");
            var json = await File.ReadAllTextAsync(path);
            var badStamp = folderCreated.AddHours(5).UtcDateTime.ToString("o");
            json = System.Text.RegularExpressions.Regex.Replace(
                json,
                "\"createdUtc\"\\s*:\\s*\"[^\"]+\"",
                $"\"createdUtc\": \"{badStamp}\"");
            if (!json.Contains("createdUtc", StringComparison.Ordinal))
            {
                json = json.Insert(json.IndexOf('{') + 1, $"\"createdUtc\":\"{badStamp}\",");
            }

            await File.WriteAllTextAsync(path, json);

            var loaded = await service.LoadProjectAsync(projectRoot);
            Assert.Equal(folderCreated, loaded.CreatedUtc);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task MoveLocalBoardToFolderAsync_moves_content_and_keeps_look_in_appdata()
    {
        var service = new DodaluProjectService();
        var source = await service.CreateLocalBoardAsync("Move Me");
        var dest = Path.Combine(Path.GetTempPath(), "dodalu-move-dest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dest);
        try
        {
            var docs = Path.Combine(source, "docs", "dodalu", "cards");
            Directory.CreateDirectory(docs);
            await File.WriteAllTextAsync(Path.Combine(docs, "note.md"), "hello");

            var project = await service.LoadProjectAsync(source);
            await service.SaveProjectAsync(source, project);

            await service.MoveLocalBoardToFolderAsync(source, dest);

            Assert.True(File.Exists(Path.Combine(dest, "dodalu.json")));
            Assert.True(File.Exists(Path.Combine(dest, "docs", "dodalu", "cards", "note.md")));
            Assert.False(File.Exists(Path.Combine(dest, "dodalu.ui.json")));
            Assert.False(File.Exists(Path.Combine(dest, "shell.json")));
            Assert.False(File.Exists(Path.Combine(source, "dodalu.json")));
            Assert.True(File.Exists(Path.Combine(source, "dodalu.ui.json")));

            var moved = await service.LoadStateAsync(dest);
            Assert.Equal("Move Me", moved.DisplayName);
        }
        finally
        {
            TempDodaluProject.Delete(dest);
            if (Directory.Exists(source))
            {
                Directory.Delete(source, recursive: true);
            }
        }
    }

    [Fact]
    public async Task MoveLocalBoardToFolderAsync_rejects_destination_with_existing_board()
    {
        var service = new DodaluProjectService();
        var source = await service.CreateLocalBoardAsync("Stay Put");
        var dest = Path.Combine(Path.GetTempPath(), "dodalu-move-busy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dest);
        await File.WriteAllTextAsync(Path.Combine(dest, "dodalu.json"), "{}");
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.MoveLocalBoardToFolderAsync(source, dest));
            Assert.True(File.Exists(Path.Combine(source, "dodalu.json")));
        }
        finally
        {
            TempDodaluProject.Delete(dest);
            if (Directory.Exists(source))
            {
                Directory.Delete(source, recursive: true);
            }
        }
    }

    private static string CreateTempProjectRoot()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-project-service-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        return projectRoot;
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        TempDodaluProject.Delete(projectRoot);
    }
}
