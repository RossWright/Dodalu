using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class BoardTemplateStoreTests
{
    [Fact]
    public async Task Save_and_apply_strips_specs_and_attachments()
    {
        var root = CreateTempDir();
        try
        {
            var store = new BoardTemplateStore(root);
            var state = DodaluState.CreateDefault();
            state.ProjectId = "src";
            state.DisplayName = "Source board";
            state.Cards =
            [
                new CardRecord
                {
                    Id = "00001",
                    Title = "Starter",
                    Summary = "Hello",
                    Parent = CardParent.ForStage("to-do"),
                    Index = 10,
                    Tags = ["tag-a"],
                    BackingDoc = "docs/dodalu/cards/00001.md",
                    Attachments =
                    [
                        new CardAttachment { Path = "docs/file.pdf", AddedUtc = DateTimeOffset.UtcNow }
                    ]
                }
            ];
            state.Tags = [new TagDefinition { Id = "tag-a", Title = "Alpha", Color = "#aabbcc" }];
            state.Features.UseEffort = true;
            state.Features.HideEmptyEffortBubbles = true;
            state.Features.ShowSpentEffort = true;
            state.Appearance.BackgroundColor = "#112233";

            var (_, look) = DodaluBoardComposition.Split(state);
            look.Appearance.BackgroundColor = "#112233";

            var saved = await store.SaveFromBoardAsync(
                state,
                look,
                new BoardTemplateSaveOptions
                {
                    Name = "My Template",
                    IncludeStructure = true,
                    IncludeStarterCards = true,
                    IncludeLook = true
                });

            Assert.True(saved.HasStructure);
            Assert.True(saved.HasLook);
            Assert.True(saved.HasStarterCards);

            var loaded = await store.LoadAsync(saved.Id);
            Assert.NotNull(loaded.Content);
            Assert.Single(loaded.Content!.Cards);
            var card = loaded.Content.Cards[0];
            Assert.Equal("Starter", card.Title);
            Assert.Equal("Hello", card.Summary);
            Assert.Null(card.BackingDoc);
            Assert.True(card.Attachments is null || card.Attachments.Count == 0);

            Assert.NotNull(loaded.Look);
            var built = store.BuildBoardFromTemplates("Fresh", loaded.Content, loaded.Look);
            Assert.Equal("Fresh", built.DisplayName);
            Assert.NotEqual(state.ProjectId, built.ProjectId);
            Assert.Single(built.Cards);
            Assert.Null(built.Cards[0].BackingDoc);
            Assert.True(built.Cards[0].Attachments is null || built.Cards[0].Attachments.Count == 0);
            Assert.Equal("#112233", built.Appearance.BackgroundColor);
            Assert.True(built.Features.UseEffort);
            Assert.True(built.Features.HidesEmptyEffortBubbles);
            Assert.True(built.Features.ShowsSpentEffort);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Builtin_default_and_look_themes_are_seeded()
    {
        var root = CreateTempDir();
        try
        {
            var store = new BoardTemplateStore(root);
            var listed = await store.ListAsync();
            Assert.Contains(listed, t => t.Id == "builtin-default" && t.HasStructure && t.HasLook && t.IsBuiltIn);
            Assert.Contains(listed, t => t.Id == "builtin-todo" && t.HasStructure && !t.HasLook && t.IsBuiltIn);
            Assert.Contains(listed, t => t.Id == "builtin-goals" && t.HasStructure && t.HasStarterCards && t.IsBuiltIn);
            Assert.Contains(listed, t => t.Id == "builtin-autumn" && t.HasLook && !t.HasStructure && t.IsBuiltIn);
            Assert.Contains(listed, t => t.Id == "builtin-summer" && t.HasLook && t.IsBuiltIn);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Delete_rejects_built_in_templates()
    {
        var root = CreateTempDir();
        try
        {
            var store = new BoardTemplateStore(root);
            await store.ListAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.DeleteAsync("builtin-default"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "dodalu-tpl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }
}

public sealed class DodaluBoardCompositionTests
{
    [Fact]
    public void Compose_migrates_legacy_effort_display_flags_from_content()
    {
        var content = DodaluContent.CreateDefault("p1");
        content.HideEmptyEffortBubbles = true;
        content.ShowRemainingEffort = false;
        content.ShowSpentEffort = true;
        content.UseEffort = true;

        var look = DodaluLook.CreateDefault("p1");
        look.Features.HideEmptyEffortBubbles = null;
        look.Features.ShowRemainingEffort = null;
        look.Features.ShowSpentEffort = null;

        var state = DodaluBoardComposition.Compose(content, look);
        Assert.True(state.Features.HidesEmptyEffortBubbles);
        Assert.False(state.Features.ShowRemainingEffort == true);
        Assert.True(state.Features.ShowSpentEffort == true);

        var (splitContent, splitLook) = DodaluBoardComposition.Split(state);
        Assert.Null(splitContent.HideEmptyEffortBubbles);
        Assert.Null(splitContent.ShowRemainingEffort);
        Assert.Null(splitContent.ShowSpentEffort);
        Assert.True(splitLook.Features.HideEmptyEffortBubbles == true);
        Assert.False(splitLook.Features.ShowRemainingEffort == true);
        Assert.True(splitLook.Features.ShowSpentEffort == true);
    }

    [Fact]
    public void Compose_prefers_look_effort_flags_over_legacy_content()
    {
        var content = DodaluContent.CreateDefault("p1");
        content.HideEmptyEffortBubbles = true;
        content.ShowSpentEffort = true;

        var look = DodaluLook.CreateDefault("p1");
        look.Features.HideEmptyEffortBubbles = false;
        look.Features.ShowSpentEffort = false;

        var state = DodaluBoardComposition.Compose(content, look);
        Assert.False(state.Features.HidesEmptyEffortBubbles);
        Assert.False(state.Features.ShowSpentEffort == true);
    }

    [Fact]
    public void Compose_and_split_preserve_tag_show_on_cards()
    {
        var content = DodaluContent.CreateDefault("p1");
        content.Tags =
        [
            new ContentTag { Id = "bug", Title = "Bug" },
            new ContentTag { Id = "docs", Title = "Docs" }
        ];

        var look = DodaluLook.CreateDefault("p1");
        look.Tags =
        [
            new TagLook { Id = "bug", Color = "#e57373", ShowOnCards = false },
            new TagLook { Id = "docs", Color = "#64b5f6" }
        ];

        var state = DodaluBoardComposition.Compose(content, look);
        Assert.False(state.Tags.Single(tag => tag.Id == "bug").ShowsOnCards);
        Assert.True(state.Tags.Single(tag => tag.Id == "docs").ShowsOnCards);

        var (_, splitLook) = DodaluBoardComposition.Split(state);
        Assert.Equal(false, splitLook.Tags.Single(tag => tag.Id == "bug").ShowOnCards);
        Assert.Null(splitLook.Tags.Single(tag => tag.Id == "docs").ShowOnCards);
    }
}
