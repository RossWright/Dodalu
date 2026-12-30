using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RossWright;
using RossWright.Dodalu.App.Views;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class CardNotesDisplayTests
{
    private static HeadlessUnitTestSession Session => CardSummaryMarkdownTests.Session;

    [Fact]
    public async Task Card_face_hides_header_and_empty_notes_list()
    {
        await Session.Dispatch(async () =>
        {
            var section = new CardNotesSection();
            section.Configure(
                [],
                _ => Task.FromResult<IReadOnlyList<CardNote>>([]),
                cardFaceMode: true);

            var header = section.FindControl<TextBlock>("HeaderText");
            var host = section.FindControl<StackPanel>("NotesHost");
            var add = section.FindControl<Button>("AddButton");
            Assert.NotNull(header);
            Assert.NotNull(host);
            Assert.NotNull(add);
            Assert.False(header!.IsVisible);
            Assert.False(host!.IsVisible);
            Assert.False(section.HasVisibleNotes);
            Assert.Equal("+", add!.Content);
            Assert.DoesNotContain(
                "No notes yet.",
                section.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));
            await Task.CompletedTask;
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task Card_face_lists_notes_with_metalcore_relative_time()
    {
        await Session.Dispatch(async () =>
        {
            var utc = DateTimeOffset.UtcNow.AddMinutes(-5);
            var section = new CardNotesSection();
            section.Configure(
                [
                    new CardNote
                    {
                        Id = "n1",
                        CreatedUtc = utc.UtcDateTime.ToString("o"),
                        Text = "here is the note."
                    }
                ],
                _ => Task.FromResult<IReadOnlyList<CardNote>>([]),
                cardFaceMode: true);

            Assert.True(section.HasVisibleNotes);
            var when = utc.UtcDateTime.ToRelativeTime();
            var texts = section.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Contains(when, texts);
            Assert.Contains("here is the note.", texts);
            Assert.DoesNotContain("Notes", texts);

            var whenBlock = section.GetVisualDescendants()
                .OfType<TextBlock>()
                .Single(block => block.Text == when);
            var tip = ToolTip.GetTip(whenBlock)?.ToString();
            var local = utc.ToLocalTime();
            var expectedTip =
                $"{local:dddd MMMM d, yyyy} at {local:h:mm}{local.ToString("tt").ToLowerInvariant()}";
            Assert.Equal(expectedTip, tip);
            await Task.CompletedTask;
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task Adding_a_note_updates_the_list_immediately()
    {
        await Session.Dispatch(async () =>
        {
            var notes = new List<CardNote>();
            var section = new CardNotesSection();
            section.Configure(
                notes,
                text =>
                {
                    notes.Add(new CardNote
                    {
                        Id = "n1",
                        CreatedUtc = DateTimeOffset.UtcNow.UtcDateTime.ToString("o"),
                        Text = text
                    });
                    return Task.FromResult<IReadOnlyList<CardNote>>(notes);
                });

            var box = section.FindControl<TextBox>("NoteBox");
            var add = section.FindControl<Button>("AddButton");
            Assert.NotNull(box);
            Assert.NotNull(add);
            box!.Text = "Just added";
            add!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(20);
            Assert.Contains(
                "Just added",
                section.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task Editor_mode_can_delete_a_note()
    {
        await Session.Dispatch(async () =>
        {
            var remaining = new List<CardNote>
            {
                new()
                {
                    Id = "keep",
                    CreatedUtc = DateTimeOffset.UtcNow.UtcDateTime.ToString("o"),
                    Text = "Keep me"
                }
            };
            var section = new CardNotesSection();
            section.Configure(
                [
                    remaining[0],
                    new CardNote
                    {
                        Id = "gone",
                        CreatedUtc = DateTimeOffset.UtcNow.UtcDateTime.ToString("o"),
                        Text = "Delete me"
                    }
                ],
                _ => Task.FromResult<IReadOnlyList<CardNote>>(remaining),
                noteId =>
                {
                    remaining.RemoveAll(note => note.Id == noteId);
                    return Task.FromResult<IReadOnlyList<CardNote>>(remaining);
                });

            var deleteButtons = section.GetVisualDescendants()
                .OfType<Button>()
                .Where(button => Equals(button.Content, "×"))
                .ToList();
            Assert.Equal(2, deleteButtons.Count);
            deleteButtons[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(20);
            Assert.DoesNotContain(
                "Delete me",
                section.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));
            Assert.Contains(
                "Keep me",
                section.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task SetNotes_shows_a_newly_added_note_without_reconfigure()
    {
        await Session.Dispatch(async () =>
        {
            var section = new CardNotesSection();
            section.Configure(
                [],
                _ => Task.FromResult<IReadOnlyList<CardNote>>([]),
                cardFaceMode: true);
            Assert.False(section.HasVisibleNotes);

            section.SetNotes(
            [
                new CardNote
                {
                    Id = "n1",
                    CreatedUtc = DateTimeOffset.UtcNow.UtcDateTime.ToString("o"),
                    Text = "Appeared immediately"
                }
            ]);

            Assert.True(section.HasVisibleNotes);
            Assert.Contains(
                "Appeared immediately",
                section.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));
            await Task.CompletedTask;
        },
            CancellationToken.None);
    }
}
