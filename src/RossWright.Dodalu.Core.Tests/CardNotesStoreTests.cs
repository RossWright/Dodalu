using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class CardNotesStoreTests
{
    [Fact]
    public async Task Notes_persist_across_store_instances()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var boardStore = new DodaluBoardStore();
            await boardStore.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            var created = await new CreateCardHandler(boardStore).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Has notes",
                    Stage = "to-do",
                    Summary = "Keep this summary."
                }),
                CancellationToken.None);

            var writer = new CardNotesStore();
            var added = await writer.AddAsync(
                projectRoot,
                "docs/dodalu/cards",
                created.Card.Id,
                "First update",
                new DateTimeOffset(2026, 12, 29, 20, 0, 0, TimeSpan.Zero));

            var path = CardNotesStore.GetNotesAbsolutePath(projectRoot, "docs/dodalu/cards", created.Card.Id);
            Assert.True(File.Exists(path));
            Assert.EndsWith(".notes.json", path, StringComparison.OrdinalIgnoreCase);

            var reader = new CardNotesStore();
            var notes = await reader.LoadAsync(projectRoot, "docs/dodalu/cards", created.Card.Id);
            Assert.Single(notes);
            Assert.Equal(added.Id, notes[0].Id);
            Assert.Equal("First update", notes[0].Text);
            Assert.Equal("2026-12-29T20:00:00.0000000Z", notes[0].CreatedUtc);

            var all = await reader.LoadAllAsync(projectRoot, "docs/dodalu/cards");
            Assert.True(all.ContainsKey(created.Card.Id));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Adding_a_note_leaves_summary_and_spec_unchanged()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var boardStore = new DodaluBoardStore();
            await boardStore.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            var created = await new CreateCardHandler(boardStore).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Spec card",
                    Stage = "to-do",
                    Summary = "Original summary"
                }),
                CancellationToken.None);

            var documents = new CardBackingDocumentService(boardStore);
            var spec = await documents.EnsureAndReadAsync(projectRoot, created.Card.Id);
            var specBefore = await File.ReadAllTextAsync(spec.AbsolutePath);
            var boardBefore = await File.ReadAllTextAsync(Path.Combine(projectRoot, "dodalu.json"));
            var summaryBefore = (await boardStore.LoadStateAsync(projectRoot))
                .Cards.Single(card => card.Id == created.Card.Id).Summary;

            await new AddCardNoteHandler(boardStore, new CardNotesStore()).Handle(
                new AddCardNoteRequest(projectRoot, created.Card.Id, "A later comment"),
                CancellationToken.None);

            var boardAfter = await boardStore.LoadStateAsync(projectRoot);
            var cardAfter = boardAfter.Cards.Single(card => card.Id == created.Card.Id);
            Assert.Equal(summaryBefore, cardAfter.Summary);
            Assert.Equal("Original summary", cardAfter.Summary);
            Assert.Equal(specBefore, await File.ReadAllTextAsync(spec.AbsolutePath));
            Assert.Equal(boardBefore, await File.ReadAllTextAsync(Path.Combine(projectRoot, "dodalu.json")));

            var listed = await new ListCardNotesHandler(boardStore, new CardNotesStore()).Handle(
                new ListCardNotesRequest(projectRoot, created.Card.Id),
                CancellationToken.None);
            Assert.Equal(1, listed.Count);
            Assert.Equal("A later comment", listed.Notes[0].Text);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Board_json_without_notes_fields_still_loads_when_sidecar_exists()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var boardStore = new DodaluBoardStore();
            await boardStore.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            var created = await new CreateCardHandler(boardStore).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Rollback",
                    Stage = "to-do"
                }),
                CancellationToken.None);

            await new CardNotesStore().AddAsync(
                projectRoot,
                "docs/dodalu/cards",
                created.Card.Id,
                "Sidecar only");

            var json = await File.ReadAllTextAsync(Path.Combine(projectRoot, "dodalu.json"));
            Assert.DoesNotContain("notes", json, StringComparison.OrdinalIgnoreCase);

            var reloaded = await new DodaluBoardStore().LoadStateAsync(projectRoot);
            Assert.Contains(reloaded.Cards, card => card.Id == created.Card.Id);
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Deleting_a_note_leaves_summary_spec_and_board_unchanged()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var boardStore = new DodaluBoardStore();
            var notesStore = new CardNotesStore();
            await boardStore.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            var created = await new CreateCardHandler(boardStore).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Spec card",
                    Stage = "to-do",
                    Summary = "Original summary"
                }),
                CancellationToken.None);

            var documents = new CardBackingDocumentService(boardStore);
            var spec = await documents.EnsureAndReadAsync(projectRoot, created.Card.Id);
            var added = await new AddCardNoteHandler(boardStore, notesStore).Handle(
                new AddCardNoteRequest(projectRoot, created.Card.Id, "Temporary"),
                CancellationToken.None);
            var specBefore = await File.ReadAllTextAsync(spec.AbsolutePath);
            var boardBefore = await File.ReadAllTextAsync(Path.Combine(projectRoot, "dodalu.json"));

            var deleted = await new DeleteCardNoteHandler(boardStore, notesStore).Handle(
                new DeleteCardNoteRequest(projectRoot, created.Card.Id, added.Note.Id),
                CancellationToken.None);

            Assert.True(deleted.Deleted);
            Assert.Empty(deleted.Notes);
            var cardAfter = (await boardStore.LoadStateAsync(projectRoot))
                .Cards.Single(card => card.Id == created.Card.Id);
            Assert.Equal("Original summary", cardAfter.Summary);
            Assert.Equal(specBefore, await File.ReadAllTextAsync(spec.AbsolutePath));
            Assert.Equal(boardBefore, await File.ReadAllTextAsync(Path.Combine(projectRoot, "dodalu.json")));
            Assert.False(File.Exists(CardNotesStore.GetNotesAbsolutePath(
                projectRoot,
                "docs/dodalu/cards",
                created.Card.Id)));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    [Fact]
    public async Task Deleting_a_card_removes_its_notes_sidecar()
    {
        var projectRoot = CreateTempProjectRoot();
        try
        {
            var boardStore = new DodaluBoardStore();
            var notesStore = new CardNotesStore();
            await boardStore.SaveStateAsync(projectRoot, DodaluState.CreateDefault());
            var created = await new CreateCardHandler(boardStore).Handle(
                new CreateCardRequest(projectRoot, new BoardCardInput
                {
                    Title = "Delete me",
                    Stage = "to-do"
                }),
                CancellationToken.None);

            await notesStore.AddAsync(projectRoot, "docs/dodalu/cards", created.Card.Id, "Gone soon");
            var path = CardNotesStore.GetNotesAbsolutePath(projectRoot, "docs/dodalu/cards", created.Card.Id);
            Assert.True(File.Exists(path));

            await new DeleteCardsHandler(boardStore, new DodaluWorkStore(), notesStore).Handle(
                new DeleteCardsRequest(projectRoot, [created.Card.Id]),
                CancellationToken.None);

            Assert.False(File.Exists(path));
        }
        finally
        {
            DeleteTempProjectRoot(projectRoot);
        }
    }

    private static string CreateTempProjectRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-notes-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteTempProjectRoot(string projectRoot)
    {
        try
        {
            if (Directory.Exists(projectRoot))
            {
                Directory.Delete(projectRoot, recursive: true);
            }
        }
        catch
        {
            // best-effort
        }
    }
}
