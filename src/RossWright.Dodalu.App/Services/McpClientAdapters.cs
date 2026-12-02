using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

public sealed class CursorMcpClientAdapter : IMcpClientAdapter
{
    private const string ServerName = "dodalu";
    private readonly Func<bool> _installationProbe;

    public CursorMcpClientAdapter(string? configPath = null, Func<bool>? installationProbe = null)
    {
        var explicitConfig = !string.IsNullOrWhiteSpace(configPath);
        ConfigPath = explicitConfig
            ? Path.GetFullPath(configPath!)
            : GetConfigPath();
        // An injected config path is a specific file (tests, alternate layouts).
        // The machine-wide probe would mark that adapter detected whenever Cursor
        // happens to be installed on the computer running the test.
        _installationProbe = installationProbe
            ?? (explicitConfig ? static () => false : CursorInstallation.IsPresent);
    }

    public McpClientKind Kind => McpClientKind.Cursor;

    public string DisplayName => "Cursor";

    public string ConfigPath { get; }

    public bool IsDetected => Directory.Exists(Path.GetDirectoryName(ConfigPath)!)
        || File.Exists(ConfigPath)
        || _installationProbe();

    public async Task<McpClientStatus> GetStatusAsync(string expectedCommand, string? expectedVersion)
    {
        string? configuredCommand = null;
        string? error = null;
        try
        {
            if (File.Exists(ConfigPath))
            {
                configuredCommand = ReadConfiguredCommand(await File.ReadAllTextAsync(ConfigPath));
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }

        return McpJsonRegistration.BuildStatus(
            Kind,
            IsDetected,
            ConfigPath,
            expectedCommand,
            configuredCommand,
            expectedVersion,
            error);
    }

    public async Task InstallAsync(string command)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            var root = await McpJsonRegistration.LoadObjectAsync(ConfigPath);
            var servers = McpJsonRegistration.EnsureObject(root, "mcpServers");
            servers[ServerName] = BuildServerObject(command);
            await McpJsonRegistration.SaveAsync(ConfigPath, root);
        }
        catch (Exception ex) when (IsSnapConfigDenied(ex))
        {
            throw new InvalidOperationException(
                CursorInstallation.SnapConfigAccessMessage(Environment.GetEnvironmentVariable("SNAP_NAME")),
                ex);
        }
    }

    public Task UninstallAsync() =>
        McpJsonRegistration.RemoveServerAsync(ConfigPath, "mcpServers", ServerName);

    public string BuildInstallSnippet(string command)
    {
        return McpJsonRegistration.FormatSnippet(
            "mcpServers",
            ServerName,
            BuildServerObject(command));
    }

    private static JsonObject BuildServerObject(string command) => new()
    {
        // Explicit stdio so Cursor does not treat reconnect failures as OAuth auth.
        ["type"] = "stdio",
        ["command"] = command,
        ["args"] = new JsonArray()
    };

    private static string GetConfigPath() =>
        CursorInstallation.ConfigFile(SnapUserHome.Current());

    private static bool IsSnapConfigDenied(Exception ex) =>
        SnapUserHome.IsInsideSnap()
        && ex is UnauthorizedAccessException or IOException;

    private static string? ReadConfiguredCommand(string text)
    {
        return McpJsonRegistration.ReadServerCommand(text, "mcpServers", ServerName);
    }
}

public sealed class CopilotMcpClientAdapter : IMcpClientAdapter
{
    private const string ServerName = "dodalu";

    public CopilotMcpClientAdapter(string? configPath = null)
    {
        ConfigPath = string.IsNullOrWhiteSpace(configPath)
            ? GetConfigPath()
            : Path.GetFullPath(configPath);
    }

    public McpClientKind Kind => McpClientKind.Copilot;

    public string DisplayName => "Copilot / VS Code";

    public string ConfigPath { get; }

    public bool IsDetected => Directory.Exists(Path.GetDirectoryName(ConfigPath)!)
        || File.Exists(ConfigPath);

    public async Task<McpClientStatus> GetStatusAsync(string expectedCommand, string? expectedVersion)
    {
        string? configuredCommand = null;
        string? error = null;
        try
        {
            if (File.Exists(ConfigPath))
            {
                configuredCommand = McpJsonRegistration.ReadServerCommand(
                    await File.ReadAllTextAsync(ConfigPath),
                    "servers",
                    ServerName);
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }

        return McpJsonRegistration.BuildStatus(
            Kind,
            IsDetected,
            ConfigPath,
            expectedCommand,
            configuredCommand,
            expectedVersion,
            error);
    }

    public async Task InstallAsync(string command)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        var root = await McpJsonRegistration.LoadObjectAsync(ConfigPath);
        var servers = McpJsonRegistration.EnsureObject(root, "servers");
        servers[ServerName] = BuildServerObject(command);
        await McpJsonRegistration.SaveAsync(ConfigPath, root);
    }

    public Task UninstallAsync() =>
        McpJsonRegistration.RemoveServerAsync(ConfigPath, "servers", ServerName);

    public string BuildInstallSnippet(string command)
    {
        return McpJsonRegistration.FormatSnippet(
            "servers",
            ServerName,
            BuildServerObject(command));
    }

