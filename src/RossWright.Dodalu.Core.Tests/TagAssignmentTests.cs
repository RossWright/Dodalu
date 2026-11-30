using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class TagAssignmentTests
{
    [Fact]
    public void ResolveAndEnsure_matches_id_or_title_and_creates_missing_titles()
    {
        var state = DodaluState.CreateDefault();
        state.Tags =
        [
            new TagDefinition { Id = "bug", Title = "Bug", Color = "#e57373" }
        ];

        var resolved = TagAssignment.ResolveAndEnsure(state, ["bug", "Feature", "Bug"]);

        Assert.Equal(["bug", "feature"], resolved);
        Assert.Equal(2, state.Tags.Count);
        Assert.Equal("Feature", state.Tags.Single(tag => tag.Id == "feature").Title);
        Assert.Equal(TagColorPalette.Swatches[0], state.Tags.Single(tag => tag.Id == "feature").Color);
    }

    [Fact]
    public void ResolveExisting_does_not_create_tags()
    {
        var state = DodaluState.CreateDefault();
        state.Tags =
        [
            new TagDefinition { Id = "bug", Title = "Bug", Color = "#e57373" }
        ];

        var resolved = TagAssignment.ResolveExisting(state, ["Bug", "missing"]);

        Assert.Equal(["bug"], resolved);
        Assert.Single(state.Tags);
    }

    [Fact]
    public void ApplyToCard_tags_replaces_add_and_remove_adjust()
    {
        var state = DodaluState.CreateDefault();
        state.Tags =
        [
            new TagDefinition { Id = "bug", Title = "Bug", Color = "#e57373" },
            new TagDefinition { Id = "docs", Title = "Docs", Color = "#64b5f6" }
        ];
        var card = new CardRecord { Id = "c1", Title = "Card", Tags = ["bug"] };

        TagAssignment.ApplyToCard(state, card, tags: null, addTags: ["docs"], removeTags: ["Bug"]);
        Assert.Equal(["docs"], card.Tags);

        TagAssignment.ApplyToCard(state, card, tags: ["bug", "New"], addTags: null, removeTags: null);
        Assert.Equal(["bug", "new"], card.Tags);
        Assert.Contains(state.Tags, tag => tag.Id == "new");
    }
}
