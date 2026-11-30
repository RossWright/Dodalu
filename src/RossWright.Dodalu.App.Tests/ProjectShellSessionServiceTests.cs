using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class ProjectShellSessionServiceTests
{
    [Fact]
    public async Task SaveAsync_strips_selection_and_round_trips_docs_history()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-shell-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var boards = Path.Combine(root, "boards");
            var project = Path.Combine(boards, "Dodalu");
            Directory.CreateDirectory(project);
            var service = new ProjectShellSessionService(boards);
            await service.SaveAsync(project, new ProjectShellSession
            {
                ProjectId = "Dodalu",
                SelectedCardIds = ["00015", "00042"],
                LastSelectedCardId = "00042",
                DocsPaneOpen = true,
                CurrentDocument = new ProjectShellDocumentRef
                {
                    CardId = "00042",
                    RelativePath = "docs/dodalu/cards/00042.md",
                    Anchor = "why"
                },
                DocumentBackStack =
                [
                    new ProjectShellDocumentRef
                    {
                        CardId = "00015",
                        RelativePath = "docs/dodalu/cards/ui-zoom-ctrl-wheel.md"
                    }
                ]
            });

            Assert.True(File.Exists(Path.Combine(project, ProjectShellSessionService.FileName)));

            var loaded = await service.LoadAsync(project);
            Assert.Empty(loaded.SelectedCardIds);
            Assert.Null(loaded.LastSelectedCardId);
            Assert.True(loaded.DocsPaneOpen);
            Assert.Equal("00042", loaded.CurrentDocument?.CardId);
            Assert.Equal("docs/dodalu/cards/00042.md", loaded.CurrentDocument?.RelativePath);
            Assert.Equal("why", loaded.CurrentDocument?.Anchor);
            Assert.Single(loaded.DocumentBackStack);
            Assert.Equal("00015", loaded.DocumentBackStack[0].CardId);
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
    public async Task LoadAsync_ignores_legacy_selection_fields()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-shell-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var boards = Path.Combine(root, "boards");
            var project = Path.Combine(boards, "Dodalu");
            Directory.CreateDirectory(project);
            await File.WriteAllTextAsync(
                Path.Combine(project, ProjectShellSessionService.FileName),
                """
                {
                  "projectId": "Dodalu",
                  "selectedCardIds": ["00042"],
                  "lastSelectedCardId": "00042",
                  "collapsedStageIds": ["doing"]
                }
                """);

            var loaded = await new ProjectShellSessionService(boards).LoadAsync(project);
            Assert.Empty(loaded.SelectedCardIds);
            Assert.Null(loaded.LastSelectedCardId);
            Assert.Equal(["doing"], loaded.CollapsedStageIds);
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
    public async Task SaveAsync_round_trips_collapsed_stages_and_card_document()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-shell-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var boards = Path.Combine(root, "boards");
            var project = Path.Combine(boards, "Dodalu");
            Directory.CreateDirectory(project);
            var service = new ProjectShellSessionService(boards);
            await service.SaveAsync(project, new ProjectShellSession
            {
                ProjectId = "Dodalu",
                CollapsedStageIds = ["Doing", "doing", " Done "],
                CardDocument = new CardDocumentShellLayout
                {
                    Placement = "left",
                    LeftWidth = 480,
                    FloatingX = 12,
                    FloatingY = 34
                }
            });

            var loaded = await service.LoadAsync(project);
            Assert.Equal(["Doing", "Done"], loaded.CollapsedStageIds);
            Assert.Equal("left", loaded.CardDocument.Placement);
            Assert.Equal(480, loaded.CardDocument.LeftWidth);
            Assert.Equal(12, loaded.CardDocument.FloatingX);
            Assert.Equal(34, loaded.CardDocument.FloatingY);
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
    public async Task Folder_project_does_not_touch_shell_json_in_the_project_tree()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-shell-untouched-tests", Guid.NewGuid().ToString("N"));
        var boards = Path.Combine(root, "boards");
        var project = Path.Combine(root, "SampleRepo");
        Directory.CreateDirectory(boards);
        Directory.CreateDirectory(project);
        var projectShell = Path.Combine(project, ProjectShellSessionService.FileName);
        try
        {
            await File.WriteAllTextAsync(projectShell, "user project file");
            var service = new ProjectShellSessionService(boards);
            var loaded = await service.LoadAsync(project, "sample-repo");
            Assert.Empty(loaded.CollapsedStageIds);
            Assert.False(File.Exists(Path.Combine(boards, "sample-repo", ProjectShellSessionService.FileName)));
            Assert.Equal("user project file", await File.ReadAllTextAsync(projectShell));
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
    public async Task SaveAsync_round_trips_archived_column_collapsed()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-shell-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var boards = Path.Combine(root, "boards");
            var project = Path.Combine(boards, "Dodalu");
            Directory.CreateDirectory(project);
            var service = new ProjectShellSessionService(boards);
            await service.SaveAsync(project, new ProjectShellSession
            {
                ProjectId = "Dodalu",
                ArchivedColumnCollapsed = false
            });

            var loaded = await service.LoadAsync(project);
            Assert.False(loaded.ArchivedColumnCollapsed);

            await service.SaveAsync(project, new ProjectShellSession
            {
                ProjectId = "Dodalu",
                ArchivedColumnCollapsed = true
            });
            loaded = await service.LoadAsync(project);
            Assert.True(loaded.ArchivedColumnCollapsed);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
