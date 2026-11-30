using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RossWright.Dodalu.Core;

/// <summary>
/// Multi-instance open-project catalog under LocalAppData\Dodalu\project-catalog.json.
/// MCP tools address projects by explicit projectRoot; this catalog is discovery only.
/// </summary>
public sealed class DodaluProjectCatalog
{
    public static readonly TimeSpan DefaultStaleThreshold = TimeSpan.FromMinutes(2);

    private const int MaxFileAttempts = 12;
    private static readonly TimeSpan FileRetryDelay = TimeSpan.FromMilliseconds(75);
    private static readonly TimeSpan CatalogLockTimeout = TimeSpan.FromSeconds(5);

    private readonly string _catalogPath;
    private readonly TimeSpan _staleThreshold;

    public DodaluProjectCatalog()
        : this(DefaultCatalogPath, DefaultStaleThreshold)
    {
    }

    public DodaluProjectCatalog(string catalogPath, TimeSpan? staleThreshold = null)
    {
        _catalogPath = catalogPath;
        _staleThreshold = staleThreshold ?? DefaultStaleThreshold;
    }

    public static string DefaultCatalogPath => DodaluLocalState.ProjectCatalogPath;

    public string CatalogPath => _catalogPath;

    public async Task RegisterAsync(
        string instanceId,
        string projectRoot,
        string? displayName = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);

        var fullPath = Path.GetFullPath(projectRoot);
        var name = string.IsNullOrWhiteSpace(displayName)
            ? new DirectoryInfo(fullPath).Name
            : displayName.Trim();

        await WithCatalogLockAsync(async () =>
        {
            var state = await ReadAsync(cancellationToken);
            state.Entries.RemoveAll(entry =>
                string.Equals(entry.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase));
            state.Entries.Add(new DodaluOpenProjectEntry
            {
                InstanceId = instanceId,
                ProjectRoot = fullPath,
                DisplayName = name,
                LastHeartbeatUtc = DateTimeOffset.UtcNow
            });
            await WriteAsync(state, cancellationToken);
        }, cancellationToken);
    }

    public async Task HeartbeatAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

        await WithCatalogLockAsync(async () =>
        {
            var state = await ReadAsync(cancellationToken);
            var entry = state.Entries.FirstOrDefault(candidate =>
                string.Equals(candidate.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                return;
            }

            entry.LastHeartbeatUtc = DateTimeOffset.UtcNow;
            await WriteAsync(state, cancellationToken);
        }, cancellationToken);
    }

    public async Task UnregisterAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

        await WithCatalogLockAsync(async () =>
        {
            var state = await ReadAsync(cancellationToken);
            var removed = state.Entries.RemoveAll(entry =>
                string.Equals(entry.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase));
            if (removed > 0)
            {
                await WriteAsync(state, cancellationToken);
            }
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<DodaluOpenProjectInfo>> ListOpenProjectsAsync(
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var state = await ReadAsync(cancellationToken);
        return state.Entries
            .Where(entry => now - entry.LastHeartbeatUtc <= _staleThreshold)
            .OrderBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.ProjectRoot, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new DodaluOpenProjectInfo(
                entry.InstanceId,
                entry.ProjectRoot,
                entry.DisplayName,
                entry.LastHeartbeatUtc))
            .ToList();
    }

    private async Task<DodaluProjectCatalogState> ReadAsync(CancellationToken cancellationToken)
    {
        return await RetryFileOperationAsync(async () =>
        {
            if (!File.Exists(_catalogPath))
            {
                return new DodaluProjectCatalogState();
            }

            await using var stream = new FileStream(
                _catalogPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return await JsonSerializer.DeserializeAsync<DodaluProjectCatalogState>(stream, JsonOptions, cancellationToken)
                ?? new DodaluProjectCatalogState();
        }, cancellationToken);
    }

    private async Task WriteAsync(DodaluProjectCatalogState state, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_catalogPath)!);
        var tempPath = $"{_catalogPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, state, JsonOptions, cancellationToken);
            }

            await RetryFileOperationAsync(() =>
            {
                if (File.Exists(_catalogPath))
                {
                    File.Replace(tempPath, _catalogPath, null);
                }
                else
                {
                    File.Move(tempPath, _catalogPath);
                }

                return Task.CompletedTask;
            }, cancellationToken);
        }
        finally
        {
            DeleteFileIfPresent(tempPath);
        }
    }

    private async Task WithCatalogLockAsync(Func<Task> action, CancellationToken cancellationToken)
    {
        await Task.Run(() =>
        {
            using var mutex = new Mutex(false, GetMutexName(_catalogPath));
            var hasHandle = false;
            try
            {
                try
                {
                    hasHandle = mutex.WaitOne(CatalogLockTimeout);
                }
                catch (AbandonedMutexException)
                {
                    hasHandle = true;
                }

                if (!hasHandle)
                {
                    throw new IOException($"Timed out waiting for exclusive access to Dodalu project catalog '{_catalogPath}'.");
                }

                action().ConfigureAwait(false).GetAwaiter().GetResult();
            }
            finally
            {
                if (hasHandle)
                {
                    mutex.ReleaseMutex();
                }
            }
        }, cancellationToken);
    }

    private static async Task<T> RetryFileOperationAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (Exception ex) when (IsTransientFileException(ex) && attempt < MaxFileAttempts)
            {
                await Task.Delay(FileRetryDelay, cancellationToken);
            }
        }
    }

    private static async Task RetryFileOperationAsync(Func<Task> operation, CancellationToken cancellationToken)
    {
        await RetryFileOperationAsync(async () =>
        {
            await operation();
            return true;
        }, cancellationToken);
    }

    private static bool IsTransientFileException(Exception ex)
    {
        return ex is IOException or UnauthorizedAccessException;
    }

    private static string GetMutexName(string catalogPath)
    {
        var fullPath = Path.GetFullPath(catalogPath).ToUpperInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(fullPath));
        return $@"Local\RossWright.Dodalu.ProjectCatalog.{Convert.ToHexString(hash)}";
    }

    private static void DeleteFileIfPresent(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };
}

