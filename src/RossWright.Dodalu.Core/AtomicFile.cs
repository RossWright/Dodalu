namespace RossWright.Dodalu.Core;

/// <summary>Shared write-temp-then-replace helper used by the content/look stores.</summary>
internal static class AtomicFile
{
    /// <summary>Returns false when <paramref name="bytes"/> already match the file.</summary>
    public static async Task<bool> WriteBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        if (File.Exists(path))
        {
            var existing = await File.ReadAllBytesAsync(path, cancellationToken);
            if (existing.AsSpan().SequenceEqual(bytes))
            {
                return false;
            }
        }

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken);
            if (File.Exists(path))
            {
                File.Replace(tempPath, path, null);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }

        return true;
    }

    public static FileStream OpenReadWithRetry(string path)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
            catch (IOException ex)
            {
                last = ex;
                Thread.Sleep(40);
            }
        }

        throw last ?? new IOException($"Could not open {path}.");
    }
}
