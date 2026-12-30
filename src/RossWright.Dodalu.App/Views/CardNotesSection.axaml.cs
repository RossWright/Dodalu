using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using RossWright;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class CardNotesSection : UserControl
{
    private readonly TextBlock _headerText;
    private readonly StackPanel _notesHost;
    private readonly TextBox _noteBox;
    private readonly Button _addButton;
    private Func<string, Task<IReadOnlyList<CardNote>>>? _addNoteAsync;
    private Func<string, Task<IReadOnlyList<CardNote>>>? _deleteNoteAsync;
    private bool _cardFaceMode;
    private bool _busy;

    public CardNotesSection()
    {
        InitializeComponent();
        _headerText = this.FindControl<TextBlock>("HeaderText")!;
        _notesHost = this.FindControl<StackPanel>("NotesHost")!;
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
        Func<string, Task<IReadOnlyList<CardNote>>> addNoteAsync,
        Func<string, Task<IReadOnlyList<CardNote>>>? deleteNoteAsync = null,
        bool cardFaceMode = false)
    {
        _addNoteAsync = addNoteAsync;
        _deleteNoteAsync = deleteNoteAsync;
        _cardFaceMode = cardFaceMode;
        _headerText.IsVisible = !cardFaceMode;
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
        _notesHost.IsVisible = hasNotes;
        if (_cardFaceMode)
        {
            IsVisible = true;
        }
    }

    public bool HasVisibleNotes => _notesHost.IsVisible && _notesHost.Children.Count > 0;

    private async Task AddAsync()
    {
        if (_busy || _addNoteAsync is null)
        {
            return;
        }

        var text = _noteBox.Text ?? "";
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        _busy = true;
        _addButton.IsEnabled = false;
        try
        {
            var notes = await _addNoteAsync(text);
            _noteBox.Text = "";
            SetNotes(notes);
        }
        finally
        {
            _busy = false;
            _addButton.IsEnabled = true;
        }
    }

    private async Task DeleteAsync(string noteId)
    {
        if (_busy || _deleteNoteAsync is null)
        {
            return;
        }

        _busy = true;
        try
        {
            SetNotes(await _deleteNoteAsync(noteId));
        }
        finally
        {
            _busy = false;
        }
    }

    private Control CreateNoteRow(CardNote note)
    {
        var when = new TextBlock
        {
            Text = FormatRelativeWhen(note.CreatedUtc),
            Opacity = 0.8,
            VerticalAlignment = VerticalAlignment.Top
        };
        ToolTip.SetTip(when, FormatExactWhen(note.CreatedUtc));

        var body = new TextBlock
        {
            Text = note.Text,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top
        };

        var line = new WrapPanel
        {
            Orientation = Orientation.Horizontal
        };
        when.Margin = new Thickness(0, 0, 6, 0);
        line.Children.Add(when);
        line.Children.Add(body);

        if (_deleteNoteAsync is null)
        {
            return line;
        }

        var delete = new Button
        {
            Content = "×",
            Width = 32,
            MinWidth = 32,
            Height = 32,
            Padding = new Thickness(0),
            FontSize = 18,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top
        };
        ToolTip.SetTip(delete, "Delete note");
        var noteId = note.Id;
        delete.Click += async (_, _) => await DeleteAsync(noteId);

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 6
        };
        Grid.SetColumn(line, 0);
        Grid.SetColumn(delete, 1);
        row.Children.Add(line);
        row.Children.Add(delete);
        return row;
    }

    internal static string FormatRelativeWhen(string? createdUtc)
    {
        if (!TryParseUtc(createdUtc, out var utc))
        {
            return createdUtc?.Trim() ?? "";
        }

        // MetalCore expects a UTC DateTime.
        return utc.UtcDateTime.ToRelativeTime();
    }

    internal static string FormatExactWhen(string? createdUtc)
    {
        if (!TryParseUtc(createdUtc, out var utc))
        {
            return createdUtc?.Trim() ?? "";
        }

        var local = utc.ToLocalTime();
        var time = local.ToString("h:mm", CultureInfo.CurrentCulture)
            + local.ToString("tt", CultureInfo.CurrentCulture).ToLowerInvariant();
        return $"{local.ToString("dddd MMMM d, yyyy", CultureInfo.CurrentCulture)} at {time}";
    }

    internal static string FormatNoteLine(CardNote note) =>
        $"{FormatRelativeWhen(note.CreatedUtc)} {note.Text}";

    private static bool TryParseUtc(string? createdUtc, out DateTimeOffset utc)
    {
        if (DateTimeOffset.TryParse(
                createdUtc,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out utc))
        {
            utc = utc.ToUniversalTime();
            return true;
        }

        utc = default;
        return false;
    }
}
