using System.Text.Json;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

/// <summary>
/// Loads and saves per-card notes sidecars next to spec Markdown
/// (<c>docs/dodalu/cards/&lt;id&gt;.notes.json</c> by default).
/// </summary>
public sealed class CardNotesStore
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _json = DodaluJsonOptions.Create(indented: true);

    public static string GetNotesRelativePath(string? specDocumentsDirectory, string cardId)
    {
        var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(specDocumentsDirectory);
        var id = SanitizeCardId(cardId);
        return BackingDocumentConventions.NormalizePath($"{directory}/{id}{CardNotesRules.FileSuffix}");
    }

    public static string GetNotesAbsolutePath(
        string projectRoot,
        string? specDocumentsDirectory,
        string cardId)
    {
        var relative = GetNotesRelativePath(specDocumentsDirectory, cardId);
        return Path.GetFullPath(Path.Combine(projectRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
    }

    public async Task<IReadOnlyList<CardNote>> LoadAsync(
        string projectRoot,
        string? specDocumentsDirectory,
        string cardId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var file = await LoadUnlockedAsync(projectRoot, specDocumentsDirectory, cardId, cancellationToken);
            return CardNotesRules.OrderChronologically(file.Notes);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<CardNote>>> LoadAllAsync(
        string projectRoot,
        string? specDocumentsDirectory,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(specDocumentsDirectory);
            var absoluteDir = Path.GetFullPath(
                Path.Combine(projectRoot, directory.Replace('/', Path.DirectorySeparatorChar)));
            var result = new Dictionary<string, IReadOnlyList<CardNote>>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(absoluteDir))
            {
                return result;
            }

            foreach (var path in Directory.EnumerateFiles(absoluteDir, $"*{CardNotesRules.FileSuffix}"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = Path.GetFileName(path);
                if (string.IsNullOrWhiteSpace(name)
                    || !name.EndsWith(CardNotesRules.FileSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var cardId = name[..^CardNotesRules.FileSuffix.Length];
                if (string.IsNullOrWhiteSpace(cardId))
                {
                    continue;
                }

                var file = await ReadFileAsync(path, cardId, cancellationToken);
                var notes = CardNotesRules.OrderChronologically(file.Notes);
                if (notes.Count > 0)
                {
                    result[cardId] = notes;
                }
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<CardNote> AddAsync(
        string projectRoot,
        string? specDocumentsDirectory,
        string cardId,
        string text,
        DateTimeOffset? createdUtc = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = CardNotesRules.NormalizeText(text);
        var id = SanitizeCardId(cardId);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var file = await LoadUnlockedAsync(projectRoot, specDocumentsDirectory, id, cancellationToken);
            var note = new CardNote
            {
                Id = CardNotesRules.NewNoteId(),
                CreatedUtc = (createdUtc ?? DateTimeOffset.UtcNow).UtcDateTime.ToString("o"),
                Text = normalized
            };
            file.CardId = id;
            file.Notes.Add(note);
            await SaveUnlockedAsync(projectRoot, specDocumentsDirectory, file, cancellationToken);
            return note.Clone();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> DeleteAsync(
        string projectRoot,
        string? specDocumentsDirectory,
        string cardId,
        string noteId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(noteId);
        var id = SanitizeCardId(cardId);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var file = await LoadUnlockedAsync(projectRoot, specDocumentsDirectory, id, cancellationToken);
            var removed = file.Notes.RemoveAll(note =>
                string.Equals(note.Id, noteId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (removed == 0)
            {
                return false;
            }

            file.CardId = id;
            await SaveUnlockedAsync(projectRoot, specDocumentsDirectory, file, cancellationToken);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void DeleteCardNotes(string projectRoot, string? specDocumentsDirectory, string cardId)
    {
        if (string.IsNullOrWhiteSpace(projectRoot) || string.IsNullOrWhiteSpace(cardId))
        {
            return;
        }

        try
        {
            var path = GetNotesAbsolutePath(projectRoot, specDocumentsDirectory, cardId);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup, matching spec/attachment delete.
        }
    }

    private async Task<CardNotesFile> LoadUnlockedAsync(
        string projectRoot,
        string? specDocumentsDirectory,
        string cardId,
        CancellationToken cancellationToken)
    {
        var path = GetNotesAbsolutePath(projectRoot, specDocumentsDirectory, cardId);
        if (!File.Exists(path))
        {
            return CardNotesFile.CreateEmpty(cardId);
        }

        return await ReadFileAsync(path, cardId, cancellationToken);
    }

    private async Task<CardNotesFile> ReadFileAsync(
        string path,
        string cardId,
        CancellationToken cancellationToken)
    {
        await using var stream = AtomicFile.OpenReadWithRetry(path);
        var file = await JsonSerializer.DeserializeAsync<CardNotesFile>(stream, _json, cancellationToken)
            ?? CardNotesFile.CreateEmpty(cardId);
        return Normalize(file, cardId);
    }

    private async Task SaveUnlockedAsync(
        string projectRoot,
        string? specDocumentsDirectory,
        CardNotesFile file,
        CancellationToken cancellationToken)
    {
        var normalized = Normalize(file, file.CardId);
        var path = GetNotesAbsolutePath(projectRoot, specDocumentsDirectory, normalized.CardId);
        if (normalized.Notes.Count == 0)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return;
        }

        var bytes = JsonSerializer.SerializeToUtf8Bytes(normalized, _json);
        await AtomicFile.WriteBytesAsync(path, bytes, cancellationToken);
    }

    private static CardNotesFile Normalize(CardNotesFile file, string cardId)
    {
        file.SchemaVersion = CardNotesFile.CurrentSchemaVersion;
        file.CardId = string.IsNullOrWhiteSpace(file.CardId) ? cardId.Trim() : file.CardId.Trim();
        file.Notes ??= [];
        var notes = new List<CardNote>();
        foreach (var note in file.Notes)
        {
            if (note is null || string.IsNullOrWhiteSpace(note.Text))
            {
                continue;
            }

            var text = note.Text.Trim();
            if (text.Length > CardNotesRules.MaxTextLength)
            {
                text = text[..CardNotesRules.MaxTextLength];
            }

            notes.Add(new CardNote
            {
                Id = string.IsNullOrWhiteSpace(note.Id) ? CardNotesRules.NewNoteId() : note.Id.Trim(),
                CreatedUtc = string.IsNullOrWhiteSpace(note.CreatedUtc)
                    ? DateTimeOffset.UtcNow.UtcDateTime.ToString("o")
                    : note.CreatedUtc.Trim(),
                Text = text
            });
        }

        file.Notes = notes;
        return file;
    }

    private static string SanitizeCardId(string cardId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);
        var id = cardId.Trim();
        if (id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || id.Contains('/')
            || id.Contains('\\')
            || id.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Card id '{cardId}' is not a valid notes file name.", nameof(cardId));
        }

        return id;
    }
}
