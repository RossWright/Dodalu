using RossWright.Dodalu.App.Views;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class DashboardViewHelpersTests
{
    [Fact]
    public void TopLevelLiveCardIds_skips_archived_and_bucket_children()
    {
        var ids = DashboardView.TopLevelLiveCardIds(
            [
                new CardRecord
                {
                    Id = "in-bucket",
                    Title = "Hidden",
                    Index = 5,
                    Parent = CardParent.ForBucket("bucket")
                },
                new CardRecord
                {
                    Id = "archived",
                    Title = "Gone",
                    Index = 1,
                    IsArchived = true,
                    Parent = CardParent.ForStage("doing")
                },
                new CardRecord
                {
                    Id = "later",
                    Title = "Later",
                    Index = 30,
                    Parent = CardParent.ForStage("doing")
                },
                new CardRecord
                {
                    Id = "bucket",
                    Title = "Bucket",
                    Kind = CardKinds.Bucket,
                    Index = 20,
                    Parent = CardParent.ForStage("doing")
                },
                new CardRecord
                {
                    Id = "first",
                    Title = "First",
                    Index = 10,
                    Parent = CardParent.ForStage("doing")
                },
                new CardRecord
                {
                    Id = "other-stage",
                    Title = "Elsewhere",
                    Index = 10,
                    Parent = CardParent.ForStage("to-do")
                }
            ],
            "doing");

        Assert.Equal(["first", "bucket", "later"], ids);
    }

    [Fact]
    public void SortStageCards_orders_by_order_then_title()
    {
        var sorted = DashboardView.SortStageCards(
        [
            new CardRecord { Id = "b", Title = "Bravo", Index = 20 },
            new CardRecord { Id = "a2", Title = "Alpha Z", Index = 10 },
            new CardRecord { Id = "a1", Title = "Alpha A", Index = 10 }
        ]);

        Assert.Equal(["Alpha A", "Alpha Z", "Bravo"], sorted.Select(card => card.Title).ToArray());
    }

    [Fact]
    public void SortArchivedCards_orders_newest_archive_first()
    {
        var older = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var newer = new DateTimeOffset(2026, 8, 1, 12, 0, 0, TimeSpan.Zero);
        var sorted = DashboardView.SortArchivedCards(
        [
            new CardRecord { Id = "1", Title = "Old", Index = 30, IsArchived = true, ArchivedAtUtc = older },
            new CardRecord { Id = "2", Title = "Legacy", Index = 40, IsArchived = true, ArchivedAtUtc = null },
            new CardRecord { Id = "3", Title = "New", Index = 10, IsArchived = true, ArchivedAtUtc = newer },
            new CardRecord { Id = "4", Title = "Also New B", Index = 5, IsArchived = true, ArchivedAtUtc = newer },
            new CardRecord { Id = "5", Title = "Also New A", Index = 5, IsArchived = true, ArchivedAtUtc = newer }
        ]);

        Assert.Equal(
            ["New", "Also New A", "Also New B", "Old", "Legacy"],
            sorted.Select(card => card.Title).ToArray());
    }

    [Fact]
    public void AssignCardsToStacks_with_equal_heights_fills_across_then_down()
    {
        Assert.Equal([0, 1, 2, 0, 1], DashboardView.AssignCardsToStacks(cardCount: 5, widthUnits: 3));
        Assert.Equal([0, 1, 0, 1], DashboardView.AssignCardsToStacks(cardCount: 4, widthUnits: 2));
        Assert.Equal([0, 0, 0], DashboardView.AssignCardsToStacks(cardCount: 3, widthUnits: 1));
    }

    [Fact]
    public void AssignCardsToStacks_prefers_shorter_stack_for_uneven_heights()
    {
        // Tall, short, medium → left, right, right (keeps columns balanced).
        Assert.Equal(
            [0, 1, 1],
            DashboardView.AssignCardsToStacks([100, 40, 50], widthUnits: 2, stackSpacing: 10));

        // Many tall cards on the left would overflow under round-robin; shortest-column
        // keeps placing into the shorter right stack.
        var heights = new double[] { 80, 40, 80, 40, 80, 40, 80, 40 };
        var assignments = DashboardView.AssignCardsToStacks(heights, widthUnits: 2, stackSpacing: 0);
        var left = assignments.Where(stack => stack == 0).Count();
        var right = assignments.Where(stack => stack == 1).Count();
        Assert.True(right >= left);
    }

    [Fact]
    public void ResolveStageColumnPixelWidth_scales_with_card_stacks()
    {
        Assert.Equal(270, DashboardView.ResolveStageColumnPixelWidth(1));
        Assert.True(DashboardView.ResolveStageColumnPixelWidth(2) > DashboardView.ResolveStageColumnPixelWidth(1));
        Assert.True(DashboardView.ResolveStageColumnPixelWidth(3) > DashboardView.ResolveStageColumnPixelWidth(2));
    }

    [Fact]
    public void SnapStageWidthUnits_picks_nearest_card_stack_width()
    {
        var one = DashboardView.ResolveStageColumnPixelWidth(1);
        var two = DashboardView.ResolveStageColumnPixelWidth(2);
        var three = DashboardView.ResolveStageColumnPixelWidth(3);

        Assert.Equal(1, DashboardView.SnapStageWidthUnits(one));
        Assert.Equal(2, DashboardView.SnapStageWidthUnits(two));
        Assert.Equal(3, DashboardView.SnapStageWidthUnits(three));
        Assert.Equal(1, DashboardView.SnapStageWidthUnits((one + two) / 2 - 1));
        Assert.Equal(2, DashboardView.SnapStageWidthUnits((one + two) / 2 + 1));
        Assert.Equal(2, DashboardView.SnapStageWidthUnits((two + three) / 2 - 1));
        Assert.Equal(3, DashboardView.SnapStageWidthUnits((two + three) / 2 + 1));
        Assert.Equal(1, DashboardView.SnapStageWidthUnits(0));
        Assert.Equal(3, DashboardView.SnapStageWidthUnits(10_000));
    }

    [Fact]
    public void PreviewStageWidthUnits_stays_discrete_while_dragging()
    {
        var one = DashboardView.ResolveStageColumnPixelWidth(1);
        var two = DashboardView.ResolveStageColumnPixelWidth(2);
        var midpoint = (two - one) / 2;

        Assert.Equal(1, DashboardView.PreviewStageWidthUnits(1, midpoint - 1));
        Assert.Equal(2, DashboardView.PreviewStageWidthUnits(1, midpoint + 1));
        Assert.Equal(1, DashboardView.PreviewStageWidthUnits(2, -(midpoint + 1)));
        Assert.Equal(3, DashboardView.PreviewStageWidthUnits(1, 10_000));
        Assert.Equal(1, DashboardView.PreviewStageWidthUnits(3, -10_000));
    }

    [Fact]
    public void CollapsedColumnPixelWidth_is_narrower_than_a_single_card_column()
    {
        Assert.True(DashboardView.CollapsedColumnPixelWidth < DashboardView.ResolveStageColumnPixelWidth(1));
        Assert.Equal(50, DashboardView.CollapsedColumnPixelWidth);
    }

    [Fact]
    public void VisibleStageTitle_hides_empty_titles_outside_edit_mode()
    {
        Assert.Null(DashboardView.VisibleStageTitle(null, isBoardEditing: false));
        Assert.Null(DashboardView.VisibleStageTitle("   ", isBoardEditing: false));
        Assert.Equal("(Untitled)", DashboardView.VisibleStageTitle(null, isBoardEditing: true));
        Assert.Equal("(Untitled)", DashboardView.VisibleStageTitle("  ", isBoardEditing: true));
        Assert.Equal("Doing", DashboardView.VisibleStageTitle("  Doing  ", isBoardEditing: false));
        Assert.Equal("Doing", DashboardView.VisibleStageTitle("  Doing  ", isBoardEditing: true));
    }

    [Fact]
    public void DisplayCardTitle_falls_back_to_id_when_blank()
    {
        Assert.Equal("Visible", DashboardView.DisplayCardTitle(new CardRecord { Id = "x", Title = "Visible" }));
        Assert.Equal("card-id", DashboardView.DisplayCardTitle(new CardRecord { Id = "card-id", Title = "  " }));
    }

    [Fact]
    public void TruncateSummary_trims_and_enforces_max_length()
    {
        Assert.Null(DashboardView.TruncateSummary(null));
        Assert.Null(DashboardView.TruncateSummary("   "));
        Assert.Equal("Short note", DashboardView.TruncateSummary("  Short note  "));

        var longSummary = new string('x', DodaluState.DefaultSummaryDisplayLength + 25);
        var truncated = DashboardView.TruncateSummary(longSummary);
        Assert.NotNull(truncated);
        Assert.Equal(DodaluState.DefaultSummaryDisplayLength, truncated.Length);
    }

    [Fact]
    public void FormatCardReference_prefixes_card_id()
    {
        Assert.Equal("#00042", DashboardView.FormatCardReference("00042"));
        Assert.Equal("#00042", DashboardView.FormatCardReference("#00042"));
        Assert.Equal("#", DashboardView.FormatCardReference("  "));
    }

    [Fact]
    public void CardMatchesTagFilter_supports_selected_tags_and_untagged()
    {
        var tagged = new CardRecord { Id = "a", Title = "A", Tags = ["bug", "docs"] };
        var untagged = new CardRecord { Id = "b", Title = "B", Tags = [] };

        Assert.True(DashboardView.CardMatchesTagFilter(tagged, ["bug"], includeUntagged: false));
        Assert.False(DashboardView.CardMatchesTagFilter(tagged, ["feature"], includeUntagged: true));
        Assert.True(DashboardView.CardMatchesTagFilter(untagged, ["bug"], includeUntagged: true));
        Assert.False(DashboardView.CardMatchesTagFilter(untagged, ["bug"], includeUntagged: false));
    }

    [Fact]
    public void IsTagFilterNarrowed_detects_partial_selection()
    {
        var filter = new StageTagFilter { IncludeUntagged = true };
        filter.SelectedTagIds.Add("bug");

        Assert.True(DashboardView.IsTagFilterNarrowed(["bug", "docs"], hasUntaggedCards: true, filter));

        filter.SelectedTagIds.Add("docs");
        Assert.False(DashboardView.IsTagFilterNarrowed(["bug", "docs"], hasUntaggedCards: true, filter));

        filter.IncludeUntagged = false;
        Assert.True(DashboardView.IsTagFilterNarrowed(["bug", "docs"], hasUntaggedCards: true, filter));
        Assert.False(DashboardView.IsTagFilterNarrowed(["bug"], hasUntaggedCards: false, filter: null));
    }

    [Fact]
    public void IsTagFilterNarrowed_treats_select_none_as_show_all()
    {
        var filter = new StageTagFilter { IncludeUntagged = false };
        Assert.True(DashboardView.IsTagFilterCleared(filter));
        Assert.False(DashboardView.IsTagFilterNarrowed(["bug", "docs"], hasUntaggedCards: true, filter));
        Assert.True(DashboardView.CardMatchesTagFilter(
            new CardRecord { Id = "a", Title = "A", Tags = ["bug"] },
            selectedTagIds: [],
            includeUntagged: false));
    }

    [Fact]
    public void CollectColumnTags_returns_only_tags_used_on_cards()
    {
        var tags = DashboardView.CollectColumnTags(
            [
                new CardRecord { Id = "a", Title = "A", Tags = ["bug"] },
                new CardRecord { Id = "b", Title = "B", Tags = ["docs", "missing"] }
            ],
            [
                new TagDefinition { Id = "bug", Title = "Bug", Color = "#e57373" },
                new TagDefinition { Id = "docs", Title = "Docs", Color = "#64b5f6" },
                new TagDefinition { Id = "other", Title = "Other", Color = "#81c784" }
            ]);

        Assert.Equal(["bug", "docs"], tags.Select(tag => tag.Id).ToArray());
    }

    [Fact]
    public void ResolveEffectiveTagFilter_column_override_replaces_board_baseline()
    {
        var board = new StageTagFilter { IncludeUntagged = false };
        board.SelectedTagIds.Add("bug");

        var column = new StageTagFilter { IncludeUntagged = false };
        column.SelectedTagIds.Add("docs");

        var effective = DashboardView.ResolveEffectiveTagFilter(
            column,
            hasStageOverride: true,
            board,
            boardTagIds: ["bug", "docs"],
            boardHasUntaggedCards: true);

        Assert.Same(column, effective);
    }

    [Fact]
    public void ResolveEffectiveTagFilter_inherits_board_when_column_has_no_override()
    {
        var board = new StageTagFilter { IncludeUntagged = false };
        board.SelectedTagIds.Add("bug");

        var effective = DashboardView.ResolveEffectiveTagFilter(
            stageOverride: null,
            hasStageOverride: false,
            board,
            boardTagIds: ["bug", "docs"],
            boardHasUntaggedCards: true);

        Assert.Same(board, effective);
    }

    [Fact]
    public void ProjectBoardFilterOntoColumn_keeps_only_column_tags_from_board()
    {
        var board = new StageTagFilter { IncludeUntagged = true };
        board.SelectedTagIds.Add("bug");
        board.SelectedTagIds.Add("docs");

        var projected = DashboardView.ProjectBoardFilterOntoColumn(
            board,
            columnTagIds: ["docs", "other"],
            columnHasUntagged: false);

        Assert.False(projected.IncludeUntagged);
        Assert.Equal(["docs"], projected.SelectedTagIds.OrderBy(id => id).ToArray());
    }
}
