using System.Diagnostics;
using System.Text.Json.Nodes;

namespace RossWright.Dodalu.App.Services;

public sealed class McpRegistrationService
{
    public const string MissingExecutableDismissToken = "__missing-exe__";
    public const string DontAskAgainDismissToken = "__dont-ask-again__";

    private readonly IReadOnlyList<IMcpClientAdapter> _adapters;

    public McpRegistrationService(IEnumerable<IMcpClientAdapter> adapters)
    {
        _adapters = adapters.ToList();
    }

    public IReadOnlyList<IMcpClientAdapter> Adapters => _adapters;

    public async Task<IReadOnlyList<McpClientStatus>> GetStatusAllAsync(
        IEnumerable<McpClientKind>? filter = null)
    {
        TryResolveMcpExecutablePath(out var command, out var resolveError);
        var version = GetExecutableVersion(command);
        var allowed = filter?.ToHashSet() ?? _adapters.Select(adapter => adapter.Kind).ToHashSet();

        var statuses = new List<McpClientStatus>();
        foreach (var adapter in _adapters.Where(adapter => allowed.Contains(adapter.Kind)))
        {
            var status = await adapter.GetStatusAsync(command ?? "", version);
            if (resolveError is not null && status.Error is null)
            {
                status = status with { Error = resolveError };
            }

            statuses.Add(status);
        }

        return statuses;
    }

    public async Task InstallOrUpdateAsync(IEnumerable<McpClientKind> kinds)
    {
        if (LaunchArguments.LeaveMcp)
        {
            throw new InvalidOperationException(
                "MCP registration is disabled for this launch (--leave-mcp). "
                + "Use the installed Dodalu app to change client MCP paths, or relaunch without that flag.");
        }

        if (!TryResolveMcpExecutablePath(out var command, out var resolveError))
        {
            throw new InvalidOperationException(resolveError
                ?? "RossWright.Dodalu.Mcp was not found beside the desktop app.");
        }

        var selected = kinds.ToHashSet();
        foreach (var adapter in _adapters.Where(adapter => selected.Contains(adapter.Kind)))
        {
            await adapter.InstallAsync(command!);
        }
    }

    public async Task UninstallAllAsync()
    {
        foreach (var adapter in _adapters)
        {
            try
            {
                await adapter.UninstallAsync();
            }
            catch
            {
                // Best-effort cleanup; continue other clients.
            }
        }
    }

    /// <summary>
    /// Detected clients that already have a Dodalu MCP entry with a wrong path/version.
    /// </summary>
    public async Task<IReadOnlyList<McpClientStatus>> GetStaleInstalledAsync(
        IEnumerable<McpClientKind>? filter = null)
    {
        var statuses = await GetStatusAllAsync(filter);
        return statuses
            .Where(status => status.IsDetected && status.IsStale)
            .ToList();
    }

    /// <summary>
    /// Silently rewrite stale user-level MCP registrations to the current exe path.
    /// Returns how many clients were repaired. No-op when <see cref="LaunchArguments.LeaveMcp"/>
    /// is set (dev <c>run.bat</c> launches).
    /// </summary>
    public async Task<int> RepairStaleRegistrationsAsync(
        IEnumerable<McpClientKind>? filter = null)
    {
        if (LaunchArguments.LeaveMcp)
        {
            return 0;
        }

        if (!TryResolveMcpExecutablePath(out _, out _))
        {
            return 0;
        }

        var stale = await GetStaleInstalledAsync(filter);
        if (stale.Count == 0)
        {
            return 0;
        }

        await InstallOrUpdateAsync(stale.Select(status => status.Kind));
        return stale.Count;
    }

    public static bool TryResolveMcpExecutablePath(out string? path, out string? error) =>
        McpLaunchResolver.TryResolveClientCommand(out path, out error);

    public static string ResolveMcpExecutablePath()
    {
        if (TryResolveMcpExecutablePath(out var path, out var error))
        {
            return path!;
        }

        throw new InvalidOperationException(error);
    }

    public static string? GetExecutableVersion(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        var version = FileVersionInfo.GetVersionInfo(path);
        return !string.IsNullOrWhiteSpace(version.ProductVersion)
            ? version.ProductVersion
            : version.FileVersion;
    }

