using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class EffortWorkHandlerTests
{
    [Fact]
    public async Task Initial_estimate_and_work_entries_round_trip()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var boardStore = new DodaluBoardStore();
            var workStore = new DodaluWorkStore();
            await boardStore.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            var created = await new CreateCardHandler(boardStore).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Tracked",
                    Stage = "to-do"
                }),
                CancellationToken.None);

            await new SetCardInitialEstimateHandler(boardStore, workStore).Handle(
                new SetCardInitialEstimateRequest(projectRoot, created.Card.Id, 5m),
                CancellationToken.None);

            var added = await new AddWorkEntryHandler(boardStore, workStore).Handle(
                new AddWorkEntryRequest(
                    projectRoot,
                    created.Card.Id,
                    "2026-08-20",
                    "14:30",
                    2m,
                    3m),
                CancellationToken.None);

            Assert.Equal(3m, added.Snapshot.Remaining);
            Assert.Equal(2m, added.Snapshot.SpentTotal);
            Assert.NotNull(added.Entry.Time);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new SetCardInitialEstimateHandler(boardStore, workStore).Handle(
                    new SetCardInitialEstimateRequest(projectRoot, created.Card.Id, 9m),
                    CancellationToken.None));

            var work = await workStore.LoadAsync(projectRoot);
            Assert.True(work.Cards.ContainsKey(created.Card.Id));

            await new DeleteCardsHandler(boardStore, workStore, new CardNotesStore()).Handle(
                new DeleteCardsRequest(projectRoot, [created.Card.Id]),
                CancellationToken.None);
            work = await workStore.LoadAsync(projectRoot);
            Assert.False(work.Cards.ContainsKey(created.Card.Id));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Null_time_sorts_before_same_day_timed_entry()
    {
        var log = new CardWorkLog
        {
            InitialEstimate = 10m,
            Entries =
            [
                new WorkEntry
                {
                    Id = "a",
                    Date = "2026-08-20",
                    Time = null,
                    Spent = 0,
                    Remaining = 8
                },
                new WorkEntry
                {
                    Id = "b",
                    Date = "2026-08-20",
                    Time = "09:00",
                    Spent = 1,
                    Remaining = 7
                }
            ]
        };

        Assert.Equal(7m, CardWorkRules.RemainingOf(log));
        Assert.Equal("b", CardWorkRules.LatestEntry(log)!.Id);
    }

    [Fact]
    public void Stage_remaining_includes_bucket_children_excludes_archived()
    {
        var state = DodaluState.CreateDefault();
        state.Cards =
        [
            new CardRecord
            {
                Id = "00001",
                Title = "Top",
                Kind = CardKinds.Card,
                Parent = CardParent.ForStage("to-do"),
                Index = 10
            },
            new CardRecord
            {
                Id = "00002",
                Title = "Bucket",
                Kind = CardKinds.Bucket,
                Parent = CardParent.ForStage("to-do"),
                Index = 20
            },
            new CardRecord
            {
                Id = "00003",
                Title = "Nested",
                Kind = CardKinds.Card,
                Parent = CardParent.ForBucket("00002"),
                Index = 10
            },
            new CardRecord
            {
                Id = "00004",
                Title = "Archived",
                Kind = CardKinds.Card,
                Parent = CardParent.ForStage("to-do"),
                Index = 30,
                IsArchived = true
            }
        ];
        state = DodaluBoardRules.Normalize(state);

        var work = new DodaluWorkFile
        {
            Cards =
            {
                ["00001"] = new CardWorkLog { InitialEstimate = 2m },
                ["00003"] = new CardWorkLog { InitialEstimate = 3m },
                ["00004"] = new CardWorkLog { InitialEstimate = 99m }
            }
        };

        Assert.Equal(5m, EffortAggregates.StageRemaining(state, work, "to-do"));
        Assert.Equal(3m, EffortAggregates.BucketRemaining(state, work, "00002"));
        Assert.Equal(0m, EffortAggregates.StageSpent(state, work, "to-do"));
        Assert.Equal(0m, EffortAggregates.BucketSpent(state, work, "00002"));
        Assert.True(EffortAggregates.StageHasAnyEffortSet(state, work, "to-do"));
        Assert.True(EffortAggregates.BucketHasAnyEffortSet(state, work, "00002"));
        Assert.False(EffortAggregates.StageHasAnyEffortSet(state, new DodaluWorkFile(), "to-do"));

        work.Cards["00001"] = new CardWorkLog
        {
            InitialEstimate = 2m,
            Entries =
            [
                new WorkEntry
                {
                    Id = "e1",
                    Date = "2026-08-20",
                    Spent = 1.5m,
                    Remaining = 0.5m
                }
            ]
        };
        Assert.Equal(1.5m, EffortAggregates.StageSpent(state, work, "to-do"));
        Assert.Equal(0m, EffortAggregates.BucketSpent(state, work, "00002"));
    }

    private static string CreateTempProjectRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-effort-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        try
        {
            if (Directory.Exists(projectRoot))
            {
                Directory.Delete(projectRoot, recursive: true);
            }
        }
        catch
        {
            // best-effort
        }
    }
}
