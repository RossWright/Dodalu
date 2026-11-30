namespace RossWright.Dodalu.App.Services;

public interface IMcpClientAdapter
{
    McpClientKind Kind { get; }

    string DisplayName { get; }

    bool IsDetected { get; }

    string ConfigPath { get; }

    Task<McpClientStatus> GetStatusAsync(string expectedCommand, string? expectedVersion);

    Task InstallAsync(string command);

    /// <summary>
    /// Removes the Dodalu MCP server entry from the user-level client config.
    /// Does not touch project guidance files.
    /// </summary>
    Task UninstallAsync();

    /// <summary>
    /// Exact text upserted for the Dodalu MCP server entry in <see cref="ConfigPath"/>.
    /// </summary>
    string BuildInstallSnippet(string command);
}

public sealed record McpClientStatus(
    McpClientKind Kind,
    bool IsDetected,
    bool IsInstalled,
    bool IsStale,
    string ConfigPath,
    string? ExpectedCommand,
    string? ConfiguredCommand,
    string? ExpectedVersion,
    string? ConfiguredVersion,
    string? Error);
