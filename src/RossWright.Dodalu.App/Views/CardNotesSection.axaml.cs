using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class CardNotesSection : UserControl
{
    private readonly ScrollViewer _notesScroller;
    private readonly StackPanel _notesHost;
    private readonly TextBlock _emptyText;
    private readonly TextBox _noteBox;
    private readonly Button _addButton;
    private Func<string, Task<IReadOnlyList<CardNote>>>? _addNoteAsync;
    private bool _adding;

    public CardNotesSection()
    {
        InitializeComponent();
        _notesScroller = this.FindControl<ScrollViewer>("NotesScroller")!;
        _notesHost = this.FindControl<StackPanel>("NotesHost")!;
        _emptyText = this.FindControl<TextBlock>("EmptyText")!;
        _noteBox = this.FindControl<TextBox>("NoteBox")!;
        _addButton = this.FindControl<Button>("AddButton")!;
        _addButton.Click += async (_, _) => await AddAsync();
        _noteBox.KeyDown += async (_, args) =>
        {
            if (args.Key == Key.Enter && args.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                args.Handled = true;
                await AddAsync();
            }
        };
        PointerPressed += (_, args) => args.Handled = true;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    public void Configure(
        IEnumerable<CardNote>? notes,
        Func<string, Task<IReadOnlyList<CardNote>>> addNoteAsync)
    {
        _addNoteAsync = addNoteAsync;
        SetNotes(notes);
    }

    public void SetNotes(IEnumerable<CardNote>? notes)
    {
        _notesHost.Children.Clear();
        var ordered = CardNotesRules.OrderChronologically(notes);
        foreach (var note in ordered)
        {
            _notesHost.Children.Add(CreateNoteRow(note));
        }

        var hasNotes = ordered.Count > 0;
        _notesScroller.IsVisible = hasNotes;
        _emptyText.IsVisible = !hasNotes;
    }

    private async Task AddAsync()
    {
        if (_adding || _addNoteAsync is null)
        {
            return;
        }

        var text = _noteBox.Text ?? "";
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        _adding = true;
        _addButton.IsEnabled = false;
        try
        {
            var notes = await _addNoteAsync(text);
            _noteBox.Text = "";
            SetNotes(notes);
        }
        finally
        {
            _adding = false;
            _addButton.IsEnabled = true;
        }
    }

    private static Control CreateNoteRow(CardNote note)
    {
        var stamp = new TextBlock
        {
            Text = FormatTimestamp(note.CreatedUtc),
            FontSize = 11,
            Opacity = 0.75
        };
        var body = new TextBlock
        {
            Text = note.Text,
            TextWrapping = TextWrapping.Wrap
        };
        return new StackPanel
        {
            Spacing = 2,
            Children = { stamp, body }
        };
    }

    internal static string FormatTimestamp(string? createdUtc)
    {
        if (DateTimeOffset.TryParse(
                createdUtc,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed))
        {
            return parsed.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        }

        return createdUtc?.Trim() ?? "";
    }
}
