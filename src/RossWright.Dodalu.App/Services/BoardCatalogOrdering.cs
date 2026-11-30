using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Services;

/// <summary>Applies Boards-page sort prefs to tile models.</summary>
public static class BoardCatalogOrdering
{
    public static IReadOnlyList<BoardTileModel> Apply(
        IReadOnlyList<BoardTileModel> tiles,
        AppSettings settings)
    {
        var sortBy = BoardSortModes.FromSettings(settings.BoardAutoSort, settings.BoardSortBy);
        if (sortBy == BoardSortBy.AsArranged || tiles.Count <= 1)
        {
            return tiles;
        }

        var descending = settings.BoardSortDescending;
        IEnumerable<BoardTileModel> ordered = sortBy switch
        {
            BoardSortBy.LastUpdate => OrderBy(tiles, tile => tile.LastActivityUtc ?? DateTimeOffset.MinValue, descending),
            BoardSortBy.Created => OrderBy(tiles, tile => tile.CreatedUtc ?? DateTimeOffset.MinValue, descending),
            BoardSortBy.LastAccess => OrderBy(tiles, tile => tile.LastAccessUtc ?? DateTimeOffset.MinValue, descending),
            _ => OrderBy(tiles, tile => tile.Title, descending, StringComparer.OrdinalIgnoreCase)
        };

        return ordered.ToList();
    }

    private static IEnumerable<BoardTileModel> OrderBy<TKey>(
        IEnumerable<BoardTileModel> tiles,
        Func<BoardTileModel, TKey> keySelector,
        bool descending,
        IComparer<TKey>? comparer = null)
    {
        return descending
            ? tiles.OrderByDescending(keySelector, comparer)
            : tiles.OrderBy(keySelector, comparer);
    }
}
