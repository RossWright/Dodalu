namespace RossWright.Dodalu.Core.Models;

/// <summary>
/// Per-card notes sidecar stored next to card specs. Older apps ignore these files.
/// </summary>
public sealed class CardNotesFile
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public string CardId { get; set; } = "";

    public List<CardNote> Notes { get; set; } = [];

    public static CardNotesFile CreateEmpty(string cardId) => new()
    {
        CardId = cardId.Trim()
    };
}

public sealed class CardNote
{
    public string Id { get; set; } = "";

    /// <summary>UTC timestamp in round-trip ISO-8601 form.</summary>
    public string CreatedUtc { get; set; } = "";

    public string Text { get; set; } = "";

    public CardNote Clone()
    {
        return new CardNote
        {
            Id = Id,
            CreatedUtc = CreatedUtc,
            Text = Text
        };
    }
}

public static class CardNotesRules
{
    public const int MaxTextLength = 4000;
    public const string FileSuffix = ".notes.json";

    public static string NewNoteId() => Guid.NewGuid().ToString("N");

    public static string NormalizeText(string? text)
    {
        var value = (text ?? "").Trim();
        if (value.Length == 0)
        {
            throw new ArgumentException("Note text is required.", nameof(text));
        }

        if (value.Length > MaxTextLength)
        {
            throw new ArgumentException(
                $"Note text must be {MaxTextLength} characters or fewer.",
                nameof(text));
        }

        return value;
    }

    public static IReadOnlyList<CardNote> OrderChronologically(IEnumerable<CardNote>? notes)
    {
        return (notes ?? [])
            .Where(note => note is not null && !string.IsNullOrWhiteSpace(note.Text))
            .OrderBy(note => note.CreatedUtc, StringComparer.Ordinal)
            .ThenBy(note => note.Id, StringComparer.Ordinal)
            .Select(note => note.Clone())
            .ToList();
    }
}
