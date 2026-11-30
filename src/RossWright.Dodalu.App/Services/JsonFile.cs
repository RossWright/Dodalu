using System.Collections.Concurrent;
using System.Text.Json;

namespace RossWright.Dodalu.App.Services;

internal static class JsonFile
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> WriteLocks = new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static async Task<T?> ReadAsync<T>(string path)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, Options);
    }

    /// <summary>Writes JSON only when the serialized payload differs from the existing file.</summary>
    public static Task WriteAsync<T>(string path, T value) =>
        WriteCoreAsync(path, value, onlyIfChanged: true);

    /// <summary>
    /// Writes JSON only when the serialized payload differs from the existing file.
    /// </summary>
    /// <returns>True when a write occurred.</returns>
    public static Task<bool> WriteIfChangedAsync<T>(string path, T value) =>
        WriteCoreAsync(path, value, onlyIfChanged: true);

    private static async Task<bool> WriteCoreAsync<T>(string path, T value, bool onlyIfChanged)
    {
        var fullPath = Path.GetFullPath(path);
        var gate = WriteLocks.GetOrAdd(fullPath, _ => new SemaphoreSlim(1, 1));

        await gate.WaitAsync();
        try
        {
            var nextBytes = JsonSerializer.SerializeToUtf8Bytes(value, Options);
            if (onlyIfChanged && File.Exists(fullPath))
            {
                var existing = await File.ReadAllBytesAsync(fullPath);
                if (existing.AsSpan().SequenceEqual(nextBytes))
                {
                    return false;
                }
            }

            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                await File.WriteAllBytesAsync(tempPath, nextBytes);

                if (File.Exists(fullPath))
                {
                    File.Replace(tempPath, fullPath, null);
                }
                else
                {
                    File.Move(tempPath, fullPath);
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
        finally
        {
            gate.Release();
        }
    }
}
