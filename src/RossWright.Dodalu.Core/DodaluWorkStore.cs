using System.Text.Json;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

/// <summary>Loads/saves project-root <c>dodalu.work.json</c>.</summary>
public sealed class DodaluWorkStore
{
    public const string WorkFileName = "dodalu.work.json";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _json = DodaluJsonOptions.Create(indented: true);

    /// <summary>Pre-change work JSON, invoked from <see cref="UpdateAsync{T}"/> when the file changes.</summary>
    public Action<string, byte[]>? BeforeUpdate { get; set; }

    public string GetWorkPath(string projectRoot) => Path.Combine(projectRoot, WorkFileName);

    public async Task<DodaluWorkFile> LoadAsync(string projectRoot, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await LoadUnlockedAsync(projectRoot, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(
        string projectRoot,
        DodaluWorkFile file,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await SaveUnlockedAsync(projectRoot, Normalize(file), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<T> UpdateAsync<T>(
        string projectRoot,
        Func<DodaluWorkFile, T> mutate,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var file = await LoadUnlockedAsync(projectRoot, cancellationToken);
            var before = JsonSerializer.SerializeToUtf8Bytes(file, _json);
            var result = mutate(file);
            var after = JsonSerializer.SerializeToUtf8Bytes(Normalize(file), _json);
            if (before.AsSpan().SequenceEqual(after))
            {
                return result;
            }

            BeforeUpdate?.Invoke(projectRoot, before);
            await SaveUnlockedAsync(projectRoot, Normalize(file), cancellationToken);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<DodaluWorkFile> LoadUnlockedAsync(string projectRoot, CancellationToken cancellationToken)
    {
        var path = GetWorkPath(projectRoot);
        if (!File.Exists(path))
        {
            return DodaluWorkFile.CreateEmpty();
        }

        await using var stream = AtomicFile.OpenReadWithRetry(path);
        var file = await JsonSerializer.DeserializeAsync<DodaluWorkFile>(stream, _json, cancellationToken)
            ?? DodaluWorkFile.CreateEmpty();
        return Normalize(file);
    }

    private async Task SaveUnlockedAsync(
        string projectRoot,
        DodaluWorkFile file,
        CancellationToken cancellationToken)
    {
        var path = GetWorkPath(projectRoot);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(file, _json);
        if (File.Exists(path))
        {
            var existing = await File.ReadAllBytesAsync(path, cancellationToken);
            if (existing.AsSpan().SequenceEqual(bytes))
            {
                return;
            }
        }

        await AtomicFile.WriteBytesAsync(path, bytes, cancellationToken);
    }

    internal static DodaluWorkFile Normalize(DodaluWorkFile file)
    {
        file.SchemaVersion = DodaluWorkFile.CurrentSchemaVersion;
        file.Cards ??= new Dictionary<string, CardWorkLog>(StringComparer.OrdinalIgnoreCase);

        var normalized = new Dictionary<string, CardWorkLog>(StringComparer.OrdinalIgnoreCase);
        foreach (var (cardId, log) in file.Cards)
        {
            if (string.IsNullOrWhiteSpace(cardId) || log is null)
            {
                continue;
            }

            var id = cardId.Trim();
            var next = new CardWorkLog
            {
                InitialEstimate = log.InitialEstimate is { } estimate
                    ? EffortFormat.Normalize(estimate)
                    : null,
                Entries = []
            };

            foreach (var entry in log.Entries ?? [])
            {
                if (entry is null || !CardWorkRules.TryParseDate(entry.Date, out _))
                {
                    continue;
                }

                string? time = null;
                if (!string.IsNullOrWhiteSpace(entry.Time))
                {
                    if (!CardWorkRules.TryParseTime(entry.Time, out var parsedTime))
                    {
                        continue;
                    }

                    time = CardWorkRules.FormatTime(parsedTime);
                }

                next.Entries.Add(new WorkEntry
                {
                    Id = string.IsNullOrWhiteSpace(entry.Id) ? CardWorkRules.NewEntryId() : entry.Id.Trim(),
                    Date = entry.Date.Trim(),
                    Time = time,
                    Spent = EffortFormat.Normalize(entry.Spent < 0 ? 0 : entry.Spent),
                    Remaining = EffortFormat.Normalize(entry.Remaining < 0 ? 0 : entry.Remaining)
                });
            }

            if (next.InitialEstimate is null && next.Entries.Count == 0)
            {
                continue;
            }

            normalized[id] = next;
        }

        file.Cards = normalized;
        return file;
    }
}
