using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class DodaluBoardRulesTests
{
    [Fact]
    public void CreateDefault_uses_manual_kanban_stage_order()
    {
        var state = DodaluState.CreateDefault();

        Assert.Equal(DodaluState.CurrentSchemaVersion, state.SchemaVersion);
        Assert.Equal(
            ["to-do", "doing", "done"],
            state.Stages.OrderBy(stage => stage.Index).Select(stage => stage.Id).ToArray());
        Assert.All(state.Stages, stage => Assert.False(string.IsNullOrWhiteSpace(stage.BackgroundColor)));
        Assert.False(string.IsNullOrWhiteSpace(state.Appearance.BackgroundColor));
        Assert.Equal(BoardAppearance.DefaultWallpaperFile, state.Appearance.WallpaperFile);
        Assert.Equal(WallpaperModes.Tile, state.Appearance.WallpaperMode);
        Assert.Equal(BoardAppearance.DefaultColumnOpacity, state.Appearance.ColumnOpacity);
        Assert.Equal(BoardAppearance.DefaultSelectionColor, state.Appearance.SelectionColor);
        Assert.False(state.Appearance.ChangeSelectedCardColors);
        Assert.Equal("", state.Appearance.BucketColor);
    }

    [Fact]
    public void Normalize_restores_comment_stages_and_card_collections()
    {
        var state = new DodaluState
        {
            Comment = new StateComment(),
            Stages = [],
            Cards =
            [
                new CardRecord
                {
                    Id = "card",
                    Title = "Card"
                }
            ]
        };

        var normalized = DodaluBoardRules.Normalize(state);

        Assert.NotEmpty(normalized.Comment.CardRecordFields);
        Assert.Equal("to-do", normalized.Stages.OrderBy(stage => stage.Index).First().Id);
        Assert.NotNull(normalized.Cards[0].Tags);
        Assert.DoesNotContain("handoffs", normalized.Comment.CardRecordFields.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("branch", normalized.Comment.CardRecordFields.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("durableDocs", normalized.Comment.CardRecordFields.Keys, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validate_reports_duplicate_missing_and_unknown_stage_cards()
    {
        var state = DodaluState.CreateDefault();
        state.Cards.Add(new CardRecord { Id = "duplicate", Title = "First", Stage = "to-do" });
        state.Cards.Add(new CardRecord { Id = "duplicate", Title = "Second", Stage = "to-do" });
        state.Cards.Add(new CardRecord { Id = "missing-title", Stage = "to-do" });
        state.Cards.Add(new CardRecord { Id = "unknown-stage", Title = "Unknown", Stage = "bogus" });

        var findings = DodaluBoardRules.Validate(state);

        Assert.Contains("Duplicate card id 'duplicate'.", findings);
        Assert.Contains("Card 'missing-title' is missing title.", findings);
        Assert.Contains("Card 'unknown-stage' has unknown stage 'bogus'.", findings);
    }

    [Fact]
    public void NextOrder_returns_ten_after_current_stage_max()
    {
        var state = DodaluState.CreateDefault();
        state.Cards.Add(new CardRecord { Id = "first", Title = "First", Stage = "doing", Index = 20 });
        state.Cards.Add(new CardRecord { Id = "second", Title = "Second", Stage = "doing", Index = 40 });

        Assert.Equal(50, DodaluBoardRules.NextOrder(state, "doing"));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(0, 1)]
    [InlineData(4, 1)]
    [InlineData(-2, 1)]
    public void NormalizeStageWidth_clamps_to_supported_card_stack_counts(int input, int expected)
    {
        Assert.Equal(expected, DodaluBoardRules.NormalizeStageWidth(input));
    }

    [Fact]
    public void Normalize_defaults_missing_stage_width_to_one()
    {
        var state = DodaluState.CreateDefault();
        state.Stages[0].Width = 0;

        var normalized = DodaluBoardRules.Normalize(state);

        Assert.Equal(1, normalized.Stages[0].Width);
    }

    [Fact]
    public void Normalize_keeps_known_card_tags_and_drops_unknown()
    {
        var state = DodaluState.CreateDefault();
        state.Tags =
        [
            new TagDefinition { Id = "bug", Title = "Bug", Color = "#e57373" },
            new TagDefinition { Id = "docs", Title = "Docs", Color = "#64b5f6" }
        ];
        state.Cards.Add(new CardRecord
        {
            Id = "card-1",
            Title = "Tagged",
            Stage = "to-do",
            Tags = ["bug", "missing", "docs", "bug"]
        });

        var normalized = DodaluBoardRules.Normalize(state);

        Assert.Equal(["bug", "docs"], normalized.Cards[0].Tags);
        Assert.Contains("tags", normalized.Comment.CardRecordFields.Keys);
    }

    [Fact]
    public void PickUniqueTagColor_prefers_unused_swatch()
    {
        var used = TagColorPalette.Swatches.Take(3).ToArray();
        var picked = DodaluBoardRules.PickUniqueTagColor(used);
        Assert.Equal(TagColorPalette.Swatches[3], picked);
        Assert.DoesNotContain(picked, used, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void MoveCardsBefore_inserts_block_in_selection_order()
    {
        var state = DodaluState.CreateDefault();
        state.Cards =
        [
            new CardRecord { Id = "a", Title = "A", Stage = "to-do", Index = 10 },
            new CardRecord { Id = "b", Title = "B", Stage = "to-do", Index = 20 },
            new CardRecord { Id = "c", Title = "C", Stage = "to-do", Index = 30 },
            new CardRecord { Id = "d", Title = "D", Stage = "doing", Index = 10 }
        ];

        Assert.True(DodaluBoardRules.MoveCardsBefore(state, ["c", "a"], "doing", beforeCardId: "d"));

        Assert.Equal(
            ["c", "a", "d"],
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

    [Fact]
    public void MoveCardsBefore_reorders_within_stage_using_selection_order()
    {
        var state = DodaluState.CreateDefault();
        state.Cards =
        [
            new CardRecord { Id = "a", Title = "A", Stage = "to-do", Index = 10 },
            new CardRecord { Id = "b", Title = "B", Stage = "to-do", Index = 20 },
            new CardRecord { Id = "c", Title = "C", Stage = "to-do", Index = 30 },
            new CardRecord { Id = "d", Title = "D", Stage = "to-do", Index = 40 }
        ];

        Assert.True(DodaluBoardRules.MoveCardsBefore(state, ["d", "b"], "to-do", beforeCardId: "a"));

        Assert.Equal(
            ["d", "b", "a", "c"],
            state.Cards
                .Where(card => card.StageId == "to-do")
                .OrderBy(card => card.Index)
                .Select(card => card.Id)
                .ToArray());
    }

    [Fact]
    public void Normalize_defaults_split_tag_flags_when_omitted()
    {
        var state = DodaluState.CreateDefault();
        state.Features = new BoardFeatures
        {
            ShowTagsOnCards = null,
            ShowTagFilters = null
        };

        var normalized = DodaluBoardRules.Normalize(state);

        Assert.True(normalized.Features.ShowsTagsOnCards);
        Assert.True(normalized.Features.ShowsStageTagFilters);
        Assert.True(normalized.Features.ShowsBoardTagFilter);
        Assert.True(normalized.Features.UsesNumbers);
        Assert.True(normalized.Features.UsesSpecs);
    }

    [Fact]
    public void Normalize_seeds_board_tag_filter_from_legacy_combined_flag()
    {
        var state = DodaluState.CreateDefault();
        state.Features = new BoardFeatures
        {
            ShowTagFilters = false,
            ShowBoardTagFilter = null
        };

        var normalized = DodaluBoardRules.Normalize(state);

        Assert.False(normalized.Features.ShowsStageTagFilters);
        Assert.False(normalized.Features.ShowsBoardTagFilter);
    }

    [Fact]
    public void Normalize_defaults_spec_directory_and_summary_display_length()
    {
        var state = DodaluState.CreateDefault();
        state.SpecDocumentsDirectory = "";
        state.SummaryDisplayLength = 0;

        var normalized = DodaluBoardRules.Normalize(state);

        Assert.Equal(DodaluState.DefaultSpecDocumentsDirectory, normalized.SpecDocumentsDirectory);
        Assert.Equal(DodaluState.DefaultSummaryDisplayLength, normalized.SummaryDisplayLength);
    }

    [Fact]
    public void Normalize_keeps_empty_optional_appearance_colors()
    {
        var state = DodaluState.CreateDefault();
        state.Appearance.BackgroundColor = "";
        state.Appearance.SelectionColor = "";
        state.Appearance.BucketColor = "";

        var normalized = DodaluBoardRules.Normalize(state);

        Assert.Equal("", normalized.Appearance.BackgroundColor);
        Assert.Equal("", normalized.Appearance.SelectionColor);
        Assert.Equal("", normalized.Appearance.BucketColor);
        Assert.Equal("", normalized.Appearance.CardBackgroundColor);
        Assert.Equal("", normalized.Appearance.CardForegroundColor);
        Assert.Equal("", normalized.Appearance.SelectionForegroundColor);
        Assert.Equal("", normalized.Appearance.BucketForegroundColor);
        Assert.Equal("", normalized.Appearance.BucketCardColor);
        Assert.Equal("", normalized.Appearance.BucketCardForegroundColor);
        Assert.False(normalized.Appearance.ChangeSelectedCardColors);

        state.Appearance.SelectionColor = "#112233";
        state.Appearance.BucketColor = "#445566";
        state.Appearance.BucketCardColor = "#778899";
        state.Appearance.CardBackgroundColor = "#223344";
        state.Appearance.CardForegroundColor = "#334455";
        state.Appearance.SelectionForegroundColor = "#556677";
        state.Appearance.BucketForegroundColor = "#667788";
        state.Appearance.BucketCardForegroundColor = "#99aabb";
        normalized = DodaluBoardRules.Normalize(state);
        Assert.Equal("#112233", normalized.Appearance.SelectionColor);
        Assert.Equal("#445566", normalized.Appearance.BucketColor);
        Assert.Equal("#223344", normalized.Appearance.CardBackgroundColor);
        Assert.Equal("#334455", normalized.Appearance.CardForegroundColor);
        Assert.Equal("#556677", normalized.Appearance.SelectionForegroundColor);
        Assert.Equal("#667788", normalized.Appearance.BucketForegroundColor);
        Assert.Equal("#778899", normalized.Appearance.BucketCardColor);
        Assert.Equal("#99aabb", normalized.Appearance.BucketCardForegroundColor);

        state.Appearance.ChangeSelectedCardColors = true;
        normalized = DodaluBoardRules.Normalize(state);
        Assert.True(normalized.Appearance.ChangeSelectedCardColors);
    }

    [Fact]
    public void KebabFileName_slugs_title()
    {
        Assert.Equal("my-card-title", DodaluBoardRules.KebabFileName("My Card Title"));
        Assert.Equal("card", DodaluBoardRules.KebabFileName("   "));
    }

    [Fact]
    public void Normalize_migrates_legacy_stage_to_typed_parent()
    {
        var state = new DodaluState
        {
            Stages = DodaluState.CreateDefault().Stages,
            Cards =
            [
                new CardRecord { Id = "00001", Title = "Legacy", Stage = "doing", Index = 10 }
            ]
        };

        var normalized = DodaluBoardRules.Normalize(state);
        var card = normalized.Cards.Single();

        Assert.Equal(CardKinds.Card, card.Kind);
        Assert.True(card.Parent?.IsStage("doing"));
        Assert.Null(card.Stage);
        Assert.Equal("doing", card.StageId);
    }

    [Fact]
    public void Normalize_restores_bucket_kind_when_cards_still_parent_to_it()
    {
        var state = DodaluState.CreateDefault();
        state.Cards.Add(new CardRecord
        {
            Id = "00001",
            Title = "Was a bucket",
            Kind = CardKinds.Card,
            Parent = CardParent.ForStage("doing"),
            Index = 10
        });
        state.Cards.Add(new CardRecord
        {
            Id = "00002",
            Title = "Child",
            Kind = CardKinds.Card,
            Parent = CardParent.ForBucket("00001"),
            Index = 10
        });

        var normalized = DodaluBoardRules.Normalize(state);
        var bucket = normalized.Cards.Single(card => card.Id == "00001");
        var child = normalized.Cards.Single(card => card.Id == "00002");

        Assert.Equal(CardKinds.Bucket, bucket.Kind);
        Assert.True(child.Parent?.IsBucket("00001"));
    }

    [Fact]
    public void Normalize_flattens_bucket_inside_bucket_to_host_stage()
    {
        var state = DodaluState.CreateDefault();
        state.Cards.Add(new CardRecord
        {
            Id = "00001",
            Title = "Outer",
            Kind = CardKinds.Bucket,
            Parent = CardParent.ForStage("doing"),
            Index = 10
        });
        state.Cards.Add(new CardRecord
        {
            Id = "00002",
            Title = "Inner",
            Kind = CardKinds.Bucket,
            Parent = CardParent.ForBucket("00001"),
            Index = 10
        });

        var normalized = DodaluBoardRules.Normalize(state);
        var inner = normalized.Cards.Single(card => card.Id == "00002");

        Assert.True(inner.Parent?.IsStage("doing"));
        Assert.Empty(DodaluBoardRules.Validate(normalized));
    }

    [Fact]
    public void PutCardsInBucket_reparents_selected_cards_and_inserts_bucket()
    {
        var state = DodaluState.CreateDefault();
        state.Cards =
        [
            new CardRecord { Id = "00001", Title = "A", Stage = "to-do", Index = 10 },
            new CardRecord { Id = "00002", Title = "B", Stage = "to-do", Index = 20 },
            new CardRecord { Id = "00003", Title = "C", Stage = "doing", Index = 10 }
        ];
        state.NextCardNumber = 4;

        var bucket = DodaluBoardRules.PutCardsInBucket(state, ["00001", "00003"], "Group", tags: null);

        Assert.Equal(CardKinds.Bucket, bucket.Kind);
        Assert.True(bucket.Parent?.IsStage("to-do"));
        Assert.Equal(bucket.Id, state.Cards.Single(card => card.Id == "00001").Parent?.Id);
        Assert.Equal(bucket.Id, state.Cards.Single(card => card.Id == "00003").Parent?.Id);
        Assert.True(state.Cards.Single(card => card.Id == "00002").Parent?.IsStage("to-do"));
        Assert.Empty(DodaluBoardRules.Validate(state));
    }

    [Fact]
    public void PutCardsInBucket_refuses_selected_buckets()
    {
        var state = DodaluState.CreateDefault();
        state.Cards =
        [
            new CardRecord
            {
                Id = "00001",
                Title = "Bucket",
                Kind = CardKinds.Bucket,
                Parent = CardParent.ForStage("to-do"),
                Index = 10
            }
        ];

        Assert.Throws<InvalidOperationException>(() =>
            DodaluBoardRules.PutCardsInBucket(state, ["00001"], "Nope", tags: null));
    }

    [Fact]
    public void DeleteBucket_empty_removes_bucket()
    {
        var state = DodaluState.CreateDefault();
        state.Cards =
        [
            new CardRecord
            {
                Id = "00001",
                Title = "Empty",
                Kind = CardKinds.Bucket,
                Parent = CardParent.ForStage("to-do"),
                Index = 10
            }
        ];

        DodaluBoardRules.DeleteBucket(state, "00001", BucketChildDisposition.Delete, targetStageId: null);

        Assert.DoesNotContain(state.Cards, card => card.Id == "00001");
        Assert.Empty(DodaluBoardRules.Validate(state));
    }

    [Fact]
    public void DeleteBucket_move_reparents_children_and_removes_bucket()
    {
        var state = CreateBucketWithChildren();

        DodaluBoardRules.DeleteBucket(state, "00010", BucketChildDisposition.MoveToStage, "doing");

        Assert.DoesNotContain(state.Cards, card => card.Id == "00010");
        Assert.True(state.Cards.Single(card => card.Id == "00001").Parent?.IsStage("doing"));
        Assert.True(state.Cards.Single(card => card.Id == "00002").Parent?.IsStage("doing"));
        Assert.False(state.Cards.Single(card => card.Id == "00001").IsArchived);
        Assert.Empty(DodaluBoardRules.Validate(state));
    }

    [Fact]
    public void DeleteBucket_archive_archives_children_at_bucket_stage()
    {
        var state = CreateBucketWithChildren();

        DodaluBoardRules.DeleteBucket(state, "00010", BucketChildDisposition.Archive, targetStageId: null);

        Assert.DoesNotContain(state.Cards, card => card.Id == "00010");
        var child = state.Cards.Single(card => card.Id == "00001");
        Assert.True(child.IsArchived);
        Assert.True(child.Parent?.IsStage("to-do"));
        Assert.Empty(DodaluBoardRules.Validate(state));
    }

    [Fact]
    public void DeleteBucket_delete_removes_bucket_and_children()
    {
        var state = CreateBucketWithChildren();

        DodaluBoardRules.DeleteBucket(state, "00010", BucketChildDisposition.Delete, targetStageId: null);

        Assert.Empty(state.Cards);
        Assert.Empty(DodaluBoardRules.Validate(state));
    }

    private static DodaluState CreateBucketWithChildren()
    {
        var state = DodaluState.CreateDefault();
        state.Cards =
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
            },
            new CardRecord
            {
                Id = "00002",
                Title = "B",
                Parent = CardParent.ForBucket("00010"),
                Index = 20
            }
        ];
        state.NextCardNumber = 11;
        return state;
    }
}
