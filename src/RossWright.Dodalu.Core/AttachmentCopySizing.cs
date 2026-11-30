namespace RossWright.Dodalu.Core;

/// <summary>Sizing helpers for attachment copy confirmation.</summary>
public static class AttachmentCopySizing
{
    public sealed record Entry(string AbsolutePath, string DisplayName, long Bytes);

    public static IReadOnlyList<string> PathsNeedingCopy(
        string projectRoot,
        IEnumerable<string> absolutePaths)
    {
        var result = new List<string>();
        foreach (var path in absolutePaths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            string full;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch
            {
                continue;
            }

            if (!File.Exists(full) && !Directory.Exists(full))
            {
                continue;
            }

            if (CardAttachmentService.TryGetProjectRelativePath(projectRoot, full, out _))
            {
                continue;
            }

            result.Add(full);
        }

        return result
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<Entry> Measure(IEnumerable<string> absolutePaths)
    {
        var entries = new List<Entry>();
        foreach (var path in absolutePaths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            string full;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch
            {
                continue;
            }

            var name = Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(name))
            {
                name = full;
            }

            entries.Add(new Entry(full, name, MeasureBytes(full)));
        }

        return entries;
    }

    public static long MeasureBytes(string absolutePath)
    {
        try
        {
            if (File.Exists(absolutePath))
            {
                return new FileInfo(absolutePath).Length;
            }

            if (!Directory.Exists(absolutePath))
            {
                return 0;
            }

            long total = 0;
            foreach (var file in Directory.EnumerateFiles(absolutePath, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch
                {
                    // Skip unreadable files inside the folder.
                }
            }

            return total;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Formats bytes as compact megabytes for copy prompts (e.g. "1.2 MB").</summary>
    public static string FormatMegabytes(long bytes)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        var mb = bytes / (1024.0 * 1024.0);
        if (mb < 0.1 && bytes > 0)
        {
            return "< 0.1 MB";
        }

        if (mb < 10)
        {
            return $"{mb:0.0} MB";
        }

        return $"{mb:0} MB";
    }
}
