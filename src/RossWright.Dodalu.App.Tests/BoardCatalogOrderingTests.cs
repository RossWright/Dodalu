using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class BoardCatalogOrderingTests
{
    [Fact]
    public void Apply_preserves_catalog_order_when_as_arranged()
    {
        var tiles = new[]
        {
            Tile("b", "Bravo"),
            Tile("a", "Alpha")
        };

        var ordered = BoardCatalogOrdering.Apply(
            tiles,
            new AppSettings { BoardAutoSort = false, BoardSortBy = "asArranged" });

        Assert.Equal(["b", "a"], ordered.Select(tile => tile.Path).ToArray());
    }

    [Fact]
    public void Apply_sorts_by_name_ascending()
    {
        var tiles = new[]
        {
            Tile("b", "Bravo"),
            Tile("a", "Alpha"),
            Tile("c", "Charlie")
        };

        var ordered = BoardCatalogOrdering.Apply(
            tiles,
            new AppSettings
            {
                BoardAutoSort = true,
                BoardSortBy = "name",
                BoardSortDescending = false
            });

        Assert.Equal(["a", "b", "c"], ordered.Select(tile => tile.Path).ToArray());
    }

    [Fact]
    public void Apply_sorts_by_last_access_descending()
    {
        var now = DateTimeOffset.UtcNow;
        var tiles = new[]
        {
            Tile("old", "Old", lastAccess: now.AddDays(-2)),
            Tile("new", "New", lastAccess: now),
            Tile("mid", "Mid", lastAccess: now.AddHours(-1))
        };

        var ordered = BoardCatalogOrdering.Apply(
            tiles,
            new AppSettings
            {
                BoardAutoSort = true,
                BoardSortBy = "lastAccess",
                BoardSortDescending = true
            });

        Assert.Equal(["new", "mid", "old"], ordered.Select(tile => tile.Path).ToArray());
    }

    [Fact]
    public void FromSettings_maps_auto_sort_off_to_as_arranged()
    {
        Assert.Equal(
            BoardSortBy.AsArranged,
            BoardSortModes.FromSettings(autoSort: false, sortBy: "name"));
        Assert.Equal(
            BoardSortBy.Name,
            BoardSortModes.FromSettings(autoSort: true, sortBy: "name"));
    }

    private static BoardTileModel Tile(
        string path,
        string title,
        DateTimeOffset? lastAccess = null,
        DateTimeOffset? updated = null,
        DateTimeOffset? created = null) =>
        new()
        {
            Path = path,
            Title = title,
            LastAccessUtc = lastAccess,
            LastActivityUtc = updated,
            CreatedUtc = created
        };
}
