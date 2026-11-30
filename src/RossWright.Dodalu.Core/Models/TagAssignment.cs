namespace RossWright.Dodalu.Core.Models;

public static class TagAssignment
{
    /// <summary>
    /// Resolves tag refs (canonical id or display title). Missing titles create new
    /// project tags with an unused swatch color. Returns deduped canonical ids.
    /// </summary>
    public static List<string> ResolveAndEnsure(DodaluState state, IEnumerable<string?> refs)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.Tags ??= [];

        var resolved = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in refs)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var value = DodaluBoardRules.Truncate(raw.Trim(), DodaluState.MaxTagTitleLength);
            var existing = FindTag(state, value);
            if (existing is null)
            {
                existing = CreateTag(state, value);
            }

            if (!seen.Add(existing.Id))
            {
                continue;
            }

            resolved.Add(existing.Id);
            if (resolved.Count >= DodaluState.MaxTagsPerCard)
            {
                break;
            }
        }

        return resolved;
    }

    /// <summary>
    /// Resolves refs to existing tags only (id or title). Does not create tags.
    /// </summary>
    public static List<string> ResolveExisting(DodaluState state, IEnumerable<string?> refs)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.Tags ??= [];

        var resolved = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in refs)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var existing = FindTag(state, raw.Trim());
            if (existing is null || !seen.Add(existing.Id))
            {
                continue;
            }

            resolved.Add(existing.Id);
        }

        return resolved;
    }

    public static void ApplyToCard(
        DodaluState state,
        CardRecord card,
        IReadOnlyList<string>? tags,
        IReadOnlyList<string>? addTags,
        IReadOnlyList<string>? removeTags)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(card);

        card.Tags ??= [];

        if (tags is not null)
        {
            card.Tags = ResolveAndEnsure(state, tags);
            return;
        }

        if (addTags is { Count: > 0 })
        {
            var add = ResolveAndEnsure(state, addTags);
            foreach (var tagId in add)
            {
                if (card.Tags.Contains(tagId, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (card.Tags.Count >= DodaluState.MaxTagsPerCard)
                {
                    break;
                }

                card.Tags.Add(tagId);
            }
        }

        if (removeTags is { Count: > 0 })
        {
            var remove = ResolveExisting(state, removeTags)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var reference in removeTags)
            {
                if (!string.IsNullOrWhiteSpace(reference))
                {
                    remove.Add(reference.Trim());
                }
            }

            card.Tags.RemoveAll(tagId => remove.Contains(tagId));
        }
    }

    /// <summary>
    /// Ensures a tag with this title exists. When creating, prefers
    /// <paramref name="preferredColor"/> if valid; otherwise picks an unused swatch.
    /// </summary>
    public static TagDefinition EnsureTag(DodaluState state, string title, string? preferredColor = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.Tags ??= [];
        var value = DodaluBoardRules.Truncate(title.Trim(), DodaluState.MaxTagTitleLength);
        var existing = FindTag(state, value);
        if (existing is not null)
        {
            return existing;
        }

        return CreateTag(state, value, preferredColor);
    }

    private static TagDefinition? FindTag(DodaluState state, string value)
    {
        return state.Tags.FirstOrDefault(tag =>
                   string.Equals(tag.Id, value, StringComparison.OrdinalIgnoreCase))
               ?? state.Tags.FirstOrDefault(tag =>
                   string.Equals(tag.Title, value, StringComparison.OrdinalIgnoreCase));
    }

    private static TagDefinition CreateTag(DodaluState state, string title, string? preferredColor = null)
    {
        var baseId = DodaluBoardRules.NormalizeTagId(null, title);
        var id = baseId;
        var suffix = 2;
        while (state.Tags.Any(tag => string.Equals(tag.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            id = $"{baseId}-{suffix}";
            suffix++;
        }

        string color;
        if (!string.IsNullOrWhiteSpace(preferredColor))
        {
            var normalized = DodaluBoardRules.NormalizeColor(preferredColor, "");
            color = string.IsNullOrWhiteSpace(normalized)
                ? DodaluBoardRules.PickUniqueTagColor(state.Tags.Select(tag => tag.Color))
                : normalized;
        }
        else
        {
            color = DodaluBoardRules.PickUniqueTagColor(state.Tags.Select(tag => tag.Color));
        }

        var created = new TagDefinition
        {
            Id = id,
            Title = DodaluBoardRules.Truncate(title, DodaluState.MaxTagTitleLength),
            Color = color
        };
        state.Tags.Add(created);
        return created;
    }
}
