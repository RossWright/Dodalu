using System.Text.Json;
using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class BoardOperationHandlerTests
{
    [Fact]
    public async Task GetBoard_creates_default_state_file_when_missing()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            var handler = new GetBoardHandler(store);

            var result = await handler.Handle(new GetBoardRequest(projectRoot), CancellationToken.None);

            Assert.True(File.Exists(store.GetContentPath(projectRoot)));
            Assert.Equal(projectRoot, result.ProjectRoot);
            Assert.Equal(
                ["to-do", "doing", "done"],
                result.Board.Stages.OrderBy(stage => stage.Index).Select(stage => stage.Id).ToArray());
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task CreateCard_adds_card_with_next_order()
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
                    new CardRecord { Id = "00001", Title = "Existing", Stage = "to-do", Index = 20 }
                ],
                NextCardNumber = 2
            });
            var handler = new CreateCardHandler(store);

            var result = await handler.Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "New card"
                }),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var card = state.Cards.Single(card => card.Id == "00002");
            Assert.True(result.Created);
            Assert.Equal("00002", result.Card.Id);
            Assert.Equal("to-do", card.StageId);
            Assert.Equal(30, card.Index);
            Assert.Equal(3, state.NextCardNumber);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task CreateCard_persists_bucket_kind()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            var handler = new CreateCardHandler(store);

            var created = await handler.Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "New bucket",
                    Kind = CardKinds.Bucket,
                    Stage = "doing"
                }),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var bucket = state.Cards.Single(card => card.Id == created.Card.Id);
            Assert.Equal(CardKinds.Bucket, bucket.Kind);
            Assert.Equal("doing", bucket.StageId);
            Assert.Null(bucket.Summary);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task UpdateCard_preserves_bucket_kind_when_kind_omitted()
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
                        Id = "00001",
                        Title = "New bucket",
                        Kind = CardKinds.Bucket,
                        Parent = CardParent.ForStage("to-do"),
                        Index = 10
                    }
                ],
                NextCardNumber = 2
            });

            await new UpdateCardHandler(store).Handle(
                new UpdateCardRequest(projectRoot, new BoardCardInput
                {
                    Id = "00001",
                    Title = "Renamed bucket",
                    Summary = "should not apply"
                }),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var bucket = state.Cards.Single();
            Assert.Equal(CardKinds.Bucket, bucket.Kind);
            Assert.Equal("Renamed bucket", bucket.Title);
            Assert.Null(bucket.Summary);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task CreateCard_increments_numeric_ids_atomically()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            var handler = new CreateCardHandler(store);

            var first = await handler.Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput { Title = "One" }),
                CancellationToken.None);
            var second = await handler.Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput { Title = "Two" }),
                CancellationToken.None);

            Assert.Equal("00001", first.Card.Id);
            Assert.Equal("00002", second.Card.Id);
            var state = await store.LoadStateAsync(projectRoot);
            Assert.Equal(3, state.NextCardNumber);
            Assert.Equal(["00001", "00002"], state.Cards.Select(card => card.Id).OrderBy(id => id).ToArray());
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task UpdateCard_preserves_stage_and_updates_optional_fields()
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
                        Id = "existing",
                        Title = "Existing",
                        Stage = "doing",
                        Index = 20,
                        Summary = "old"
                    }
                ]
            });
            var handler = new UpdateCardHandler(store);

            var result = await handler.Handle(
                new UpdateCardRequest(projectRoot, new BoardCardInput
                {
                    Id = "existing",
                    Title = "Updated",
                    Stage = "done",
                    Summary = "   "
                }),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var card = state.Cards.Single(card => card.Id == "existing");
            Assert.True(result.Updated);
            Assert.Equal("Updated", card.Title);
            Assert.Equal("doing", card.StageId);
            Assert.Null(card.Summary);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ReplaceTags_updates_catalog_and_strips_deleted_ids_from_cards()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Tags =
                [
                    new TagDefinition { Id = "bug", Title = "Bug", Color = "#e57373" },
                    new TagDefinition { Id = "docs", Title = "Docs", Color = "#64b5f6" }
                ],
                Cards =
                [
                    new CardRecord
                    {
                        Id = "existing",
                        Title = "Existing",
                        Stage = "to-do",
                        Tags = ["bug", "docs"]
                    }
                ]
            });

            var result = await new ReplaceTagsHandler(store).Handle(
                new ReplaceTagsRequest(
                    projectRoot,
                    [
                        new TagDefinition { Id = "bug", Title = "Defect", Color = "#ef5350" }
                    ]),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            Assert.True(result.Updated);
            Assert.Equal(["bug"], state.Tags.Select(tag => tag.Id).ToArray());
            Assert.Equal("Defect", state.Tags[0].Title);
            Assert.Equal(["bug"], state.Cards[0].Tags);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task CreateCard_persists_tag_ids()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Tags =
                [
                    new TagDefinition { Id = "bug", Title = "Bug", Color = "#e57373" }
                ]
            });

            await new CreateCardHandler(store).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Tagged card",
                    Tags = ["bug"]
                }),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            Assert.Equal(["bug"], state.Cards.Single(card => card.Id == "00001").Tags);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task CreateCard_creates_new_tag_from_title_with_unique_color()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());

            await new CreateCardHandler(store).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Tagged card",
                    Tags = ["Urgent"]
                }),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            var tag = Assert.Single(state.Tags);
            Assert.Equal("urgent", tag.Id);
            Assert.Equal("Urgent", tag.Title);
            Assert.Contains(tag.Color, TagColorPalette.Swatches, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("00001", state.Cards.Single().Id);
            Assert.Equal(["urgent"], state.Cards.Single().Tags);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task UpdateCard_addTags_and_removeTags_adjust_without_full_replace()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Tags =
                [
                    new TagDefinition { Id = "bug", Title = "Bug", Color = "#e57373" },
                    new TagDefinition { Id = "docs", Title = "Docs", Color = "#64b5f6" }
                ],
                Cards =
                [
                    new CardRecord
                    {
                        Id = "existing",
                        Title = "Existing",
                        Stage = "to-do",
                        Tags = ["bug"]
                    }
                ]
            });

            await new UpdateCardHandler(store).Handle(
                new UpdateCardRequest(projectRoot, new BoardCardInput
                {
                    Id = "existing",
                    AddTags = ["Docs"],
                    RemoveTags = ["bug"]
                }),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            Assert.Equal(["docs"], state.Cards.Single().Tags);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ListCards_filters_by_stage()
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
                    new CardRecord { Id = "todo", Title = "Todo", Stage = "to-do", Index = 10 },
                    new CardRecord { Id = "doing", Title = "Doing", Stage = "doing", Index = 10 }
                ]
            });
            var handler = new ListCardsHandler(store);

            var result = await handler.Handle(new ListCardsRequest(projectRoot, "doing"), CancellationToken.None);

            Assert.Equal(1, result.Count);
            Assert.Equal("doing", result.Cards.Single().Id);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ReplaceStages_and_UpdateBoardAppearance_persist_column_and_wallpaper_settings()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());

            var stages = await new ReplaceStagesHandler(store).Handle(
                new ReplaceStagesRequest(
                    projectRoot,
                    [
                        new StageDefinition { Id = "backlog", Title = "Backlog", Index = 10, BackgroundColor = "#112233" },
                        new StageDefinition { Id = "shipped", Title = "Shipped", Index = 20, BackgroundColor = "#445566" }
                    ]),
                CancellationToken.None);
            var appearance = await new UpdateBoardAppearanceHandler(store).Handle(
                new UpdateBoardAppearanceRequest(
                    projectRoot,
                    new BoardAppearance
                    {
                        BackgroundColor = "#abcdef",
                        CardBackgroundColor = "#111111",
                        CardForegroundColor = "#eeeeee",
                        SelectionColor = "#fec33d",
                        SelectionForegroundColor = "#18202b",
                        ChangeSelectedCardColors = true,
                        BucketColor = "#14191f",
                        BucketForegroundColor = "#f7f9fc",
                        BucketCardColor = "#1c2128",
                        BucketCardForegroundColor = "#f7f9fc",
                        WallpaperFile = "wallpaper.png",
                        WallpaperMode = WallpaperModes.Zoom,
                        ColumnOpacity = 0.75
                    }),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            Assert.True(stages.Updated);
            Assert.True(appearance.Updated);
            Assert.Equal(["backlog", "shipped"], state.Stages.Select(stage => stage.Id).ToArray());
            Assert.Equal("#112233", state.Stages[0].BackgroundColor);
            Assert.Equal("#abcdef", state.Appearance.BackgroundColor);
            Assert.Equal("#111111", state.Appearance.CardBackgroundColor);
            Assert.Equal("#eeeeee", state.Appearance.CardForegroundColor);
            Assert.Equal("#fec33d", state.Appearance.SelectionColor);
            Assert.Equal("#18202b", state.Appearance.SelectionForegroundColor);
            Assert.True(state.Appearance.ChangeSelectedCardColors);
            Assert.Equal("#14191f", state.Appearance.BucketColor);
            Assert.Equal("#f7f9fc", state.Appearance.BucketForegroundColor);
            Assert.Equal("#1c2128", state.Appearance.BucketCardColor);
            Assert.Equal("#f7f9fc", state.Appearance.BucketCardForegroundColor);
            Assert.Equal("wallpaper.png", state.Appearance.WallpaperFile);
            Assert.Equal(WallpaperModes.Zoom, state.Appearance.WallpaperMode);
            Assert.Equal(0.75, state.Appearance.ColumnOpacity);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task UpdateBoardFeatures_persists_center_stage_titles()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());

            var features = BoardFeatures.CreateDefault();
            features.CenterStageTitles = true;
            var result = await new UpdateBoardFeaturesHandler(store).Handle(
                new UpdateBoardFeaturesRequest(projectRoot, features),
                CancellationToken.None);

            Assert.True(result.Updated);
            Assert.True(result.Features.CentersStageTitles);

            var reloaded = await store.LoadStateAsync(projectRoot);
            Assert.True(reloaded.Features.CentersStageTitles);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task UpdateBoardFeatures_persists_board_chrome_settings()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());

            var features = BoardFeatures.CreateDefault();
            features.ShowProjectPath = false;
            features.ShowUndoRedo = false;
            features.SearchChrome = BoardSearchChrome.AlwaysIncludeSpecs;
            features.ArchiveChrome = BoardArchiveChrome.Icon;
            features.CoverImagePosition = BoardCoverImagePosition.AboveTitle;
            var result = await new UpdateBoardFeaturesHandler(store).Handle(
                new UpdateBoardFeaturesRequest(projectRoot, features),
                CancellationToken.None);

            Assert.True(result.Updated);
            Assert.False(result.Features.ShowsProjectPath);
            Assert.False(result.Features.ShowsUndoRedo);
            Assert.Equal(BoardSearchChrome.AlwaysIncludeSpecs, result.Features.SearchChromeMode);
            Assert.Equal(BoardArchiveChrome.Icon, result.Features.ArchiveChromeMode);
            Assert.Equal(BoardCoverImagePosition.AboveTitle, result.Features.CoverImagePositionMode);

            var reloaded = await store.LoadStateAsync(projectRoot);
            Assert.False(reloaded.Features.ShowsProjectPath);
            Assert.False(reloaded.Features.ShowsUndoRedo);
            Assert.Equal(BoardSearchChrome.AlwaysIncludeSpecs, reloaded.Features.SearchChromeMode);
            Assert.Equal(BoardArchiveChrome.Icon, reloaded.Features.ArchiveChromeMode);
            Assert.Equal(BoardCoverImagePosition.AboveTitle, reloaded.Features.CoverImagePositionMode);

            features.SearchChrome = "not-a-mode";
            features.ArchiveChrome = "mystery";
            features.CoverImagePosition = "invalid";
            await new UpdateBoardFeaturesHandler(store).Handle(
                new UpdateBoardFeaturesRequest(projectRoot, features),
                CancellationToken.None);
            var normalized = await store.LoadStateAsync(projectRoot);
            Assert.Equal(BoardSearchChrome.ToggleSpecs, normalized.Features.SearchChromeMode);
            Assert.Equal(BoardArchiveChrome.Column, normalized.Features.ArchiveChromeMode);
            Assert.Equal(BoardCoverImagePosition.BetweenTitleAndSummary, normalized.Features.CoverImagePositionMode);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task UpdateBoardFeatures_persists_sticky_search_include_specs()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());

            var features = BoardFeatures.CreateDefault();
            Assert.False(features.SearchesSpecs);

            features.SearchIncludeSpecs = true;
            await new UpdateBoardFeaturesHandler(store).Handle(
                new UpdateBoardFeaturesRequest(projectRoot, features),
                CancellationToken.None);

            var reloaded = await store.LoadStateAsync(projectRoot);
            Assert.True(reloaded.Features.SearchIncludeSpecs);
            Assert.True(reloaded.Features.SearchesSpecs);

            // Forced modes ignore the sticky switch without erasing it.
            features.SearchChrome = BoardSearchChrome.NeverIncludeSpecs;
            await new UpdateBoardFeaturesHandler(store).Handle(
                new UpdateBoardFeaturesRequest(projectRoot, features),
                CancellationToken.None);

            var forced = await store.LoadStateAsync(projectRoot);
            Assert.True(forced.Features.SearchIncludeSpecs);
            Assert.False(forced.Features.SearchesSpecs);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ValidateBoard_returns_findings()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var statePath = new DodaluBoardStore().GetContentPath(projectRoot);
            await File.WriteAllTextAsync(
                statePath,
                JsonSerializer.Serialize(
                    new DodaluState
                    {
                        Stages = DodaluState.CreateDefault().Stages,
                        Cards =
                        [
                            new CardRecord { Id = "00001", Title = "First", Stage = "to-do", Index = 10 },
                            new CardRecord { Id = "00001", Title = "Second", Stage = "missing", Index = 20 }
                        ]
                    },
                    DodaluJsonOptions.Create(indented: true)));
            var handler = new ValidateBoardHandler(new DodaluBoardStore());

            var result = await handler.Handle(new ValidateBoardRequest(projectRoot), CancellationToken.None);

            Assert.False(result.Ok);
            Assert.Contains("Duplicate card id '00001'.", result.Findings);
            Assert.Contains(result.Findings, finding => finding.Contains("unknown stage", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ArchiveCards_marks_cards_archived_without_removing()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            await new CreateCardHandler(store).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Keep",
                    Stage = "to-do"
                }),
                CancellationToken.None);
            await new CreateCardHandler(store).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Archive",
                    Stage = "to-do"
                }),
                CancellationToken.None);

            var archived = await new ArchiveCardsHandler(store).Handle(
                new ArchiveCardsRequest(projectRoot, ["00002"]),
                CancellationToken.None);

            Assert.Equal(1, archived.ArchivedCount);
            var state = await store.LoadStateAsync(projectRoot);
            var archivedCard = Assert.Single(state.Cards, card => card.Id == "00002");
            Assert.True(archivedCard.IsArchived);
            Assert.NotNull(archivedCard.ArchivedAtUtc);
            Assert.True(archivedCard.ArchivedAtUtc <= DateTimeOffset.UtcNow.AddMinutes(1));
            Assert.True(archivedCard.ArchivedAtUtc >= DateTimeOffset.UtcNow.AddMinutes(-5));
            Assert.Contains(state.Cards, card => card.Id == "00001" && !card.IsArchived);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task DeleteCards_removes_cards_from_board()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            await new CreateCardHandler(store).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Keep",
                    Stage = "to-do"
                }),
                CancellationToken.None);
            await new CreateCardHandler(store).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Delete",
                    Stage = "to-do"
                }),
                CancellationToken.None);

            var deleted = await new DeleteCardsHandler(store, new DodaluWorkStore(), new CardNotesStore()).Handle(
                new DeleteCardsRequest(projectRoot, ["00002"]),
                CancellationToken.None);

            Assert.Equal(1, deleted.DeletedCount);
            var state = await store.LoadStateAsync(projectRoot);
            Assert.DoesNotContain(state.Cards, card => card.Id == "00002");
            Assert.Contains(state.Cards, card => card.Id == "00001");
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task MoveCardStage_restores_archived_card()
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
                        Id = "00001",
                        Title = "Archived",
                        Stage = "to-do",
                        Index = 10,
                        IsArchived = true
                    }
                ]
            });

            var moved = await new MoveCardStageHandler(store).Handle(
                new MoveCardStageRequest(projectRoot, "00001", "doing"),
                CancellationToken.None);

            Assert.True(moved.Moved);
            var state = await store.LoadStateAsync(projectRoot);
            var card = Assert.Single(state.Cards);
            Assert.False(card.IsArchived);
            Assert.Equal("doing", card.StageId);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ListCards_excludes_archived_cards()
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
                    new CardRecord { Id = "00001", Title = "Live", Stage = "to-do", Index = 10 },
                    new CardRecord
                    {
                        Id = "00002",
                        Title = "Archived",
                        Stage = "to-do",
                        Index = 20,
                        IsArchived = true
                    }
                ]
            });

            var listed = await new ListCardsHandler(store).Handle(
                new ListCardsRequest(projectRoot),
                CancellationToken.None);

            Assert.Equal(1, listed.Count);
            Assert.Equal("00001", Assert.Single(listed.Cards).Id);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task MoveCardsToStage_moves_requested_cards_preserving_relative_order()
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
                    new CardRecord { Id = "c", Title = "C", Stage = "to-do", Index = 30 },
                    new CardRecord { Id = "existing", Title = "Existing", Stage = "doing", Index = 10 }
                ]
            });

            var result = await new MoveCardsToStageHandler(store).Handle(
                new MoveCardsToStageRequest(projectRoot, ["a", "c"], "doing"),
                CancellationToken.None);

            Assert.Equal(2, result.MovedCount);
            var state = await store.LoadStateAsync(projectRoot);
            Assert.Equal(
                ["existing", "a", "c"],
                state.Cards
                    .Where(card => card.StageId == "doing")
                    .OrderBy(card => card.Index)
                    .Select(card => card.Id)
                    .ToArray());
            Assert.Equal(["b"], state.Cards
                .Where(card => card.StageId == "to-do")
                .Select(card => card.Id)
                .ToArray());
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task AdjustCardsTags_adds_and_removes_in_one_state_write()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, new DodaluState
            {
                Stages = DodaluState.CreateDefault().Stages,
                Tags =
                [
                    new TagDefinition { Id = "bug", Title = "Bug", Color = "#e57373" },
                    new TagDefinition { Id = "docs", Title = "Docs", Color = "#64b5f6" }
                ],
                Cards =
                [
                    new CardRecord { Id = "a", Title = "A", Stage = "to-do", Index = 10, Tags = ["bug"] },
                    new CardRecord { Id = "b", Title = "B", Stage = "to-do", Index = 20, Tags = [] },
                    new CardRecord { Id = "c", Title = "C", Stage = "to-do", Index = 30, Tags = ["bug", "docs"] }
                ]
            });

            var add = await new AdjustCardsTagsHandler(store).Handle(
                new AdjustCardsTagsRequest(projectRoot, ["a", "b", "c"], AddTagId: "docs"),
                CancellationToken.None);
            Assert.Equal(2, add.UpdatedCount);

            var afterAdd = await store.LoadStateAsync(projectRoot);
            Assert.Equal(["bug", "docs"], afterAdd.Cards.Single(card => card.Id == "a").Tags);
            Assert.Equal(["docs"], afterAdd.Cards.Single(card => card.Id == "b").Tags);
            Assert.Equal(["bug", "docs"], afterAdd.Cards.Single(card => card.Id == "c").Tags);

            var remove = await new AdjustCardsTagsHandler(store).Handle(
                new AdjustCardsTagsRequest(projectRoot, ["a", "b", "c"], RemoveTagId: "bug"),
                CancellationToken.None);
            Assert.Equal(2, remove.UpdatedCount);

            var afterRemove = await store.LoadStateAsync(projectRoot);
            Assert.Equal(["docs"], afterRemove.Cards.Single(card => card.Id == "a").Tags);
            Assert.Equal(["docs"], afterRemove.Cards.Single(card => card.Id == "b").Tags);
            Assert.Equal(["docs"], afterRemove.Cards.Single(card => card.Id == "c").Tags);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ReplaceStages_allows_empty_column_titles()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());

            await new ReplaceStagesHandler(store).Handle(
                new ReplaceStagesRequest(
                    projectRoot,
                    [
                        new StageDefinition { Id = "alpha", Title = "", Index = 10, BackgroundColor = "#112233" },
                        new StageDefinition { Id = "beta", Title = "Beta", Index = 20, BackgroundColor = "#445566" }
                    ]),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            Assert.Equal("", state.Stages.Single(stage => stage.Id == "alpha").Title);
            Assert.Equal("Beta", state.Stages.Single(stage => stage.Id == "beta").Title);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ReplaceStages_persists_column_width()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());

            await new ReplaceStagesHandler(store).Handle(
                new ReplaceStagesRequest(
                    projectRoot,
                    [
                        new StageDefinition
                        {
                            Id = "backlog",
                            Title = "Backlog",
                            Index = 10,
                            BackgroundColor = "#112233",
                            Width = 3
                        },
                        new StageDefinition
                        {
                            Id = "now",
                            Title = "Now",
                            Index = 20,
                            BackgroundColor = "#445566",
                            Width = 2
                        }
                    ]),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            Assert.Equal(3, state.Stages.Single(stage => stage.Id == "backlog").Width);
            Assert.Equal(2, state.Stages.Single(stage => stage.Id == "now").Width);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ReplaceStages_rejects_empty_column_list()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            await store.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            var handler = new ReplaceStagesHandler(store);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new ReplaceStagesRequest(projectRoot, []), CancellationToken.None));

            Assert.Contains("At least one stage", ex.Message);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ReplaceStages_rejects_removing_column_that_still_has_cards()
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
                    new CardRecord { Id = "stuck", Title = "Stuck", Stage = "doing", Index = 10 }
                ]
            });
            var handler = new ReplaceStagesHandler(store);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(
                    new ReplaceStagesRequest(
                        projectRoot,
                        [
                            new StageDefinition { Id = "to-do", Title = "To Do", Index = 10 },
                            new StageDefinition { Id = "done", Title = "Done", Index = 20 }
                        ]),
                    CancellationToken.None));

            Assert.Contains("stuck", ex.Message);
            var state = await store.LoadStateAsync(projectRoot);
            Assert.Contains(state.Stages, stage => stage.Id == "doing");
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ReplaceStages_allows_column_remove_after_cards_are_archived()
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
                    new CardRecord { Id = "move-me", Title = "Move me", Stage = "doing", Index = 10 },
                    new CardRecord { Id = "keep", Title = "Keep", Stage = "to-do", Index = 10 }
                ]
            });

            await new ArchiveCardsHandler(store).Handle(
                new ArchiveCardsRequest(projectRoot, ["move-me"]),
                CancellationToken.None);

            await new ReplaceStagesHandler(store).Handle(
                new ReplaceStagesRequest(
                    projectRoot,
                    [
                        new StageDefinition { Id = "to-do", Title = "To Do", Index = 10 },
                        new StageDefinition { Id = "done", Title = "Done", Index = 20 }
                    ]),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            Assert.Equal(["to-do", "done"], state.Stages.OrderBy(stage => stage.Index).Select(stage => stage.Id).ToArray());
            var archived = Assert.Single(state.Cards, card => card.Id == "move-me");
            Assert.True(archived.IsArchived);
            Assert.Equal("doing", archived.StageId);
            Assert.Equal("to-do", state.Cards.Single(card => card.Id == "keep").StageId);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ReplaceStages_reorders_columns_without_dropping_cards()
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
                    new CardRecord { Id = "b", Title = "B", Stage = "doing", Index = 10 },
                    new CardRecord { Id = "c", Title = "C", Stage = "done", Index = 10 }
                ]
            });

            await new ReplaceStagesHandler(store).Handle(
                new ReplaceStagesRequest(
                    projectRoot,
                    [
                        new StageDefinition { Id = "done", Title = "Done", Index = 10 },
                        new StageDefinition { Id = "doing", Title = "Doing", Index = 20 },
                        new StageDefinition { Id = "to-do", Title = "To Do", Index = 30 }
                    ]),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            Assert.Equal(["done", "doing", "to-do"], state.Stages.OrderBy(stage => stage.Index).Select(stage => stage.Id).ToArray());
            Assert.Equal(3, state.Cards.Count);
            Assert.Equal("doing", state.Cards.Single(card => card.Id == "b").StageId);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Load_migrates_legacy_stage_and_omits_it_on_write()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var store = new DodaluBoardStore();
            var contentPath = store.GetContentPath(projectRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(contentPath)!);
            await File.WriteAllTextAsync(
                contentPath,
                """
                {
                  "schemaVersion": 5,
                  "projectId": "legacy",
                  "stages": [
                    { "id": "to-do", "title": "To Do", "index": 10 },
                    { "id": "doing", "title": "Doing", "index": 20 }
                  ],
                  "cards": [
                    { "id": "00001", "title": "Legacy", "stage": "doing", "index": 10 }
                  ],
                  "nextCardNumber": 2
                }
                """);

            var state = await store.LoadStateAsync(projectRoot);
            var card = state.Cards.Single();
            Assert.True(card.Parent?.IsStage("doing"));
            Assert.Null(card.Stage);

            await store.SaveStateAsync(projectRoot, state);
            var json = await File.ReadAllTextAsync(contentPath);
            using var document = JsonDocument.Parse(json);
            var saved = document.RootElement.GetProperty("cards").EnumerateArray().Single();
            Assert.False(saved.TryGetProperty("stage", out _));
            Assert.Equal("card", saved.GetProperty("kind").GetString());
            Assert.Equal("stage", saved.GetProperty("parent").GetProperty("type").GetString());
            Assert.Equal("doing", saved.GetProperty("parent").GetProperty("id").GetString());
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ListCards_parent_and_includeContained()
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
                        Title = "Inside",
                        Parent = CardParent.ForBucket("00010"),
                        Index = 10
                    },
                    new CardRecord
                    {
                        Id = "00002",
                        Title = "Top",
                        Parent = CardParent.ForStage("to-do"),
                        Index = 20
                    }
                ],
                NextCardNumber = 11
            });

            var top = await new ListCardsHandler(store).Handle(
                new ListCardsRequest(projectRoot, "to-do"),
                CancellationToken.None);
            Assert.Equal(2, top.Count);
            Assert.DoesNotContain(top.Cards, card => card.Id == "00001");

            var contained = await new ListCardsHandler(store).Handle(
                new ListCardsRequest(projectRoot, "to-do", IncludeContained: true),
                CancellationToken.None);
            Assert.Equal(3, contained.Count);
            Assert.Contains(contained.Cards, card => card.Id == "00001");

            var children = await new ListCardsHandler(store).Handle(
                new ListCardsRequest(projectRoot, Parent: CardParent.ForBucket("00010")),
                CancellationToken.None);
            Assert.Equal(["00001"], children.Cards.Select(card => card.Id).ToArray());
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task PutCardsInBucket_creates_bucket_and_hides_children_from_list_cards()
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
                    new CardRecord { Id = "00001", Title = "A", Stage = "to-do", Index = 10 },
                    new CardRecord { Id = "00002", Title = "B", Stage = "to-do", Index = 20 }
                ],
                NextCardNumber = 3
            });

            var put = await new PutCardsInBucketHandler(store).Handle(
                new PutCardsInBucketRequest(projectRoot, ["00001", "00002"], "Group"),
                CancellationToken.None);
            Assert.True(put.Created);
            Assert.Equal(2, put.ChildIds.Count);

            var listed = await new ListCardsHandler(store).Handle(
                new ListCardsRequest(projectRoot, "to-do"),
                CancellationToken.None);
            Assert.Equal(1, listed.Count);
            Assert.Equal(put.Bucket.Id, listed.Cards.Single().Id);
            Assert.Equal(CardKinds.Bucket, listed.Cards.Single().Kind);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task ArchiveCards_on_bucket_cascades_to_children()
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
                        Title = "A",
                        Parent = CardParent.ForBucket("00010"),
                        Index = 10
                    }
                ],
                NextCardNumber = 11
            });

            var archived = await new ArchiveCardsHandler(store).Handle(
                new ArchiveCardsRequest(projectRoot, ["00010"]),
                CancellationToken.None);

            Assert.Equal(2, archived.ArchivedCount);
            var state = await store.LoadStateAsync(projectRoot);
            Assert.True(state.Cards.Single(card => card.Id == "00010").IsArchived);
            var child = state.Cards.Single(card => card.Id == "00001");
            Assert.True(child.IsArchived);
            Assert.True(child.Parent?.IsBucket("00010"));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task DeleteBucket_move_then_replace_stages_can_remove_empty_column()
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
                        Parent = CardParent.ForStage("doing"),
                        Index = 10
                    },
                    new CardRecord
                    {
                        Id = "00001",
                        Title = "A",
                        Parent = CardParent.ForBucket("00010"),
                        Index = 10
                    }
                ],
                NextCardNumber = 11
            });

            var reject = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new ReplaceStagesHandler(store).Handle(
                    new ReplaceStagesRequest(
                        projectRoot,
                        [
                            new StageDefinition { Id = "to-do", Title = "To Do", Index = 10 },
                            new StageDefinition { Id = "done", Title = "Done", Index = 20 }
                        ]),
                    CancellationToken.None));
            Assert.Contains("00010", reject.Message);

            await new DeleteBucketHandler(store).Handle(
                new DeleteBucketRequest(
                    projectRoot,
                    "00010",
                    BucketChildDisposition.MoveToStage,
                    "to-do"),
                CancellationToken.None);

            await new ReplaceStagesHandler(store).Handle(
                new ReplaceStagesRequest(
                    projectRoot,
                    [
                        new StageDefinition { Id = "to-do", Title = "To Do", Index = 10 },
                        new StageDefinition { Id = "done", Title = "Done", Index = 20 }
                    ]),
                CancellationToken.None);

            var state = await store.LoadStateAsync(projectRoot);
            Assert.DoesNotContain(state.Stages, stage => stage.Id == "doing");
            Assert.DoesNotContain(state.Cards, card => card.Id == "00010");
            Assert.True(state.Cards.Single(card => card.Id == "00001").Parent?.IsStage("to-do"));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task DeleteBucket_delete_removes_children()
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
                        Title = "A",
                        Parent = CardParent.ForBucket("00010"),
                        Index = 10
                    }
                ],
                NextCardNumber = 11
            });

            var result = await new DeleteBucketHandler(store).Handle(
                new DeleteBucketRequest(projectRoot, "00010", BucketChildDisposition.Delete),
                CancellationToken.None);

            Assert.True(result.Deleted);
            var state = await store.LoadStateAsync(projectRoot);
            Assert.Empty(state.Cards);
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
