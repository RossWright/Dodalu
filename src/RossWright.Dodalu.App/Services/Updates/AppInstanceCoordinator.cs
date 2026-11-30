using System.Diagnostics;
using System.Text.Json;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services.Updates;

/// <summary>
/// Tracks live app PIDs under LocalAppData so deferred updates apply only when
/// the last instance exits.
/// </summary>
public sealed class AppInstanceCoordinator : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    private readonly string _registryPath;
    private readonly object _gate = new();
    private bool _registered;

    public AppInstanceCoordinator()
    {
        Directory.CreateDirectory(DodaluLocalState.Root);
        _registryPath = DodaluLocalState.LiveRegistryPath;
    }

    public void Register()
    {
        lock (_gate)
        {
            Mutate(pids =>
            {
                pids.Add(Environment.ProcessId);
                return pids;
            });
            _registered = true;
        }
    }

    /// <summary>
    /// Unregisters this process. Returns true when no other live instances remain.
    /// </summary>
    public bool UnregisterAndIsLastInstance()
    {
        lock (_gate)
        {
            if (!_registered)
            {
                return CountLiveInstances() <= 1;
            }

            var remaining = Mutate(pids =>
            {
                pids.Remove(Environment.ProcessId);
                return pids;
            });
            _registered = false;
            return remaining.Count == 0;
        }
    }

    public int CountLiveInstances()
    {
        lock (_gate)
        {
            return ReadLivePids().Count;
        }
    }

    public void Dispose()
    {
        UnregisterAndIsLastInstance();
    }

    private HashSet<int> Mutate(Func<HashSet<int>, HashSet<int>> mutate)
    {
        using var stream = new FileStream(
            _registryPath,
            FileMode.OpenOrCreate,
            FileAccess.ReadWrite,
            FileShare.None);
        var pids = ReadFromStream(stream);
        pids = PruneDead(mutate(pids));
        stream.SetLength(0);
        stream.Position = 0;
        JsonSerializer.Serialize(stream, pids.OrderBy(id => id).ToArray(), JsonOptions);
        stream.Flush();
        return pids;
    }

    private HashSet<int> ReadLivePids()
    {
        if (!File.Exists(_registryPath))
        {
            return [];
        }

        try
        {
            using var stream = new FileStream(
                _registryPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite);
            return PruneDead(ReadFromStream(stream));
        }
        catch
        {
            return [];
        }
    }

    private static HashSet<int> ReadFromStream(FileStream stream)
    {
        if (stream.Length == 0)
        {
            return [];
        }

        stream.Position = 0;
        try
        {
            var ids = JsonSerializer.Deserialize<int[]>(stream) ?? [];
            return ids.ToHashSet();
        }
        catch
        {
            return [];
        }
    }

    private static HashSet<int> PruneDead(HashSet<int> pids)
    {
        pids.RemoveWhere(pid =>
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                return process.HasExited;
            }
            catch
            {
                return true;
            }
        });
        return pids;
    }
}