    /// <summary>
    /// Starts RossWright.Dodalu.Mcp briefly and issues initialize + ping over stdio.
    /// Online means the executable launched and answered ping.
    /// </summary>
    public static async Task<McpServerProbeResult> ProbeServerAsync(
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveMcpExecutablePath(out var path, out var error))
        {
            return new McpServerProbeResult(
                IsOnline: false,
                ExecutablePath: null,
                Version: null,
                Detail: error ?? "RossWright.Dodalu.Mcp executable was not found.");
        }

        var version = GetExecutableVersion(path);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout ?? TimeSpan.FromSeconds(6));

        Process? process = null;
        try
        {
            process = Process.Start(new ProcessStartInfo
            {
                FileName = path!,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(path) ?? AppContext.BaseDirectory
            });

            if (process is null)
            {
                return new McpServerProbeResult(false, path, version, "Failed to start RossWright.Dodalu.Mcp.");
            }

            await process.StandardInput.WriteLineAsync(
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""");
            await process.StandardInput.FlushAsync(timeoutCts.Token);

            var initializeLine = await process.StandardOutput.ReadLineAsync(timeoutCts.Token);
            if (!TryParseRpcResult(initializeLine, expectedId: 1, out var initError))
            {
                return new McpServerProbeResult(
                    false,
                    path,
                    version,
                    initError ?? "RossWright.Dodalu.Mcp did not respond to initialize.");
            }

            await process.StandardInput.WriteLineAsync(
                """{"jsonrpc":"2.0","id":2,"method":"ping"}""");
            await process.StandardInput.FlushAsync(timeoutCts.Token);

            var pingLine = await process.StandardOutput.ReadLineAsync(timeoutCts.Token);
            if (!TryParseRpcResult(pingLine, expectedId: 2, out var pingError))
            {
                return new McpServerProbeResult(
                    false,
                    path,
                    version,
                    pingError ?? "RossWright.Dodalu.Mcp did not respond to ping.");
            }

            return new McpServerProbeResult(
                IsOnline: true,
                ExecutablePath: path,
                Version: version,
                Detail: "Responded to initialize and ping.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new McpServerProbeResult(
                false,
                path,
                version,
                "Timed out waiting for RossWright.Dodalu.Mcp to respond.");
        }
        catch (Exception ex)
        {
            return new McpServerProbeResult(false, path, version, ex.Message);
        }
        finally
        {
            if (process is not null)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }

                    process.Dispose();
                }
                catch
                {
                    // Best-effort cleanup of the probe process.
                }
            }
        }
    }

    private static bool TryParseRpcResult(string? line, int expectedId, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(line))
        {
            error = "Empty response from RossWright.Dodalu.Mcp.";
            return false;
        }

        try
        {
            var node = JsonNode.Parse(line)?.AsObject();
            if (node is null)
            {
                error = "Invalid JSON response from RossWright.Dodalu.Mcp.";
                return false;
            }

            if (node["error"] is not null)
            {
                error = node["error"]?["message"]?.GetValue<string>()
                    ?? "RossWright.Dodalu.Mcp returned an error.";
                return false;
            }

            if (node["result"] is null)
            {
                error = "RossWright.Dodalu.Mcp response was missing result.";
                return false;
            }

            var id = node["id"];
            if (id is null || id.GetValue<int>() != expectedId)
            {
                error = "RossWright.Dodalu.Mcp response id did not match the request.";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Detected clients with no Dodalu MCP entry yet (first-time setup).
    /// Stale existing entries are repaired separately via <see cref="RepairStaleRegistrationsAsync"/>.
    /// </summary>
    public async Task<IReadOnlyList<McpClientStatus>> GetNeedingSetupAsync(
        IEnumerable<McpClientKind>? filter = null)
    {
        var statuses = await GetStatusAllAsync(filter);
        return statuses
            .Where(status =>
                status.IsDetected
                && string.IsNullOrWhiteSpace(status.ConfiguredCommand))
            .ToList();
    }
}

public sealed record McpServerProbeResult(
    bool IsOnline,
    string? ExecutablePath,
    string? Version,
    string Detail);
