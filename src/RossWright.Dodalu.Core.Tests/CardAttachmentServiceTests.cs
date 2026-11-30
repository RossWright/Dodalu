using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class CardAttachmentServiceTests
{
    [Fact]
    public void MakeUniqueFileName_appends_suffix_when_file_exists()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-attach-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "shot.png"), "a");
            var unique = CardAttachmentService.MakeUniqueFileName(root, "shot.png");
            Assert.Equal("shot-2.png", unique);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void NormalizeAttachments_drops_traversal_and_duplicates()
    {
        var normalized = DodaluBoardRules.NormalizeAttachments(
        [
            new CardAttachment { Path = "docs/dodalu/cards/00033/a.png", Source = "paste" },
            new CardAttachment { Path = "docs/dodalu/cards/00033/a.png", Source = "drop" },
            new CardAttachment { Path = "../secret.txt", Source = "drop" },
            new CardAttachment { Path = "docs/dodalu/cards/00033/b.pdf", Source = "weird" }
        ]);

        Assert.NotNull(normalized);
        Assert.Equal(2, normalized!.Count);
        Assert.Equal("docs/dodalu/cards/00033/a.png", normalized[0].Path);
        Assert.Equal(CardAttachmentSources.Paste, normalized[0].Source);
        Assert.Equal("docs/dodalu/cards/00033/b.pdf", normalized[1].Path);
        Assert.Equal(CardAttachmentSources.Drop, normalized[1].Source);
    }

    [Fact]
    public void NormalizeAttachments_keeps_single_image_showOnFace()
    {
        var normalized = DodaluBoardRules.NormalizeAttachments(
        [
            new CardAttachment { Path = "docs/a.png", ShowOnFace = true },
            new CardAttachment { Path = "docs/b.png", ShowOnFace = true },
            new CardAttachment { Path = "docs/c.pdf", ShowOnFace = true }
        ]);

        Assert.NotNull(normalized);
        Assert.True(normalized![0].ShowOnFace);
        Assert.False(normalized[1].ShowOnFace);
        Assert.False(normalized[2].ShowOnFace);
    }

    [Fact]
    public void NormalizeAttachments_returns_null_when_empty()
    {
        Assert.Null(DodaluBoardRules.NormalizeAttachments(null));
        Assert.Null(DodaluBoardRules.NormalizeAttachments([]));
        Assert.Null(DodaluBoardRules.NormalizeAttachments(
        [
            new CardAttachment { Path = "../escape.txt" }
        ]));
    }

    [Fact]
    public void GetAttachmentsFolderRelative_uses_spec_directory_and_card_id()
    {
        var relative = CardAttachmentService.GetAttachmentsFolderRelative("docs/dodalu/cards", "00033");
        Assert.Equal("docs/dodalu/cards/00033", relative);
    }

    [Fact]
    public void IsDodaluManagedPath_only_under_card_folder()
    {
        Assert.True(CardAttachmentService.IsDodaluManagedPath(
            "docs/dodalu/cards",
            "00033",
            "docs/dodalu/cards/00033/shot.png"));
        Assert.False(CardAttachmentService.IsDodaluManagedPath(
            "docs/dodalu/cards",
            "00033",
            "docs/notes/idea.md"));
    }

    [Fact]
    public async Task ReorderAsync_rewrites_attachment_order()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-attach-reorder-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var store = new DodaluBoardStore();
        try
        {
            var state = DodaluState.CreateDefault();
            state.Cards.Add(new CardRecord
            {
                Id = "00001",
                Title = "Test",
                Parent = CardParent.ForStage("to-do"),
                Index = 10,
                Attachments = [
                    new CardAttachment { Path = "docs/a.png", Source = CardAttachmentSources.Drop },
                    new CardAttachment { Path = "docs/b.pdf", Source = CardAttachmentSources.Drop },
                    new CardAttachment { Path = "docs/c.png", Source = CardAttachmentSources.Drop }
                ]
            });
            await store.SaveStateAsync(root, state);
            var cardId = "00001";
            var service = new CardAttachmentService(store);

            await service.ReorderAsync(
                root,
                cardId,
                ["docs/c.png", "docs/a.png", "docs/b.pdf"]);

            var saved = await store.LoadStateAsync(root);
            var paths = saved.Cards[0].Attachments!.Select(a => a.Path).ToList();
            Assert.Equal(["docs/c.png", "docs/a.png", "docs/b.pdf"], paths);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task LinkAsync_links_existing_project_file_without_copying()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-link-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "docs"));
        var file = Path.Combine(root, "docs", "shot.png");
        File.WriteAllBytes(file, [0x89, 0x50, 0x4E, 0x47]);
        try
        {
            var store = new DodaluBoardStore();
            var state = DodaluState.CreateDefault();
            state.Cards.Add(new CardRecord
            {
                Id = "00001",
                Title = "Test",
                Parent = CardParent.ForStage("to-do"),
                Index = 10
            });
            await store.SaveStateAsync(root, state);

            var service = new CardAttachmentService(store, new CardBackingDocumentService(store));
            var link = await service.LinkAsync(root, "00001", file);

            Assert.True(link.Linked);
            Assert.False(link.AlreadyLinked);
            Assert.Equal("docs/shot.png", link.Attachment!.Path);
            Assert.Equal(CardAttachmentSources.Link, link.Attachment.Source);

            var saved = await store.LoadStateAsync(root);
            Assert.Single(saved.Cards[0].Attachments!);
            Assert.True(File.Exists(file));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryGetProjectRelativePath_detects_in_project_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-proj-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "docs"));
        var file = Path.Combine(root, "docs", "idea.md");
        File.WriteAllText(file, "x");
        try
        {
            Assert.True(CardAttachmentService.TryGetProjectRelativePath(root, file, out var relative));
            Assert.Equal("docs/idea.md", relative.Replace('\\', '/'));
            Assert.False(CardAttachmentService.TryGetProjectRelativePath(
                root,
                Path.Combine(Path.GetTempPath(), "outside.txt"),
                out _));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
