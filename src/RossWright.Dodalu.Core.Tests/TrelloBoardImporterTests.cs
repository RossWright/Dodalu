using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class TrelloBoardImporterTests
{
    private const string MinimalBoardJson = """
        {
          "name": "Sample board",
          "lists": [
            { "id": "list-a", "name": "To Do", "closed": false, "pos": 1 },
            { "id": "list-b", "name": "Done", "closed": false, "pos": 2 },
            { "id": "list-closed", "name": "Archive", "closed": true, "pos": 3 }
          ],
          "labels": [
            { "id": "label-red", "name": "", "color": "red" },
            { "id": "label-bug", "name": "Bug", "color": "orange" }
          ],
          "cards": [
            {
              "id": "card-1",
              "name": "First card",
              "desc": "Card description",
              "idList": "list-a",
              "closed": false,
              "pos": 1,
              "labels": [{ "id": "label-bug", "name": "Bug", "color": "orange" }]
            },
            {
              "id": "card-2",
              "name": "Checklist card",
              "desc": "",
              "idList": "list-a",
              "closed": false,
              "pos": 2,
              "labels": []
            },
            {
              "id": "card-closed",
              "name": "Hidden",
              "desc": "",
              "idList": "list-a",
              "closed": true,
              "pos": 3,
              "labels": []
            }
          ],
          "checklists": [
            {
              "id": "checklist-1",
              "name": "Tasks",
              "idCard": "card-2",
              "checkItems": [
                { "name": "Done item", "state": "complete", "pos": 1 },
                { "name": "Open item", "state": "incomplete", "pos": 2 }
              ]
            }
          ],
          "prefs": {
            "backgroundTopColor": "#112233",
            "backgroundBrightness": "dark",
            "backgroundTile": false,
            "backgroundImage": "https://example.test/bg.png"
          }
        }
        """;

    [Fact]
    public void Import_maps_open_lists_cards_tags_and_checklists()
    {
        var result = TrelloBoardImporter.Import(MinimalBoardJson);

        Assert.Equal("Sample board", result.SourceBoardName);
        Assert.Equal(2, result.Content.Stages.Count);
        Assert.Equal(["To Do", "Done"], result.Content.Stages.OrderBy(s => s.Index).Select(s => s.Title).ToList());
        Assert.Equal(2, result.Content.Cards.Count);
        Assert.Equal("00001", result.Content.Cards[0].Id);
        Assert.Equal("First card", result.Content.Cards[0].Title);
        Assert.Equal("Card description", result.Content.Cards[0].Summary);
        Assert.Equal(["bug"], result.Content.Cards[0].Tags);
        Assert.Single(result.Content.Tags);
        Assert.Contains(result.Content.Tags, tag => tag.Id == "bug" && tag.Title == "Bug");

        var checklistCard = result.Content.Cards.Single(c => c.Title == "Checklist card");
        Assert.Contains("## Tasks", checklistCard.Summary, StringComparison.Ordinal);
        Assert.Contains("- [x] Done item", checklistCard.Summary, StringComparison.Ordinal);
        Assert.Contains("- [ ] Open item", checklistCard.Summary, StringComparison.Ordinal);
        Assert.Equal(3, result.Content.NextCardNumber);
    }

    [Fact]
    public void Import_ignores_unused_board_labels()
    {
        var result = TrelloBoardImporter.Import(MinimalBoardJson);

        Assert.DoesNotContain(result.Content.Tags, tag => tag.Id == "red");
    }

    [Fact]
    public void Import_supports_labelless_color_only_tags()
    {
        const string json = """
            {
              "name": "Colors",
              "lists": [{ "id": "list-a", "name": "To Do", "closed": false, "pos": 1 }],
              "labels": [
                { "id": "label-red", "name": "", "color": "red" },
                { "id": "label-green", "name": "", "color": "green" }
              ],
              "cards": [
                {
                  "id": "card-1",
                  "name": "Tagged",
                  "desc": "",
                  "idList": "list-a",
                  "closed": false,
                  "pos": 1,
                  "labels": [{ "id": "label-red", "name": "", "color": "red" }]
                }
              ]
            }
            """;

        var result = TrelloBoardImporter.Import(json);

        Assert.Single(result.Content.Tags);
        Assert.Equal("", result.Content.Tags[0].Title);
        Assert.Equal("red", result.Content.Tags[0].Id);
        Assert.Equal(["red"], result.Content.Cards[0].Tags);
        Assert.Equal("#ef5350", result.Look.Tags[0].Color);
    }

    [Fact]
    public void Import_maps_trello_prefs_to_look()
    {
        var result = TrelloBoardImporter.Import(MinimalBoardJson);

        Assert.Equal("#112233", result.Look.Appearance.BackgroundColor);
        Assert.Equal("dark", result.Look.ThemeMode);
        Assert.Equal("https://example.test/bg.png", result.WallpaperUrl);
        Assert.False(result.WallpaperTile);
        Assert.Equal(2, result.Look.Stages.Count);
        Assert.Equal(WallpaperModes.Fit, result.Look.Appearance.WallpaperMode);
    }

    [Fact]
    public void Import_throws_when_no_open_lists()
    {
        var json = """
            { "name": "Empty", "lists": [{ "id": "x", "name": "Closed", "closed": true, "pos": 1 }], "cards": [] }
            """;

        var ex = Assert.Throws<InvalidOperationException>(() => TrelloBoardImporter.Import(json));
        Assert.Contains("no open lists", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Import_starvegr_fixture_when_present()
    {
        var path = "/home/ross/Documents/trello--starvegr.json";
        if (!File.Exists(path))
        {
            return;
        }

        var result = TrelloBoardImporter.ImportFromFile(path);

        Assert.Equal("StarVegr", result.SourceBoardName);
        Assert.Equal(4, result.Content.Stages.Count);
        Assert.Equal(44, result.Content.Cards.Count);
        Assert.Empty(result.Content.Tags);
        Assert.Equal(45, result.Content.NextCardNumber);
        Assert.Equal("#040413", result.Look.Appearance.BackgroundColor);
        Assert.False(string.IsNullOrWhiteSpace(result.WallpaperUrl));
    }

    [Fact]
    public void Import_deduplicates_stage_ids_with_same_title()
    {
        var json = """
            {
              "name": "Dup",
              "lists": [
                { "id": "l1", "name": "Review", "closed": false, "pos": 1 },
                { "id": "l2", "name": "Review", "closed": false, "pos": 2 }
              ],
              "cards": []
            }
            """;

        var result = TrelloBoardImporter.Import(json);
        Assert.Equal(["review", "review-2"], result.Content.Stages.OrderBy(s => s.Index).Select(s => s.Id).ToList());
    }
}
