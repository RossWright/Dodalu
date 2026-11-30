namespace RossWright.Dodalu.App.Models;

/// <summary>How the Boards page orders known boards.</summary>
public enum BoardSortBy
{
    /// <summary>Manual catalog order (auto-sort off). Choosing this locks the
    /// current on-screen arrangement; drag also switches here from a sort mode.</summary>
    AsArranged,
    LastAccess,
    LastUpdate,
    Created,
    Name
}

public static class BoardSortModes
{
    public static readonly BoardSortBy[] All =
    [
        BoardSortBy.AsArranged,
        BoardSortBy.LastAccess,
        BoardSortBy.LastUpdate,
        BoardSortBy.Created,
        BoardSortBy.Name
    ];

    public static BoardSortBy Normalize(BoardSortBy value) =>
        Enum.IsDefined(value) ? value : BoardSortBy.AsArranged;

    public static bool IsAutoSort(BoardSortBy value) =>
        Normalize(value) != BoardSortBy.AsArranged;

    public static BoardSortBy Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || string.Equals(value, "asArranged", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "as-arranged", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "arranged", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "manual", StringComparison.OrdinalIgnoreCase))
        {
            return BoardSortBy.AsArranged;
        }

        if (string.Equals(value, "lastaccess", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "last-access", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "access", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "mru", StringComparison.OrdinalIgnoreCase))
        {
            return BoardSortBy.LastAccess;
        }

        if (string.Equals(value, "lastupdate", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "last-update", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "updated", StringComparison.OrdinalIgnoreCase))
        {
            return BoardSortBy.LastUpdate;
        }

        if (string.Equals(value, "created", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "create", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "creation", StringComparison.OrdinalIgnoreCase))
        {
            return BoardSortBy.Created;
        }

        if (string.Equals(value, "name", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "title", StringComparison.OrdinalIgnoreCase))
        {
            return BoardSortBy.Name;
        }

        return BoardSortBy.AsArranged;
    }

    /// <summary>
    /// Resolve the effective sort key from persisted settings
    /// (<c>boardAutoSort: false</c> maps to As Arranged).
    /// </summary>
    public static BoardSortBy FromSettings(bool autoSort, string? sortBy)
    {
        if (!autoSort)
        {
            return BoardSortBy.AsArranged;
        }

        var parsed = Parse(sortBy);
        return parsed == BoardSortBy.AsArranged ? BoardSortBy.Name : parsed;
    }

    public static string ToStorage(BoardSortBy value) => Normalize(value) switch
    {
        BoardSortBy.LastAccess => "lastAccess",
        BoardSortBy.LastUpdate => "lastUpdate",
        BoardSortBy.Created => "created",
        BoardSortBy.Name => "name",
        _ => "asArranged"
    };

    public static string DisplayName(BoardSortBy value) => Normalize(value) switch
    {
        BoardSortBy.LastAccess => "By Last Access",
        BoardSortBy.LastUpdate => "By Last Update",
        BoardSortBy.Created => "By Creation",
        BoardSortBy.Name => "By Name",
        _ => "As Arranged"
    };
}
