using Microsoft.Extensions.DependencyInjection;
using RossWright.MetalChain;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Views;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class ProjectDashboardControllerTests
{
    [Fact]
    public void CreatePresentation_uses_display_name_for_project_title()
    {
        var presentation = ProjectDashboardController.CreatePresentation("Dodalu");

        Assert.Equal("Dodalu", presentation.ProjectName);
        Assert.Equal("Dodalu: Dodalu", presentation.WindowTitle);
    }

    [Fact]
    public void CreatePresentation_falls_back_when_display_name_blank()
    {
        var presentation = ProjectDashboardController.CreatePresentation("  ");

        Assert.Equal("(Untitled project)", presentation.ProjectName);
        Assert.Equal("Dodalu: (Untitled project)", presentation.WindowTitle);
    }

    [Fact]
    public async Task CreateCardAsync_creates_card_without_backing_doc()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(projectRoot);
            var controller = CreateController(projects);

            var result = await controller.CreateCardAsync(projectRoot, "to-do", "Ship Manual Board", "First summary");

            Assert.Equal(DashboardCardCommandOutcome.Refreshed, result.Outcome);
            Assert.NotNull(result.State);
            var card = Assert.Single(result.State.Cards);
            Assert.Equal("00001", card.Id);
            Assert.Equal(2, result.State.NextCardNumber);
            Assert.Equal("to-do", card.StageId);
            Assert.Equal("First summary", card.Summary);
            Assert.True(string.IsNullOrWhiteSpace(card.BackingDoc));
            Assert.False(Directory.Exists(Path.Combine(projectRoot, "docs", "dodalu", "cards")));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task UpdateCardAsync_updates_title_summary_and_backing_doc()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(projectRoot);
            var state = await projects.LoadStateAsync(projectRoot);
            var card = new CardRecord
            {
                Id = "card-1",
                Title = "Card 1",
                Stage = "to-do",
                Index = 10,
                Summary = "old",
                BackingDoc = "docs/dodalu/cards/card-1.md"
            };
            state.Cards.Add(card);
            await projects.SaveStateAsync(projectRoot, state);
            Directory.CreateDirectory(Path.Combine(projectRoot, "docs", "notes"));
            await File.WriteAllTextAsync(
                Path.Combine(projectRoot, "docs", "notes", "custom.md"),
                "# Custom\n");
            var controller = CreateController(projects);

            var result = await controller.UpdateCardAsync(
                projectRoot,
                card,
                "Renamed",
                "new summary",
                "docs/notes/custom.md");

            Assert.Equal(DashboardCardCommandOutcome.Refreshed, result.Outcome);
            Assert.NotNull(result.State);
            var updated = result.State.Cards.Single();
            Assert.Equal("Renamed", updated.Title);
            Assert.Equal("new summary", updated.Summary);
            Assert.Equal("docs/notes/custom.md", updated.BackingDoc);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task CreateCardAsync_uses_custom_backing_doc_when_provided()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(projectRoot);
            Directory.CreateDirectory(Path.Combine(projectRoot, "docs", "specs"));
            await File.WriteAllTextAsync(
                Path.Combine(projectRoot, "docs", "specs", "feature.md"),
                "# Feature\n");
            var controller = CreateController(projects);

            var result = await controller.CreateCardAsync(
                projectRoot,
                "to-do",
                "Custom Doc Card",
                "Uses existing markdown",
                "docs/specs/feature.md");

            Assert.Equal(DashboardCardCommandOutcome.Refreshed, result.Outcome);
            Assert.NotNull(result.State);
            var card = Assert.Single(result.State.Cards);
            Assert.Equal("docs/specs/feature.md", card.BackingDoc);
            Assert.False(File.Exists(Path.Combine(projectRoot, "docs", "dodalu", "cards", "custom-doc-card.md")));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task UpdateCardAsync_creates_missing_backing_doc_when_path_set()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(projectRoot);
            var state = await projects.LoadStateAsync(projectRoot);
            var card = new CardRecord
            {
                Id = "card-1",
                Title = "Card 1",
                Stage = "to-do",
                Index = 10,
                Summary = "notes"
            };
            state.Cards.Add(card);
            await projects.SaveStateAsync(projectRoot, state);
            var controller = CreateController(projects);

            var result = await controller.UpdateCardAsync(
                projectRoot,
                card,
                "Card 1",
                "notes",
                "docs/dodalu/cards/card-1-spec.md",
                ensureDocument: true);

            Assert.Equal(DashboardCardCommandOutcome.Refreshed, result.Outcome);
            Assert.NotNull(result.State);
            Assert.Equal("docs/dodalu/cards/card-1-spec.md", result.State.Cards.Single().BackingDoc);
            Assert.True(File.Exists(Path.Combine(projectRoot, "docs", "dodalu", "cards", "card-1-spec.md")));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task MoveCardStageAsync_returns_refreshed_state_when_card_moves()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(projectRoot);
            var state = await projects.LoadStateAsync(projectRoot);
            state.Cards.Add(new CardRecord
            {
                Id = "new-todo",
                Title = "New todo",
                Stage = "to-do",
                Index = 10
            });
            await projects.SaveStateAsync(projectRoot, state);
            var controller = CreateController(projects);

            var result = await controller.MoveCardStageAsync(
                projectRoot,
                state.Cards.Single(card => card.Id == "new-todo"),
                "doing");

            Assert.Equal(DashboardCardCommandOutcome.Refreshed, result.Outcome);
            Assert.NotNull(result.State);
            Assert.Equal("doing", result.State.Cards.Single(card => card.Id == "new-todo").StageId);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task MoveCardStageAsync_returns_failure_result_when_move_throws()
    {
        var projects = new DodaluProjectService();
        var controller = new ProjectDashboardController(
            projects,
            new ThrowingMediator(),
            new CardDocumentService(projects));
        var card = new CardRecord
        {
            Id = "card-1",
            Title = "Card 1"
        };

        var result = await controller.MoveCardStageAsync(@"C:\Missing\Project", card, "doing");

        Assert.Equal(DashboardCardCommandOutcome.Failed, result.Outcome);
        Assert.Equal("Could not move card", result.FailureTitle);
        Assert.Contains("Card 1", result.FailureMessage);
        Assert.Contains("boom", result.FailureMessage);
    }

    [Fact]
    public async Task RemoveCardAsync_archives_card_and_refreshes_state()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(projectRoot);
            var state = await projects.LoadStateAsync(projectRoot);
            state.Cards.Add(new CardRecord
            {
                Id = "remove-me",
                Title = "Remove me",
                Stage = "to-do",
                Index = 10
            });
            state.Cards.Add(new CardRecord
            {
                Id = "keep-me",
                Title = "Keep me",
                Stage = "to-do",
                Index = 20
            });
            await projects.SaveStateAsync(projectRoot, state);
            var controller = CreateController(projects);

            var result = await controller.RemoveCardAsync(
                projectRoot,
                state.Cards.Single(card => card.Id == "remove-me"));

            Assert.Equal(DashboardCardCommandOutcome.Refreshed, result.Outcome);
            Assert.NotNull(result.State);
            var archived = Assert.Single(result.State.Cards, card => card.Id == "remove-me");
            Assert.True(archived.IsArchived);
            Assert.Contains(result.State.Cards, card => card.Id == "keep-me" && !card.IsArchived);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task RemoveCardAsync_deletes_card_when_archive_disabled()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(projectRoot);
            var state = await projects.LoadStateAsync(projectRoot);
            state.Features.UseCardArchive = false;
            state.Cards.Add(new CardRecord
            {
                Id = "remove-me",
                Title = "Remove me",
                Stage = "to-do",
                Index = 10
            });
            await projects.SaveStateAsync(projectRoot, state);
            var controller = CreateController(projects);

            var result = await controller.RemoveCardAsync(
                projectRoot,
                state.Cards.Single(card => card.Id == "remove-me"));

            Assert.Equal(DashboardCardCommandOutcome.Refreshed, result.Outcome);
            Assert.NotNull(result.State);
            Assert.DoesNotContain(result.State.Cards, card => card.Id == "remove-me");
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ReplaceStagesAsync_persists_reordered_columns()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(projectRoot);
            var controller = CreateController(projects);

            var result = await controller.ReplaceStagesAsync(
                projectRoot,
                [
                    new StageDefinition { Id = "done", Title = "Done", Index = 10, BackgroundColor = "#111111" },
                    new StageDefinition { Id = "doing", Title = "Doing", Index = 20, BackgroundColor = "#222222" },
                    new StageDefinition { Id = "to-do", Title = "To Do", Index = 30, BackgroundColor = "#333333" }
                ]);

            Assert.Equal(DashboardCardCommandOutcome.Refreshed, result.Outcome);
            Assert.NotNull(result.State);
            Assert.Equal(
                ["done", "doing", "to-do"],
                result.State.Stages.OrderBy(stage => stage.Index).Select(stage => stage.Id).ToArray());
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ReplaceStagesAsync_returns_failure_when_column_still_has_cards()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var projects = new DodaluProjectService();
            await projects.InitializeAsync(projectRoot);
            var state = await projects.LoadStateAsync(projectRoot);
            state.Cards.Add(new CardRecord
            {
                Id = "blocking",
                Title = "Blocking",
                Stage = "doing",
                Index = 10
            });
            await projects.SaveStateAsync(projectRoot, state);
            var controller = CreateController(projects);

            var result = await controller.ReplaceStagesAsync(
                projectRoot,
                [
                    new StageDefinition { Id = "to-do", Title = "To Do", Index = 10 },
                    new StageDefinition { Id = "done", Title = "Done", Index = 20 }
                ]);

            Assert.Equal(DashboardCardCommandOutcome.Failed, result.Outcome);
            Assert.Equal("Could not update stages", result.FailureTitle);
            Assert.Contains("blocking", result.FailureMessage);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    private static string CreateTempProjectRoot()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-dashboard-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        return projectRoot;
    }

    private static ProjectDashboardController CreateController(DodaluProjectService projects)
    {
        var services = new ServiceCollection()
            .AddSingleton<DodaluBoardStore>()
            .AddSingleton<DodaluWorkStore>()
            .AddSingleton<CardNotesStore>()
            .AddMetalChain();
        services.AddMetalChainHandlers(typeof(MoveCardStageHandler));
        services.AddMetalChainHandlers(typeof(CreateCardHandler));
        services.AddMetalChainHandlers(typeof(UpdateCardHandler));
        services.AddMetalChainHandlers(typeof(ArchiveCardsHandler));
        services.AddMetalChainHandlers(typeof(DeleteCardsHandler));
        services.AddMetalChainHandlers(typeof(MoveCardsToStageHandler));
        services.AddMetalChainHandlers(typeof(AdjustCardsTagsHandler));
        services.AddMetalChainHandlers(typeof(PutCardsInBucketHandler));
        services.AddMetalChainHandlers(typeof(MoveCardsToParentHandler));
        services.AddMetalChainHandlers(typeof(DeleteBucketHandler));
        services.AddMetalChainHandlers(typeof(ReplaceStagesHandler));
        services.AddMetalChainHandlers(typeof(UpdateBoardFeaturesHandler));
        var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });

        return new ProjectDashboardController(
            projects,
            provider.GetRequiredService<IMediator>(),
            new CardDocumentService(projects, provider.GetRequiredService<IMediator>()));
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        TempDodaluProject.Delete(projectRoot);
    }

    private sealed class ThrowingMediator : IMediator
    {
        public bool HasHandlerFor(Type requestType)
        {
            return true;
        }

        public bool HasListenerFor(Type requestType)
        {
            return false;
        }

        public Task<TResponse> Send<TResponse>(
            IRequest<TResponse> request,
            CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("boom");
        }

        Task IMediator.Send<TRequest>(
            TRequest request,
            CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("boom");
        }

        public Task<object?> Send(
            object request,
            CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("boom");
        }

        IDisposable IMediator.Listen<TRequest>(Func<TRequest, CancellationToken, Task> listener)
        {
            return new ListenerRegistration();
        }

        private sealed class ListenerRegistration : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
