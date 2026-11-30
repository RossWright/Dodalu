using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class MoveCardStageHandlerTests
{
    [Fact]
    public async Task Handle_moves_card_to_target_stage_and_appends_order()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Cards =
                [
                    new CardRecord { Id = "existing-doing", Title = "Existing", Stage = "doing", Index = 20 },
                    new CardRecord { Id = "new-todo", Title = "New todo", Stage = "to-do", Index = 10 }
                ]
            });
            var handler = new MoveCardStageHandler(store);

            var result = await handler.Handle(
                new MoveCardStageRequest(projectRoot, "new-todo", "doing", RequiredCurrentStage: "to-do"),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var moved = state.Cards.Single(card => card.Id == "new-todo");
            Assert.True(result.Moved);
            Assert.Equal("doing", moved.StageId);
            Assert.Equal(30, moved.Index);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Handle_prepends_order_when_requested()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Cards =
                [
                    new CardRecord { Id = "existing-todo", Title = "Existing", Stage = "to-do", Index = 10 },
                    new CardRecord { Id = "doing-card", Title = "Doing", Stage = "doing", Index = 20 }
                ]
            });
            var handler = new MoveCardStageHandler(store);

            var result = await handler.Handle(
                new MoveCardStageRequest(
                    projectRoot,
                    "doing-card",
                    "to-do",
                    Placement: MoveCardStagePlacement.Prepend,
                    RequiredCurrentStage: "doing"),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var moved = state.Cards.Single(card => card.Id == "doing-card");
            Assert.True(result.Moved);
            Assert.Equal("to-do", moved.StageId);
            Assert.Equal(0, moved.Index);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Handle_uses_explicit_order_when_provided()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Cards =
                [
                    new CardRecord { Id = "done-card", Title = "Done", Stage = "done", Index = 10 }
                ]
            });
            var handler = new MoveCardStageHandler(store);

            var result = await handler.Handle(
                new MoveCardStageRequest(projectRoot, "done-card", "doing", Order: 125),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var moved = state.Cards.Single(card => card.Id == "done-card");
            Assert.True(result.Moved);
            Assert.Equal("doing", moved.StageId);
            Assert.Equal(125, moved.Index);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Handle_does_not_move_when_required_current_stage_does_not_match()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Cards =
                [
                    new CardRecord { Id = "done-card", Title = "Done", Stage = "done", Index = 10 }
                ]
            });
            var handler = new MoveCardStageHandler(store);

            var result = await handler.Handle(
                new MoveCardStageRequest(projectRoot, "done-card", "doing", RequiredCurrentStage: "to-do"),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var card = state.Cards.Single(card => card.Id == "done-card");
            Assert.False(result.Moved);
            Assert.Equal("done", card.StageId);
            Assert.Equal("Card 'done-card' is in stage 'done', not 'to-do'.", result.Message);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Handle_inserts_before_target_card_and_renumbers()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Cards =
                [
                    new CardRecord { Id = "a", Title = "A", Stage = "to-do", Index = 10 },
                    new CardRecord { Id = "b", Title = "B", Stage = "to-do", Index = 20 },
                    new CardRecord { Id = "c", Title = "C", Stage = "doing", Index = 10 }
                ]
            });
            var handler = new MoveCardStageHandler(store);

            var result = await handler.Handle(
                new MoveCardStageRequest(
                    projectRoot,
                    "c",
                    "to-do",
                    BeforeCardId: "b",
                    InsertAtPosition: true),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var ordered = state.Cards
                .Where(card => card.StageId == "to-do")
                .OrderBy(card => card.Index)
                .Select(card => card.Id)
                .ToArray();
            Assert.True(result.Moved);
            Assert.Equal(["a", "c", "b"], ordered);
            Assert.Equal([10, 20, 30], state.Cards
                .Where(card => card.StageId == "to-do")
                .OrderBy(card => card.Index)
                .Select(card => card.Index)
                .ToArray());
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Handle_reorders_within_same_stage()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Cards =
                [
                    new CardRecord { Id = "a", Title = "A", Stage = "to-do", Index = 10 },
                    new CardRecord { Id = "b", Title = "B", Stage = "to-do", Index = 20 },
                    new CardRecord { Id = "c", Title = "C", Stage = "to-do", Index = 30 }
                ]
            });
            var handler = new MoveCardStageHandler(store);

            var result = await handler.Handle(
                new MoveCardStageRequest(
                    projectRoot,
                    "c",
                    "to-do",
                    BeforeCardId: "a",
                    InsertAtPosition: true),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var ordered = state.Cards
                .Where(card => card.StageId == "to-do")
                .OrderBy(card => card.Index)
                .Select(card => card.Id)
                .ToArray();
            Assert.True(result.Moved);
            Assert.Equal(["c", "a", "b"], ordered);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Handle_returns_not_moved_when_insert_position_unchanged()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Cards =
                [
                    new CardRecord { Id = "a", Title = "A", Stage = "to-do", Index = 10 },
                    new CardRecord { Id = "b", Title = "B", Stage = "to-do", Index = 20 }
                ]
            });
            var handler = new MoveCardStageHandler(store);

            var result = await handler.Handle(
                new MoveCardStageRequest(
                    projectRoot,
                    "a",
                    "to-do",
                    BeforeCardId: "b",
                    InsertAtPosition: true),
                CancellationToken.None);

            Assert.False(result.Moved);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Handle_reparents_contained_card_to_a_stage_and_leaves_the_bucket()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Cards =
                [
                    new CardRecord
                    {
                        Id = "00010",
                        Title = "Group",
                        Kind = CardKinds.Bucket,
                        Parent = CardParent.ForStage("to-do"),
                        Index = 10
                    },
                    new CardRecord
                    {
                        Id = "00001",
                        Title = "Nested",
                        Parent = CardParent.ForBucket("00010"),
                        Index = 10
                    }
                ],
                NextCardNumber = 11
            });

            var result = await new MoveCardStageHandler(store).Handle(
                new MoveCardStageRequest(projectRoot, "00001", "doing"),
                CancellationToken.None);

            Assert.True(result.Moved);
            var state = await store.LoadStateAsync(projectRoot);
            var moved = state.Cards.Single(card => card.Id == "00001");
            Assert.True(moved.Parent?.IsStage("doing"));
            Assert.True(state.Cards.Single(card => card.Id == "00010").Parent?.IsStage("to-do"));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Handle_moves_bucket_to_another_stage_without_rewriting_children()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Cards =
                [
                    new CardRecord
                    {
                        Id = "00010",
                        Title = "Group",
                        Kind = CardKinds.Bucket,
                        Parent = CardParent.ForStage("to-do"),
                        Index = 10
                    },
                    new CardRecord
                    {
                        Id = "00001",
                        Title = "Nested",
                        Parent = CardParent.ForBucket("00010"),
                        Index = 10
                    }
                ],
                NextCardNumber = 11
            });

            var result = await new MoveCardStageHandler(store).Handle(
                new MoveCardStageRequest(projectRoot, "00010", "doing"),
                CancellationToken.None);

            Assert.True(result.Moved);
            var state = await store.LoadStateAsync(projectRoot);
            Assert.True(state.Cards.Single(card => card.Id == "00010").Parent?.IsStage("doing"));
            Assert.True(state.Cards.Single(card => card.Id == "00001").Parent?.IsBucket("00010"));
            Assert.Equal("doing", DodaluBoardRules.GetParentStageId(
                state,
                state.Cards.Single(card => card.Id == "00001")));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    private static string CreateTempProjectRoot()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-core-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        Directory.CreateDirectory(Path.Combine(projectRoot, ".dodalu"));
        return projectRoot;
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        if (Directory.Exists(projectRoot))
        {
            Directory.Delete(projectRoot, recursive: true);
        }
    }
}
