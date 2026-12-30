using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.LogicalTree;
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
        await Session.Dispatch<bool>(async () =>
        {
            var section = new CardNotesSection();
            section.Configure(
                [],
                _ => Task.FromResult<IReadOnlyList<CardNote>>([]),
                cardFaceMode: true);
            Show(section);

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
                TextOf(section));
            return true;
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task Card_face_lists_notes_with_metalcore_relative_time()
    {
        await Session.Dispatch<bool>(async () =>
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
            Show(section);

            Assert.True(section.HasVisibleNotes);
            var when = utc.UtcDateTime.ToRelativeTime();
            var texts = TextOf(section);
            Assert.Contains(when, texts);
            Assert.Contains("here is the note.", texts);
            Assert.False(section.FindControl<TextBlock>("HeaderText")!.IsVisible);

            var whenBlock = section.GetVisualDescendants()
                .OfType<TextBlock>()
                .Single(block => block.Text == when);
            var tip = ToolTip.GetTip(whenBlock)?.ToString();
            var local = utc.ToLocalTime();
            var expectedTip =
                $"{local:dddd MMMM d, yyyy} at {local:h:mm}{local.ToString("tt").ToLowerInvariant()}";
            Assert.Equal(expectedTip, tip);
            return true;
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task Adding_a_note_updates_the_list_immediately()
    {
        await Session.Dispatch<bool>(async () =>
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
            Show(section);

            var box = section.FindControl<TextBox>("NoteBox");
            var add = section.FindControl<Button>("AddButton");
            Assert.NotNull(box);
            Assert.NotNull(add);
            box!.Text = "Just added";
            add!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(20);
            Assert.Contains("Just added", TextOf(section));
            return true;
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task Editor_mode_can_delete_a_note()
    {
        await Session.Dispatch<bool>(async () =>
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
            Show(section);

            var deleteButtons = section.GetVisualDescendants()
                .OfType<Button>()
                .Where(button => Equals(button.Content, "×"))
                .ToList();
            Assert.Equal(2, deleteButtons.Count);
            deleteButtons[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(20);
            Assert.DoesNotContain("Delete me", TextOf(section));
            Assert.Contains("Keep me", TextOf(section));
            return true;
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task SetNotes_shows_a_newly_added_note_without_reconfigure()
    {
        await Session.Dispatch<bool>(async () =>
        {
            var section = new CardNotesSection();
            section.Configure(
                [],
                _ => Task.FromResult<IReadOnlyList<CardNote>>([]),
                cardFaceMode: true);
            Show(section);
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
            Assert.Contains("Appeared immediately", TextOf(section));
            return true;
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task Expanded_card_lists_notes_under_the_summary()
    {
        await Session.Dispatch<bool>(async () =>
        {
            var utc = DateTimeOffset.UtcNow.AddMinutes(-41);
            var state = DodaluState.CreateDefault();
            state.Cards.Add(new CardRecord
            {
                Id = "00129",
                Title = "Ubuntu App Center listing",
                Parent = CardParent.ForStage("doing"),
                Index = 10,
                Summary = "Finish the store listing."
            });

            var dashboard = new DashboardView();
            dashboard.AddCardNoteAsync = (_, _) => Task.FromResult<IReadOnlyList<CardNote>>([]);
            dashboard.SetBoard("/tmp/dodalu-notes-test", state);
            var window = Show(dashboard);
            dashboard.SelectCreatedCard("00129");
            window.UpdateLayout();

            var emptyCard = dashboard.FindCardControl("00129");
            Assert.NotNull(emptyCard);
            var emptyNotes = emptyCard!.GetVisualDescendants().OfType<CardNotesSection>().Single();
            Assert.False(emptyNotes.HasVisibleNotes);
            Assert.Equal("+", emptyNotes.FindControl<Button>("AddButton")!.Content);

            dashboard.SetCardNotes(
                new Dictionary<string, IReadOnlyList<CardNote>>(StringComparer.OrdinalIgnoreCase)
                {
                    ["00129"] =
                    [
                        new CardNote
                        {
                            Id = "n1",
                            CreatedUtc = utc.UtcDateTime.ToString("o"),
                            Text = "Here is a test note"
                        },
                        new CardNote
                        {
                            Id = "n2",
                            CreatedUtc = utc.AddMinutes(6).UtcDateTime.ToString("o"),
                            Text = "Another note"
                        }
                    ]
                });
            window.UpdateLayout();

            var card = dashboard.FindCardControl("00129");
            Assert.NotNull(card);
            var notes = card!.GetVisualDescendants().OfType<CardNotesSection>().Single();
            Assert.True(notes.HasVisibleNotes);
            Assert.Equal(new Thickness(0, 8, 0, 0), notes.Margin);
            Assert.False(notes.FindControl<TextBlock>("HeaderText")!.IsVisible);

            var host = notes.FindControl<StackPanel>("NotesHost");
            Assert.NotNull(host);
            var noteTexts = host!.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Contains("Here is a test note", noteTexts);
            Assert.Contains("Another note", noteTexts);
            Assert.Contains(utc.UtcDateTime.ToRelativeTime(), noteTexts);
            return true;
        },
            CancellationToken.None);
    }

    [Fact]
    public async Task Editor_delete_button_matches_clear_spec_button()
    {
        await Session.Dispatch<bool>(async () =>
        {
            var section = new CardNotesSection();
            section.Configure(
                [
                    new CardNote
                    {
                        Id = "n1",
                        CreatedUtc = DateTimeOffset.UtcNow.UtcDateTime.ToString("o"),
                        Text = "Delete me"
                    }
                ],
                _ => Task.FromResult<IReadOnlyList<CardNote>>([]),
                _ => Task.FromResult<IReadOnlyList<CardNote>>([]));
            Show(section);

            var delete = section.GetVisualDescendants()
                .OfType<Button>()
                .Single(button => Equals(button.Content, "×"));
            Assert.Equal(32, delete.Width);
            Assert.Equal(32, delete.Height);
            Assert.Equal(32, delete.MinWidth);
            Assert.Equal(new Thickness(0), delete.Padding);
            Assert.Equal(18, delete.FontSize);
            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Center, delete.HorizontalContentAlignment);
            Assert.Equal(Avalonia.Layout.VerticalAlignment.Center, delete.VerticalContentAlignment);
            return true;
        },
            CancellationToken.None);
    }

    private static Window Show(Control content)
    {
        var window = new Window
        {
            Width = 960,
            Height = 720,
            Content = content
        };
        window.Show();
        return window;
    }

    private static List<string?> TextOf(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
}
