using System.Text;
using System.Text.Json;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

/// <summary>
/// Converts a Trello board JSON export into Dodalu content and look (open lists/cards only).
/// </summary>
public static class TrelloBoardImporter
{
    private static readonly string[] DefaultStageColors =
    [
        "#2b3340", "#314235", "#3a3140", "#353040", "#2f3840", "#3b3438"
    ];

    private static readonly Dictionary<string, string> TrelloColorMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["green"] = "#81c784",
        ["green_dark"] = "#4caf50",
        ["green_light"] = "#aed581",
        ["yellow"] = "#ffd54f",
        ["yellow_dark"] = "#ffc107",
        ["yellow_light"] = "#fff176",
        ["orange"] = "#ffb74d",
        ["orange_dark"] = "#ff9800",
        ["orange_light"] = "#ffcc80",
        ["red"] = "#ef5350",
        ["red_dark"] = "#e53935",
        ["red_light"] = "#e57373",
        ["purple"] = "#ba68c8",
        ["purple_dark"] = "#9c27b0",
        ["purple_light"] = "#ce93d8",
        ["blue"] = "#64b5f6",
        ["blue_dark"] = "#2196f3",
        ["blue_light"] = "#90caf9",
        ["sky"] = "#4fc3f7",
        ["sky_dark"] = "#03a9f4",
        ["sky_light"] = "#81d4fa",
        ["lime"] = "#cddc39",
        ["pink"] = "#f06292",
        ["pink_dark"] = "#e91e63",
        ["pink_light"] = "#f48fb1",
        ["black"] = "#424242",
        ["black_dark"] = "#212121",
        ["black_light"] = "#616161"
    };

    public static TrelloBoardImportResult Import(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        using var doc = JsonDocument.Parse(json);
        return Import(doc.RootElement);
    }

    public static TrelloBoardImportResult ImportFromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var json = File.ReadAllText(path);
        return Import(json);
    }

    internal static TrelloBoardImportResult Import(JsonElement root)
    {
        var boardName = root.TryGetProperty("name", out var nameEl) ? nameEl.GetString()?.Trim() : null;

        var openLists = root.TryGetProperty("lists", out var listsEl) && listsEl.ValueKind == JsonValueKind.Array
            ? listsEl.EnumerateArray()
                .Where(list => list.ValueKind == JsonValueKind.Object && !GetBool(list, "closed"))
                .OrderBy(list => GetDouble(list, "pos"))
                .ToList()
            : [];

        if (openLists.Count == 0)
        {
            throw new InvalidOperationException("The Trello export has no open lists to import.");
        }

        var checklistsByCard = BuildChecklistsByCard(root);
        var stageIdByTrelloListId = new Dictionary<string, string>(StringComparer.Ordinal);
        var usedStageIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stages = new List<ContentStage>();
        for (var i = 0; i < openLists.Count; i++)
        {
            var list = openLists[i];
            var title = GetString(list, "name") ?? "Stage";
            var baseId = DodaluBoardRules.NormalizeStageId(null, title);
            var stageId = UniqueId(baseId, usedStageIds);
            var trelloListId = GetString(list, "id");
            if (!string.IsNullOrWhiteSpace(trelloListId))
            {
                stageIdByTrelloListId[trelloListId] = stageId;
            }

            stages.Add(new ContentStage
            {
                Id = stageId,
                Title = title,
                Index = (i + 1) * 10
            });
        }

        var referencedLabels = CollectReferencedLabels(root, stageIdByTrelloListId.Keys);
        var tagByTrelloLabelId = BuildTagMapFromReferences(referencedLabels);
        var cards = new List<CardRecord>();
        var nextCardNumber = 1;
        if (root.TryGetProperty("cards", out var cardsEl) && cardsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var list in openLists)
            {
                var trelloListId = GetString(list, "id");
                if (string.IsNullOrWhiteSpace(trelloListId)
                    || !stageIdByTrelloListId.TryGetValue(trelloListId, out var stageId))
                {
                    continue;
                }

                var listCards = cardsEl.EnumerateArray()
                    .Where(card =>
                        card.ValueKind == JsonValueKind.Object
                        && !GetBool(card, "closed")
                        && string.Equals(GetString(card, "idList"), trelloListId, StringComparison.Ordinal))
                    .OrderBy(card => GetDouble(card, "pos"))
                    .ToList();

                for (var i = 0; i < listCards.Count; i++)
                {
                    var cardEl = listCards[i];
                    var cardId = nextCardNumber.ToString("D5");
                    nextCardNumber++;

                    var title = GetString(cardEl, "name");
                    if (string.IsNullOrWhiteSpace(title))
                    {
                        title = "Untitled card";
                    }

                    title = DodaluBoardRules.Truncate(title.Trim(), DodaluState.MaxTitleLength);
                    var summary = BuildSummary(cardEl, checklistsByCard);
                    var tagIds = ResolveCardTagIds(cardEl, tagByTrelloLabelId);

                    cards.Add(new CardRecord
                    {
                        Id = cardId,
                        Title = title,
                        Parent = CardParent.ForStage(stageId),
                        Index = (i + 1) * 10,
                        Summary = summary,
                        Tags = tagIds
                    });
                }
            }
        }

        var content = new DodaluContent
        {
            Comment = StateComment.CreateDefault(),
            SchemaVersion = DodaluContent.CurrentSchemaVersion,
            ProjectId = "import",
            DisplayName = boardName ?? "",
            CreatedUtc = default,
            Stages = stages,
            Tags = tagByTrelloLabelId.Values
                .Select(tag => new ContentTag { Id = tag.Id, Title = tag.Title })
                .OrderBy(tag => tag.Title, StringComparer.OrdinalIgnoreCase)
                .ThenBy(tag => tag.Id, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            Cards = cards,
            NextCardNumber = nextCardNumber
        };

        var (look, wallpaperUrl, wallpaperTile) = BuildLook(root, stages, tagByTrelloLabelId.Values);

        return new TrelloBoardImportResult
        {
            Content = content,
            Look = look,
            SourceBoardName = boardName,
            WallpaperUrl = wallpaperUrl,
            WallpaperTile = wallpaperTile
        };
    }

    private static Dictionary<string, TrelloLabel> CollectReferencedLabels(
        JsonElement root,
        IEnumerable<string> openListIds)
    {
        var openListIdSet = openListIds.ToHashSet(StringComparer.Ordinal);
        var referenced = new Dictionary<string, TrelloLabel>(StringComparer.Ordinal);
        if (!root.TryGetProperty("cards", out var cardsEl) || cardsEl.ValueKind != JsonValueKind.Array)
        {
            return referenced;
        }

        foreach (var card in cardsEl.EnumerateArray())
        {
            if (card.ValueKind != JsonValueKind.Object
                || GetBool(card, "closed")
                || !openListIdSet.Contains(GetString(card, "idList") ?? ""))
            {
                continue;
            }

            if (!card.TryGetProperty("labels", out var labelsEl) || labelsEl.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var labelEl in labelsEl.EnumerateArray())
            {
                if (labelEl.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                CollectLabelReference(referenced, labelEl);
            }
        }

        return referenced;
    }

    private static void CollectLabelReference(Dictionary<string, TrelloLabel> referenced, JsonElement labelEl)
    {
        var id = GetString(labelEl, "id");
        var name = GetString(labelEl, "name");
        var color = GetString(labelEl, "color");
        var key = !string.IsNullOrWhiteSpace(id)
            ? id
            : $"inline:{color ?? ""}|{name ?? ""}";
        referenced[key] = new TrelloLabel(key, name, color);
    }

    private static (DodaluLook Look, string? WallpaperUrl, bool WallpaperTile) BuildLook(
        JsonElement root,
        IReadOnlyList<ContentStage> stages,
        IEnumerable<ImportedTag> tags)
    {
        var look = DodaluLook.CreateDefault();
        for (var i = 0; i < stages.Count; i++)
        {
            look.Stages.Add(new StageLook
            {
                Id = stages[i].Id,
                BackgroundColor = DefaultStageColors[i % DefaultStageColors.Length]
            });
        }

        look.Tags = tags
            .Select(tag => new TagLook { Id = tag.Id, Color = tag.Color })
            .ToList();

        if (!root.TryGetProperty("prefs", out var prefs) || prefs.ValueKind != JsonValueKind.Object)
        {
            return (look, null, false);
        }

        var backgroundColor = FirstNonEmpty(
            GetString(prefs, "backgroundColor"),
            GetString(prefs, "backgroundTopColor"),
            GetString(prefs, "backgroundBottomColor"));
        if (!string.IsNullOrWhiteSpace(backgroundColor))
        {
            look.Appearance.BackgroundColor = DodaluBoardRules.NormalizeColor(
                backgroundColor,
                BoardAppearance.DefaultBackgroundColorDark);
        }

        look.ThemeMode = GetString(prefs, "backgroundBrightness") switch
        {
            "light" => "light",
            "dark" => "dark",
            _ => "system"
        };

        var wallpaperUrl = PickWallpaperUrl(prefs);
        var wallpaperTile = GetBool(prefs, "backgroundTile");
        if (!string.IsNullOrWhiteSpace(wallpaperUrl))
        {
            look.Appearance.WallpaperFile = null;
            look.Appearance.WallpaperMode = wallpaperTile ? WallpaperModes.Tile : WallpaperModes.Fit;
        }

        return (look, wallpaperUrl, wallpaperTile);
    }

    private static string? PickWallpaperUrl(JsonElement prefs)
    {
        if (prefs.TryGetProperty("backgroundImageScaled", out var scaledEl)
            && scaledEl.ValueKind == JsonValueKind.Array)
        {
            var best = scaledEl.EnumerateArray()
                .Where(entry => entry.ValueKind == JsonValueKind.Object)
                .Select(entry => (Url: GetString(entry, "url"), Width: GetDouble(entry, "width")))
                .Where(entry => !string.IsNullOrWhiteSpace(entry.Url))
                .OrderByDescending(entry => entry.Width)
                .Select(entry => entry.Url)
                .FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(best))
            {
                return best;
            }
        }

        return GetString(prefs, "backgroundImage");
    }

    private static Dictionary<string, List<ChecklistSection>> BuildChecklistsByCard(JsonElement root)
    {
        var result = new Dictionary<string, List<ChecklistSection>>(StringComparer.Ordinal);
        if (!root.TryGetProperty("checklists", out var checklistsEl) || checklistsEl.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var checklist in checklistsEl.EnumerateArray())
        {
            if (checklist.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var cardId = GetString(checklist, "idCard");
            if (string.IsNullOrWhiteSpace(cardId))
            {
                continue;
            }

            var items = checklist.TryGetProperty("checkItems", out var itemsEl) && itemsEl.ValueKind == JsonValueKind.Array
                ? itemsEl.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.Object)
                    .OrderBy(item => GetDouble(item, "pos"))
                    .Select(item => new ChecklistItem(
                        GetString(item, "name") ?? "",
                        string.Equals(GetString(item, "state"), "complete", StringComparison.OrdinalIgnoreCase)))
                    .Where(item => !string.IsNullOrWhiteSpace(item.Name))
                    .ToList()
                : [];

            if (items.Count == 0)
            {
                continue;
            }

            var section = new ChecklistSection(GetString(checklist, "name") ?? "Checklist", items);
            if (!result.TryGetValue(cardId, out var sections))
            {
                sections = [];
                result[cardId] = sections;
            }

            sections.Add(section);
        }

        return result;
    }

    private static Dictionary<string, ImportedTag> BuildTagMapFromReferences(
        IReadOnlyDictionary<string, TrelloLabel> referencedLabels)
    {
        var tagByTrelloLabelId = new Dictionary<string, ImportedTag>(StringComparer.Ordinal);
        var usedTagIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedColors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, label) in referencedLabels.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var title = string.IsNullOrWhiteSpace(label.Name) ? "" : label.Name.Trim();
            var baseId = string.IsNullOrWhiteSpace(title)
                ? DodaluBoardRules.NormalizeTagId(null, label.Color ?? "label")
                : DodaluBoardRules.NormalizeTagId(null, title);
            var tagId = UniqueId(baseId, usedTagIds);
            var color = ResolveLabelColor(label.Color, usedColors);
            usedColors.Add(color);
            tagByTrelloLabelId[key] = new ImportedTag(tagId, title, color);
        }

        return tagByTrelloLabelId;
    }

    private static List<string> ResolveCardTagIds(
        JsonElement card,
        IReadOnlyDictionary<string, ImportedTag> tagByTrelloLabelId)
    {
        if (!card.TryGetProperty("labels", out var labelsEl) || labelsEl.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var tagIds = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var labelEl in labelsEl.EnumerateArray())
        {
            if (labelEl.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var id = GetString(labelEl, "id");
            var name = GetString(labelEl, "name");
            var color = GetString(labelEl, "color");
            var key = !string.IsNullOrWhiteSpace(id)
                ? id
                : $"inline:{color ?? ""}|{name ?? ""}";

            if (tagByTrelloLabelId.TryGetValue(key, out var mapped) && seen.Add(mapped.Id))
            {
                tagIds.Add(mapped.Id);
            }
        }

        return tagIds;
    }

    private static string? BuildSummary(
        JsonElement card,
        IReadOnlyDictionary<string, List<ChecklistSection>> checklistsByCard)
    {
        var builder = new StringBuilder();
        var description = GetString(card, "desc");
        if (!string.IsNullOrWhiteSpace(description))
        {
            builder.Append(description.Trim());
        }

        var cardId = GetString(card, "id");
        if (!string.IsNullOrWhiteSpace(cardId)
            && checklistsByCard.TryGetValue(cardId, out var sections))
        {
            foreach (var section in sections)
            {
                if (builder.Length > 0)
                {
                    builder.AppendLine();
                    builder.AppendLine();
                }

                builder.Append("## ");
                builder.AppendLine(section.Title);
                foreach (var item in section.Items)
                {
                    builder.Append("- [");
                    builder.Append(item.IsComplete ? 'x' : ' ');
                    builder.Append("] ");
                    builder.AppendLine(item.Name);
                }
            }
        }

        if (builder.Length == 0)
        {
            return null;
        }

        return DodaluBoardRules.Truncate(builder.ToString().Trim(), DodaluState.MaxSummaryDisplayLength);
    }

    private static string ResolveLabelColor(string? trelloColor, ISet<string> usedColors)
    {
        if (!string.IsNullOrWhiteSpace(trelloColor)
            && TrelloColorMap.TryGetValue(trelloColor.Trim(), out var mapped)
            && !usedColors.Contains(mapped))
        {
            return mapped;
        }

        return DodaluBoardRules.PickUniqueTagColor(usedColors);
    }

    private static string UniqueId(string baseId, ISet<string> used)
    {
        if (used.Add(baseId))
        {
            return baseId;
        }

        for (var suffix = 2; ; suffix++)
        {
            var candidate = $"{baseId}-{suffix}";
            if (used.Add(candidate))
            {
                return candidate;
            }
        }
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }

    private static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool GetBool(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value)
        && value.ValueKind == JsonValueKind.True;

    private static double GetDouble(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value))
        {
            return 0;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDouble(),
            JsonValueKind.String when double.TryParse(value.GetString(), out var parsed) => parsed,
            _ => 0
        };
    }

    private sealed record TrelloLabel(string Id, string? Name, string? Color);

    private sealed record ChecklistSection(string Title, IReadOnlyList<ChecklistItem> Items);

    private sealed record ChecklistItem(string Name, bool IsComplete);

    private sealed record ImportedTag(string Id, string Title, string Color);
}

public sealed class TrelloBoardImportResult
{
    public required DodaluContent Content { get; init; }
    public required DodaluLook Look { get; init; }
    public string? SourceBoardName { get; init; }
    public string? WallpaperUrl { get; init; }
    public bool WallpaperTile { get; init; }
}
