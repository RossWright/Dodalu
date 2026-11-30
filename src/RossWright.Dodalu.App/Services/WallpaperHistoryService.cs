using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Machine-wide wallpaper history: images kept on any board, with last-used mode.
/// Files live under <c>%LocalAppData%\Dodalu\wallpapers\</c>.
/// </summary>
public sealed class WallpaperHistoryService
{
    public const int MaxRecent = 5;
    public const string DefaultEntryId = "__default__";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly object _gate = new();
    private readonly string _root;

    public WallpaperHistoryService()
        : this(DodaluLocalState.Root)
    {
    }

    public WallpaperHistoryService(string localStateRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localStateRoot);
        _root = localStateRoot;
    }

    public string HistoryDirectory => Path.Combine(_root, "wallpapers");

    public string IndexPath => Path.Combine(HistoryDirectory, "history.json");

    public IReadOnlyList<WallpaperHistoryEntry> GetRecent()
    {
        lock (_gate)
        {
            var state = LoadUnlocked();
            PruneMissingFiles(state);
            return state.Entries
                .OrderByDescending(entry => entry.LastUsedUtc)
                .Take(MaxRecent)
                .Select(Clone)
                .ToList();
        }
    }

    public string GetDefaultMode()
    {
        lock (_gate)
        {
            return WallpaperModes.Normalize(LoadUnlocked().DefaultMode);
        }
    }

    public void SetDefaultMode(string mode)
    {
        lock (_gate)
        {
            var state = LoadUnlocked();
            state.DefaultMode = WallpaperModes.Normalize(mode);
            SaveUnlocked(state);
        }
    }

    public string? ResolveAbsolutePath(string entryId)
    {
        if (string.IsNullOrWhiteSpace(entryId)
            || string.Equals(entryId, DefaultEntryId, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        lock (_gate)
        {
            var state = LoadUnlocked();
            var entry = state.Entries.FirstOrDefault(item =>
                string.Equals(item.Id, entryId, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                return null;
            }

            var path = Path.Combine(HistoryDirectory, entry.FileName);
            return File.Exists(path) ? path : null;
        }
    }

    public string? FindIdForFile(string absolutePath)
    {
        if (string.IsNullOrWhiteSpace(absolutePath) || !File.Exists(absolutePath))
        {
            return null;
        }

        var hash = ComputeContentId(absolutePath);
        lock (_gate)
        {
            var state = LoadUnlocked();
            return state.Entries.Any(entry =>
                string.Equals(entry.Id, hash, StringComparison.OrdinalIgnoreCase))
                ? hash
                : null;
        }
    }

    /// <summary>
    /// Copies <paramref name="sourcePath"/> into history (deduped by content) and
    /// records/updates <paramref name="mode"/>. Returns the history entry id.
    /// </summary>
    public async Task<WallpaperHistoryEntry> RememberAsync(string sourcePath, string mode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("Wallpaper source file was not found.", sourcePath);
        }

        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".png";
        }

        var id = ComputeContentId(sourcePath);
        var fileName = id + extension;
        Directory.CreateDirectory(HistoryDirectory);
        var destination = Path.Combine(HistoryDirectory, fileName);
        if (!File.Exists(destination))
        {
            await using var source = File.OpenRead(sourcePath);
            await using var target = File.Create(destination);
            await source.CopyToAsync(target);
        }

        lock (_gate)
        {
            var state = LoadUnlocked();
            var existing = state.Entries.FirstOrDefault(entry =>
                string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                existing = new WallpaperHistoryEntry
                {
                    Id = id,
                    FileName = fileName
                };
                state.Entries.Add(existing);
            }

            existing.FileName = fileName;
            existing.Mode = WallpaperModes.Normalize(mode);
            existing.LastUsedUtc = DateTimeOffset.UtcNow;
            TrimUnlocked(state);
            SaveUnlocked(state);
            return Clone(existing);
        }
    }

    public void TouchMode(string entryId, string mode)
    {
        if (string.Equals(entryId, DefaultEntryId, StringComparison.OrdinalIgnoreCase))
        {
            SetDefaultMode(mode);
            return;
        }

        lock (_gate)
        {
            var state = LoadUnlocked();
            var existing = state.Entries.FirstOrDefault(entry =>
                string.Equals(entry.Id, entryId, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                return;
            }

            existing.Mode = WallpaperModes.Normalize(mode);
            existing.LastUsedUtc = DateTimeOffset.UtcNow;
            TrimUnlocked(state);
            SaveUnlocked(state);
        }
    }

    public string GetMode(string entryId)
    {
        if (string.Equals(entryId, DefaultEntryId, StringComparison.OrdinalIgnoreCase))
        {
            return GetDefaultMode();
        }

        lock (_gate)
        {
            var state = LoadUnlocked();
            var existing = state.Entries.FirstOrDefault(entry =>
                string.Equals(entry.Id, entryId, StringComparison.OrdinalIgnoreCase));
            return WallpaperModes.Normalize(existing?.Mode);
        }
    }

    private void TrimUnlocked(WallpaperHistoryState state)
    {
        PruneMissingFiles(state);
        foreach (var stale in state.Entries
                     .OrderByDescending(entry => entry.LastUsedUtc)
                     .Skip(MaxRecent)
                     .ToList())
        {
            state.Entries.Remove(stale);
        }
    }

    private void PruneMissingFiles(WallpaperHistoryState state)
    {
        foreach (var missing in state.Entries
                     .Where(entry => !File.Exists(Path.Combine(HistoryDirectory, entry.FileName)))
                     .ToList())
        {
            state.Entries.Remove(missing);
        }
    }

    private WallpaperHistoryState LoadUnlocked()
    {
        try
        {
            if (!File.Exists(IndexPath))
            {
                return new WallpaperHistoryState();
            }

            var json = File.ReadAllText(IndexPath);
            return JsonSerializer.Deserialize<WallpaperHistoryState>(json, JsonOptions)
                   ?? new WallpaperHistoryState();
        }
        catch
        {
            return new WallpaperHistoryState();
        }
    }

    private void SaveUnlocked(WallpaperHistoryState state)
    {
        Directory.CreateDirectory(HistoryDirectory);
        var json = JsonSerializer.Serialize(state, JsonOptions);
        var temp = IndexPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, IndexPath, overwrite: true);
    }

    private static WallpaperHistoryEntry Clone(WallpaperHistoryEntry entry) =>
        new()
        {
            Id = entry.Id,
            FileName = entry.FileName,
            Mode = entry.Mode,
            LastUsedUtc = entry.LastUsedUtc
        };

    private static string ComputeContentId(string path)
    {
        using var stream = File.OpenRead(path);
        var hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash.AsSpan(0, 8)).ToLowerInvariant();
    }
}

public sealed class WallpaperHistoryEntry
{
    public string Id { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Mode { get; set; } = WallpaperModes.Fit;
    public DateTimeOffset LastUsedUtc { get; set; }
}

internal sealed class WallpaperHistoryState
{
    public string DefaultMode { get; set; } = WallpaperModes.Tile;
    public List<WallpaperHistoryEntry> Entries { get; set; } = [];
}