    private static JsonObject BuildServerObject(string command) => new()
    {
        ["type"] = "stdio",
        ["command"] = command,
        ["args"] = new JsonArray(),
        ["gallery"] = false
    };

    private static string GetConfigPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "Code", "User", "mcp.json");
    }
}

public sealed class ClaudeMcpClientAdapter : IMcpClientAdapter
{
    private const string ServerName = "dodalu";

    public ClaudeMcpClientAdapter(string? configPath = null)
    {
        ConfigPath = string.IsNullOrWhiteSpace(configPath)
            ? GetConfigPath()
            : Path.GetFullPath(configPath);
    }

    public McpClientKind Kind => McpClientKind.Claude;

    public string DisplayName => "Claude Desktop";

    public string ConfigPath { get; }

    public bool IsDetected => Directory.Exists(Path.GetDirectoryName(ConfigPath)!)
        || File.Exists(ConfigPath);

    public async Task<McpClientStatus> GetStatusAsync(string expectedCommand, string? expectedVersion)
    {
        string? configuredCommand = null;
        string? error = null;
        try
        {
            if (File.Exists(ConfigPath))
            {
                configuredCommand = McpJsonRegistration.ReadServerCommand(
                    await File.ReadAllTextAsync(ConfigPath),
                    "mcpServers",
                    ServerName);
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }

        return McpJsonRegistration.BuildStatus(
            Kind,
            IsDetected,
            ConfigPath,
            expectedCommand,
            configuredCommand,
            expectedVersion,
            error);
    }

    public async Task InstallAsync(string command)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        var root = await McpJsonRegistration.LoadObjectAsync(ConfigPath);
        var servers = McpJsonRegistration.EnsureObject(root, "mcpServers");
        servers[ServerName] = BuildServerObject(command);
        await McpJsonRegistration.SaveAsync(ConfigPath, root);
    }

    public Task UninstallAsync() =>
        McpJsonRegistration.RemoveServerAsync(ConfigPath, "mcpServers", ServerName);

    public string BuildInstallSnippet(string command)
    {
        return McpJsonRegistration.FormatSnippet(
            "mcpServers",
            ServerName,
            BuildServerObject(command));
    }

    private static JsonObject BuildServerObject(string command) => new()
    {
        ["type"] = "stdio",
        ["command"] = command,
        ["args"] = new JsonArray()
    };

    private static string GetConfigPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "Claude", "claude_desktop_config.json");
    }
}

public static class McpJsonRegistration
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static McpClientStatus BuildStatus(
        McpClientKind kind,
        bool isDetected,
        string configPath,
        string expectedCommand,
        string? configuredCommand,
        string? expectedVersion,
        string? error)
    {
        var hasEntry = !string.IsNullOrWhiteSpace(configuredCommand);
        var pathMatches = hasEntry
            && !string.IsNullOrWhiteSpace(expectedCommand)
            && string.Equals(configuredCommand, expectedCommand, StringComparison.OrdinalIgnoreCase);
        var configuredVersion = McpRegistrationService.GetExecutableVersion(configuredCommand);
        var versionMismatch = pathMatches
            && !string.IsNullOrWhiteSpace(expectedVersion)
            && !string.Equals(configuredVersion, expectedVersion, StringComparison.OrdinalIgnoreCase);
        // Healthy = path matches current exe. Stale = entry exists but path/version is wrong.
        var isInstalled = pathMatches && !versionMismatch;
        var isStale = hasEntry && !isInstalled;

        return new McpClientStatus(
            kind,
            isDetected,
            isInstalled,
            isStale,
            configPath,
            expectedCommand,
            configuredCommand,
            expectedVersion,
            configuredVersion,
            error);
    }

    public static async Task RemoveServerAsync(string path, string serversProperty, string serverName)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var root = await LoadObjectAsync(path);
        if (root[serversProperty] is not JsonObject servers
            || servers[serverName] is null)
        {
            return;
        }

        servers.Remove(serverName);
        await SaveAsync(path, root);
    }

    public static async Task<JsonObject> LoadObjectAsync(string path)
    {
        if (!File.Exists(path))
        {
            return new JsonObject();
        }

        var text = await File.ReadAllTextAsync(path);
        if (string.IsNullOrWhiteSpace(text))
        {
            return new JsonObject();
        }

        return JsonNode.Parse(text)?.AsObject() ?? new JsonObject();
    }

    public static JsonObject EnsureObject(JsonObject root, string propertyName)
    {
        if (root[propertyName] is JsonObject existing)
        {
            return existing;
        }

        var created = new JsonObject();
        root[propertyName] = created;
        return created;
    }

    public static async Task SaveAsync(string path, JsonObject root)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(
            path,
            root.ToJsonString(JsonOptions) + Environment.NewLine,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static string? ReadServerCommand(string text, string serversProperty, string serverName)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var root = JsonNode.Parse(text)?.AsObject();
        var server = root?[serversProperty]?[serverName]?.AsObject();
        return server?["command"]?.GetValue<string>();
    }

    public static string FormatSnippet(string serversProperty, string serverName, JsonObject server)
    {
        var fragment = new JsonObject
        {
            [serversProperty] = new JsonObject
            {
                [serverName] = server.DeepClone()
            }
        };
        return fragment.ToJsonString(JsonOptions) + Environment.NewLine;
    }
}
