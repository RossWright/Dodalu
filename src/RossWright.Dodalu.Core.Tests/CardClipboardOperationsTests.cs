using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class CardClipboardOperationsTests
{
    [Fact]
    public async Task Same_board_cut_moves_without_new_ids()
    {
        var root = CreateTempDir();
        try
        {
            var store = new DodaluBoardStore();
            var state = DodaluState.CreateDefault();
            state.ProjectId = "p";
            state.DisplayName = "Board";
            state.Cards =
            [
                new CardRecord
                {
                    Id = "00001",
                    Title = "A",
                    Parent = CardParent.ForStage("to-do"),
                    Index = 10
                },
                new CardRecord
                {
                    Id = "00002",
                    Title = "B",
                    Parent = CardParent.ForStage("to-do"),
                    Index = 20
                }
            ];
            state.NextCardNumber = 3;
            await store.SaveStateAsync(root, state);

            var ops = new CardClipboardOperations(store);
            var payload = await ops.BuildPayloadAsync(root, ["00001"], "cut");
            var result = await ops.PasteAsync(
                root,
                payload,
                new CardClipboardPasteTarget { Parent = CardParent.ForStage("doing") });

            Assert.True(result.Ok);
            Assert.True(result.WasSameBoardMove);
            var after = await store.LoadStateAsync(root);
            var moved = after.Cards.Single(c => c.Id == "00001");
            Assert.Equal("doing", moved.Parent?.Id);
            Assert.Equal(2, after.Cards.Count);
            Assert.Equal(3, after.NextCardNumber);
        }
        finally
        {
            TryDelete(root);
        }
    }

    [Fact]
    public async Task Same_board_copy_allocates_new_ids_and_deep_copies_spec()
    {
        var root = CreateTempDir();
        try
        {
            var store = new DodaluBoardStore();
            var state = DodaluState.CreateDefault();
            state.ProjectId = "p";
            state.DisplayName = "Board";
            state.Cards =
            [
                new CardRecord
                {
                    Id = "00001",
                    Title = "Source",
                    Summary = "Hi",
                    Parent = CardParent.ForStage("to-do"),
                    Index = 10,
                    BackingDoc = "docs/dodalu/cards/00001.md",
                    Attachments =
                    [
                        new CardAttachment
                        {
                            Path = "docs/dodalu/cards/00001/shot.png",
                            Source = "paste"
                        }
                    ]
                }
            ];
            state.NextCardNumber = 2;
            await store.SaveStateAsync(root, state);
            Directory.CreateDirectory(Path.Combine(root, "docs/dodalu/cards/00001"));
            await File.WriteAllTextAsync(
                Path.Combine(root, "docs/dodalu/cards/00001.md"),
                "Spec body\n![](docs/dodalu/cards/00001/shot.png)\n");
            await File.WriteAllBytesAsync(
                Path.Combine(root, "docs/dodalu/cards/00001/shot.png"),
                [1, 2, 3]);

            var ops = new CardClipboardOperations(store);
            var payload = await ops.BuildPayloadAsync(root, ["00001"], "copy");
            var result = await ops.PasteAsync(
                root,
                payload,
                new CardClipboardPasteTarget { Parent = CardParent.ForStage("doing") });

            Assert.True(result.Ok);
            Assert.Contains("00002", result.CreatedCardIds);
            var after = await store.LoadStateAsync(root);
            var copy = after.Cards.Single(c => c.Id == "00002");
            Assert.Equal("Source", copy.Title);
            Assert.Equal("docs/dodalu/cards/00002/shot.png", copy.Attachments![0].Path);
            Assert.True(File.Exists(Path.Combine(root, "docs/dodalu/cards/00002.md")));
            var markdown = await File.ReadAllTextAsync(Path.Combine(root, "docs/dodalu/cards/00002.md"));
            Assert.Contains("docs/dodalu/cards/00002/shot.png", markdown);
            Assert.True(File.Exists(Path.Combine(root, "docs/dodalu/cards/00002/shot.png")));
            Assert.True(File.Exists(Path.Combine(root, "docs/dodalu/cards/00001/shot.png")));
        }
        finally
        {
            TryDelete(root);
        }
    }

    [Fact]
    public async Task Cross_board_copy_deep_copies_attachments_and_rewrites_spec()
    {
        var source = CreateTempDir();
        var dest = CreateTempDir();
        try
        {
            var sourceStore = new DodaluBoardStore();
            var destStore = new DodaluBoardStore();
            var sourceState = DodaluState.CreateDefault();
            sourceState.ProjectId = "src";
            sourceState.DisplayName = "Source";
            sourceState.Tags = [new TagDefinition { Id = "bug", Title = "Bug", Color = "#ef5350" }];
            sourceState.Cards =
            [
                new CardRecord
                {
                    Id = "00001",
                    Title = "Tagged",
                    Parent = CardParent.ForStage("to-do"),
                    Index = 10,
                    Tags = ["bug"],
                    BackingDoc = "docs/dodalu/cards/00001.md",
                    Attachments =
                    [
                        new CardAttachment
                        {
                            Path = "docs/dodalu/cards/00001/a.txt",
                            Source = "drop"
                        }
                    ]
                }
            ];
            sourceState.NextCardNumber = 2;
            await sourceStore.SaveStateAsync(source, sourceState);
            Directory.CreateDirectory(Path.Combine(source, "docs/dodalu/cards/00001"));
            await File.WriteAllTextAsync(
                Path.Combine(source, "docs/dodalu/cards/00001.md"),
                "See docs/dodalu/cards/00001/a.txt");
            await File.WriteAllTextAsync(Path.Combine(source, "docs/dodalu/cards/00001/a.txt"), "hi");

            var destState = DodaluState.CreateDefault();
            destState.ProjectId = "dst";
            destState.DisplayName = "Dest";
            await destStore.SaveStateAsync(dest, destState);

            var ops = new CardClipboardOperations(sourceStore);
            var payload = await ops.BuildPayloadAsync(source, ["00001"], "copy");
            var result = await ops.PasteAsync(
                dest,
                payload,
                new CardClipboardPasteTarget { Parent = CardParent.ForStage("to-do") });

            Assert.True(result.Ok);
            var after = await destStore.LoadStateAsync(dest);
            Assert.Single(after.Cards);
            var card = after.Cards[0];
            Assert.Equal("Tagged", card.Title);
            Assert.Contains(after.Tags, t => t.Title == "Bug" && t.Color == "#ef5350");
            Assert.NotNull(card.Attachments);
            Assert.Equal(
                $"docs/dodalu/cards/{card.Id}/a.txt",
                card.Attachments![0].Path);
            Assert.True(File.Exists(Path.Combine(
                dest,
                card.Attachments[0].Path.Replace('/', Path.DirectorySeparatorChar))));
            Assert.True(File.Exists(Path.Combine(dest, card.BackingDoc!.Replace('/', Path.DirectorySeparatorChar))));
            var body = await File.ReadAllTextAsync(
                Path.Combine(dest, card.BackingDoc!.Replace('/', Path.DirectorySeparatorChar)));
            Assert.Contains($"docs/dodalu/cards/{card.Id}/a.txt", body);
        }
        finally
        {
            TryDelete(source);
            TryDelete(dest);
        }
    }

    [Fact]
    public async Task Same_board_copy_keeps_out_of_folder_links_shallow()
    {
        var root = CreateTempDir();
        try
        {
            var store = new DodaluBoardStore();
            var state = DodaluState.CreateDefault();
            state.ProjectId = "p";
            state.Cards =
            [
                new CardRecord
                {
                    Id = "00001",
                    Title = "Source",
                    Parent = CardParent.ForStage("to-do"),
                    Index = 10,
                    Attachments =
                    [
                        new CardAttachment
                        {
                            Path = "docs/shared/readme.txt",
                            Source = "link"
                        }
                    ]
                }
            ];
            state.NextCardNumber = 2;
            await store.SaveStateAsync(root, state);
            Directory.CreateDirectory(Path.Combine(root, "docs/shared"));
            await File.WriteAllTextAsync(Path.Combine(root, "docs/shared/readme.txt"), "hi");

            var ops = new CardClipboardOperations(store);
            var payload = await ops.BuildPayloadAsync(root, ["00001"], "copy");
            var result = await ops.PasteAsync(
                root,
                payload,
                new CardClipboardPasteTarget { Parent = CardParent.ForStage("doing") });

            Assert.True(result.Ok);
            var after = await store.LoadStateAsync(root);
            var copy = after.Cards.Single(c => c.Id == "00002");
            Assert.Equal("docs/shared/readme.txt", copy.Attachments![0].Path);
            Assert.False(Directory.Exists(Path.Combine(root, "docs/dodalu/cards/00002")));
        }
        finally
        {
            TryDelete(root);
        }
    }

    [Fact]
    public async Task Cross_board_cut_without_archive_deletes_source_owned_files()
    {
        var source = CreateTempDir();
        var dest = CreateTempDir();
        try
        {
            var store = new DodaluBoardStore();
            var sourceState = DodaluState.CreateDefault();
            sourceState.ProjectId = "src";
            sourceState.Features.UseCardArchive = false;
            sourceState.Cards =
            [
                new CardRecord
                {
                    Id = "00001",
                    Title = "Move me",
                    Parent = CardParent.ForStage("to-do"),
                    Index = 10,
                    BackingDoc = "docs/dodalu/cards/00001.md",
                    Attachments =
                    [
                        new CardAttachment
                        {
                            Path = "docs/dodalu/cards/00001/a.txt",
                            Source = "drop"
                        }
                    ]
                }
            ];
            sourceState.NextCardNumber = 2;
            await store.SaveStateAsync(source, sourceState);
            Directory.CreateDirectory(Path.Combine(source, "docs/dodalu/cards/00001"));
            await File.WriteAllTextAsync(Path.Combine(source, "docs/dodalu/cards/00001.md"), "spec");
            await File.WriteAllTextAsync(Path.Combine(source, "docs/dodalu/cards/00001/a.txt"), "file");

            var destState = DodaluState.CreateDefault();
            destState.ProjectId = "dst";
            destState.NextCardNumber = 1;
            await store.SaveStateAsync(dest, destState);

            var ops = new CardClipboardOperations(store);
            var payload = await ops.BuildPayloadAsync(source, ["00001"], "cut");
            var result = await ops.PasteAsync(
                dest,
                payload,
                new CardClipboardPasteTarget { Parent = CardParent.ForStage("to-do") });

            Assert.True(result.Ok);
            Assert.False(File.Exists(Path.Combine(source, "docs/dodalu/cards/00001.md")));
            Assert.False(Directory.Exists(Path.Combine(source, "docs/dodalu/cards/00001")));
            Assert.True(File.Exists(Path.Combine(dest, "docs/dodalu/cards/00001/a.txt"))
                || Directory.EnumerateFiles(
                    Path.Combine(dest, "docs/dodalu/cards"),
                    "a.txt",
                    SearchOption.AllDirectories).Any());
        }
        finally
        {
            TryDelete(source);
            TryDelete(dest);
        }
    }

    [Fact]
    public void RewriteSpecAttachmentPaths_rewrites_old_card_folder_only()
    {
        var md = "x docs/dodalu/cards/00001/a.png and #00001 stay";
        var rewritten = CardClipboardOperations.RewriteSpecAttachmentPaths(
            md,
            "docs/dodalu/cards",
            "00001",
            "00009");
        Assert.Equal("x docs/dodalu/cards/00009/a.png and #00001 stay", rewritten);
    }

    [Fact]
    public async Task Cross_board_cut_pastes_then_archives_sources_when_archive_enabled()
    {
        var source = CreateTempDir();
        var dest = CreateTempDir();
        try
        {
            var store = new DodaluBoardStore();
            var sourceState = DodaluState.CreateDefault();
            sourceState.ProjectId = "src";
            sourceState.DisplayName = "Source";
            sourceState.Features.UseCardArchive = true;
            sourceState.Cards =
            [
                new CardRecord
                {
                    Id = "00001",
                    Title = "Move me",
                    Parent = CardParent.ForStage("to-do"),
                    Index = 10
                }
            ];
            sourceState.NextCardNumber = 2;
            await store.SaveStateAsync(source, sourceState);

            var destState = DodaluState.CreateDefault();
            destState.ProjectId = "dst";
            destState.DisplayName = "Dest";
            destState.NextCardNumber = 1;
            await store.SaveStateAsync(dest, destState);

            var ops = new CardClipboardOperations(store);
            var payload = await ops.BuildPayloadAsync(source, ["00001"], "cut");
            var result = await ops.PasteAsync(
                dest,
                payload,
                new CardClipboardPasteTarget { Parent = CardParent.ForStage("to-do") });

            Assert.True(result.Ok);
            Assert.False(result.WasSameBoardMove);
            Assert.True(result.ConvertedCutToCopy);
            Assert.Contains("00001", result.RemovedSourceIds);
            Assert.Single(result.CreatedCardIds);

            var afterSource = await store.LoadStateAsync(source);
            var archived = afterSource.Cards.Single(c => c.Id == "00001");
            Assert.True(archived.IsArchived);

            var afterDest = await store.LoadStateAsync(dest);
            Assert.Contains(afterDest.Cards, c => c.Title == "Move me" && !c.IsArchived);
        }
        finally
        {
            TryDelete(source);
            TryDelete(dest);
        }
    }

    [Fact]
    public async Task Bucket_copy_includes_children()
    {
        var root = CreateTempDir();
        try
        {
            var store = new DodaluBoardStore();
            var state = DodaluState.CreateDefault();
            state.ProjectId = "p";
            state.Cards =
            [
                new CardRecord
                {
                    Id = "00010",
                    Title = "Bucket",
                    Kind = CardKinds.Bucket,
                    Parent = CardParent.ForStage("to-do"),
                    Index = 10
                },
                new CardRecord
                {
                    Id = "00011",
                    Title = "Child",
                    Parent = CardParent.ForBucket("00010"),
                    Index = 10
                }
            ];
            state.NextCardNumber = 12;
            await store.SaveStateAsync(root, state);

            var ops = new CardClipboardOperations(store);
            var payload = await ops.BuildPayloadAsync(root, ["00010"], "copy");
            Assert.Single(payload.Items);
            Assert.Single(payload.Items[0].Children);

            var result = await ops.PasteAsync(
                root,
                payload,
                new CardClipboardPasteTarget { Parent = CardParent.ForStage("doing") });
            Assert.True(result.Ok);
            var after = await store.LoadStateAsync(root);
            Assert.Equal(4, after.Cards.Count);
            var newBucket = after.Cards.Single(c =>
                DodaluBoardRules.IsBucket(c)
                && string.Equals(c.Parent?.Id, "doing", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(after.Cards, c => c.Parent?.IsBucket(newBucket.Id) == true);
        }
        finally
        {
            TryDelete(root);
        }
    }

    private static string CreateTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "dodalu-clipboard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // ignore
        }
    }
}