public sealed class DodaluProjectCatalogState
{
    public List<DodaluOpenProjectEntry> Entries { get; set; } = [];
}

public sealed class DodaluOpenProjectEntry
{
    public string InstanceId { get; set; } = "";
    public string ProjectRoot { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public DateTimeOffset LastHeartbeatUtc { get; set; }
}

public sealed record DodaluOpenProjectInfo(
    string InstanceId,
    string ProjectRoot,
    string DisplayName,
    DateTimeOffset LastHeartbeatUtc);

public static class DodaluProjectLocator
{
    public static string RequireExistingDodaluProject(string? projectRoot)
    {
        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            throw new InvalidOperationException(
                "projectRoot is required. Pass the absolute path to a folder that already contains a Dodalu board (dodalu.json).");
        }

        var fullPath = Path.GetFullPath(projectRoot);
        if (!Directory.Exists(fullPath))
        {
            throw new InvalidOperationException($"projectRoot does not exist: {fullPath}");
        }

        if (!IsDodaluProject(fullPath))
        {
            throw new InvalidOperationException(
                $"projectRoot is not a Dodalu project (missing dodalu.json): {fullPath}");
        }

        return fullPath;
    }

    /// <summary>True when <paramref name="directory"/> has a project-root <c>dodalu.json</c>.</summary>
    public static bool IsDodaluProject(string directory)
    {
        return File.Exists(Path.Combine(directory, DodaluBoardStore.ContentFileName));
    }

    public static string? FindProjectRoot(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var current = Path.GetFullPath(path);
        if (File.Exists(current))
        {
            current = Path.GetDirectoryName(current) ?? current;
        }

        while (!string.IsNullOrWhiteSpace(current))
        {
            if (IsDodaluProject(current))
            {
                return current;
            }

            var parent = Directory.GetParent(current);
            if (parent is null)
            {
                break;
            }

            current = parent.FullName;
        }

        return null;
    }
}
