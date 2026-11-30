using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Snapshot of a card backing Markdown file for board undo/redo.
/// </summary>
public sealed record BackingFileSnapshot(string RelativePath, byte[] Utf8Bytes)
{
    /// <summary>Skip staging files larger than this (memory guard).</summary>
    public const int MaxBytes = 2 * 1024 * 1024;
}

public static class BackingFileSnapshots
{
    public static BackingFileSnapshot? TryRead(string projectRoot, string? relativePath)
    {
        if (!TryResolveUnderProject(projectRoot, relativePath, out var normalized, out var absolute)
            || !File.Exists(absolute))
        {
            return null;
        }

        try
        {
            var info = new FileInfo(absolute);
            if (info.Length <= 0 || info.Length > BackingFileSnapshot.MaxBytes)
            {
                return null;
            }

            return new BackingFileSnapshot(normalized, File.ReadAllBytes(absolute));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Captures on-disk backing files referenced by <paramref name="state"/> (for the
    /// opposite undo/redo stack entry when applying a snapshot).
    /// </summary>
    public static IReadOnlyList<BackingFileSnapshot> CaptureForState(string projectRoot, DodaluState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (string.IsNullOrWhiteSpace(projectRoot) || state.Cards.Count == 0)
        {
            return [];
        }

        var byPath = new Dictionary<string, BackingFileSnapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in state.Cards)
        {
            var snap = TryRead(projectRoot, card.BackingDoc);
            if (snap is not null)
            {
                byPath[snap.RelativePath] = snap;
            }
        }

        return byPath.Values.ToList();
    }

    public static void RestoreAll(string projectRoot, IReadOnlyList<BackingFileSnapshot> files)
    {
        if (files.Count == 0 || string.IsNullOrWhiteSpace(projectRoot))
        {
            return;
        }

        foreach (var file in files)
        {
            RestoreOne(projectRoot, file);
        }
    }

    public static void RestoreOne(string projectRoot, BackingFileSnapshot file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!TryResolveUnderProject(projectRoot, file.RelativePath, out _, out var absolute))
        {
            return;
        }

        try
        {
            var directory = Path.GetDirectoryName(absolute);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(absolute, file.Utf8Bytes);
        }
        catch
        {
            // Best-effort: board JSON is already restored; missing file is still better than failing undo.
        }
    }

    /// <summary>
    /// Reads the file for undo staging (when requested), then deletes it when present.
    /// </summary>
    public static BackingFileSnapshot? DeleteAndCapture(string projectRoot, string? backingDoc)
    {
        var snapshot = TryRead(projectRoot, backingDoc);
        Delete(projectRoot, backingDoc);
        return snapshot;
    }

    public static void Delete(string projectRoot, string? backingDoc)
    {
        if (!TryResolveUnderProject(projectRoot, backingDoc, out _, out var absolute)
            || !File.Exists(absolute))
        {
            return;
        }

        try
        {
            File.Delete(absolute);
        }
        catch
        {
            // Best-effort delete (same as prior behavior).
        }
    }

    public static IReadOnlyList<BackingFileSnapshot> Merge(
        IReadOnlyList<BackingFileSnapshot>? existing,
        IEnumerable<BackingFileSnapshot>? incoming)
    {
        var byPath = new Dictionary<string, BackingFileSnapshot>(StringComparer.OrdinalIgnoreCase);
        if (existing is not null)
        {
            foreach (var file in existing)
            {
                byPath[file.RelativePath] = file;
            }
        }

        if (incoming is not null)
        {
            foreach (var file in incoming)
            {
                byPath[file.RelativePath] = file;
            }
        }

        return byPath.Count == 0 ? [] : byPath.Values.ToList();
    }

    private static bool TryResolveUnderProject(
        string projectRoot,
        string? relativePath,
        out string normalized,
        out string absolute)
    {
        normalized = "";
        absolute = "";
        if (string.IsNullOrWhiteSpace(projectRoot)
            || !BackingDocumentConventions.IsVersionedMarkdownPath(relativePath))
        {
            return false;
        }

        normalized = BackingDocumentConventions.NormalizePath(relativePath!);
        var rootFull = Path.GetFullPath(projectRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        absolute = Path.GetFullPath(Path.Combine(
            rootFull,
            normalized.Replace('/', Path.DirectorySeparatorChar)));
        var rootPrefix = rootFull + Path.DirectorySeparatorChar;
        return absolute.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
            || string.Equals(absolute, rootFull, StringComparison.OrdinalIgnoreCase);
    }
}
