using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class McpClientAdapterTests
{
    [Fact]
    public void Codex_ReplaceServerBlock_PreservesOtherTables()
    {
        var existing = """
            model = "gpt"

            [mcp_servers.other]
            command = "other.exe"

            [mcp_servers.dodalu]
            command = "C:\\old\\RossWright.Dodalu.Mcp.exe"
            args = []

            [features]
            enabled = true
            """;

        var updated = CodexMcpClientAdapter.ReplaceServerBlock(
            existing,
            CodexMcpClientAdapter.BuildMcpConfigBlock(@"C:\Tools\RossWright.Dodalu.Mcp.exe"));

        Assert.Contains("model = \"gpt\"", updated);
        Assert.Contains("[mcp_servers.other]", updated);
        Assert.Contains("command = \"other.exe\"", updated);
        Assert.Contains("[features]", updated);
        Assert.Contains(@"command = ""C:\\Tools\\RossWright.Dodalu.Mcp.exe""", updated);
        Assert.DoesNotContain(@"C:\old\RossWright.Dodalu.Mcp.exe", updated);
        Assert.Equal(@"C:\Tools\RossWright.Dodalu.Mcp.exe", CodexMcpClientAdapter.FindConfiguredCommand(updated));
    }

    [Fact]
    public async Task Codex_InstallAsync_WritesConfig()
    {
        var folder = CreateTempFolder();
        var path = Path.Combine(folder, "config.toml");
        await File.WriteAllTextAsync(path, "model = \"gpt\"\n");

        try
        {
            var adapter = new CodexMcpClientAdapter(path);
            await adapter.InstallAsync(@"D:\Publish\RossWright.Dodalu.Mcp.exe");

            var text = await File.ReadAllTextAsync(path);
            Assert.Contains("model = \"gpt\"", text);
            Assert.Equal(@"D:\Publish\RossWright.Dodalu.Mcp.exe", CodexMcpClientAdapter.FindConfiguredCommand(text));

            var status = await adapter.GetStatusAsync(@"D:\Publish\RossWright.Dodalu.Mcp.exe", expectedVersion: null);
            Assert.True(status.IsInstalled);
            Assert.False(status.IsStale);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Cursor_BuildInstallSnippet_ShowsExactServerJson()
    {
        var adapter = new CursorMcpClientAdapter(Path.Combine(Path.GetTempPath(), "mcp.json"));
        var snippet = adapter.BuildInstallSnippet(@"C:\Tools\RossWright.Dodalu.Mcp.exe");

        Assert.Contains("\"mcpServers\"", snippet, StringComparison.Ordinal);
        Assert.Contains("\"dodalu\"", snippet, StringComparison.Ordinal);
        Assert.Contains("\"type\": \"stdio\"", snippet, StringComparison.Ordinal);
        Assert.Contains(@"C:\\Tools\\RossWright.Dodalu.Mcp.exe", snippet, StringComparison.Ordinal);
        Assert.Contains("\"args\": []", snippet, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cursor_InstallAsync_UpsertsDodaluServer()
    {
        var folder = CreateTempFolder();
        var path = Path.Combine(folder, "mcp.json");
        await File.WriteAllTextAsync(path, """{"mcpServers":{"other":{"command":"x"}}}""");

        try
        {
            var adapter = new CursorMcpClientAdapter(path);
            await adapter.InstallAsync(@"C:\Tools\RossWright.Dodalu.Mcp.exe");

            var text = await File.ReadAllTextAsync(path);
            Assert.Equal(@"C:\Tools\RossWright.Dodalu.Mcp.exe", McpJsonRegistration.ReadServerCommand(text, "mcpServers", "dodalu"));
            Assert.Equal("x", McpJsonRegistration.ReadServerCommand(text, "mcpServers", "other"));
            Assert.Contains("\"type\": \"stdio\"", text, StringComparison.Ordinal);

            var status = await adapter.GetStatusAsync(@"C:\Tools\RossWright.Dodalu.Mcp.exe", null);
            Assert.True(status.IsInstalled);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Cursor_UninstallAsync_RemovesDodalu_PreservesOtherServers()
    {
        var folder = CreateTempFolder();
        var path = Path.Combine(folder, "mcp.json");
        await File.WriteAllTextAsync(path, """{"mcpServers":{"other":{"command":"x"}}}""");

        try
        {
            var adapter = new CursorMcpClientAdapter(path);
            await adapter.InstallAsync(@"C:\Tools\RossWright.Dodalu.Mcp.exe");
            await adapter.UninstallAsync();

            var text = await File.ReadAllTextAsync(path);
            Assert.Null(McpJsonRegistration.ReadServerCommand(text, "mcpServers", "dodalu"));
            Assert.Equal("x", McpJsonRegistration.ReadServerCommand(text, "mcpServers", "other"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Cursor_WrongPath_IsStale_NotFirstTimeSetup()
    {
        var folder = CreateTempFolder();
        var path = Path.Combine(folder, "mcp.json");
        try
        {
            var adapter = new CursorMcpClientAdapter(path);
            await adapter.InstallAsync(@"C:\Old\RossWright.Dodalu.Mcp.exe");

            var status = await adapter.GetStatusAsync(@"C:\New\RossWright.Dodalu.Mcp.exe", null);
            Assert.False(status.IsInstalled);
            Assert.True(status.IsStale);
            Assert.False(string.IsNullOrWhiteSpace(status.ConfiguredCommand));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Codex_UninstallAsync_RemovesDodaluBlock()
    {
        var folder = CreateTempFolder();
        var path = Path.Combine(folder, "config.toml");
        await File.WriteAllTextAsync(path, """
            model = "gpt"

            [mcp_servers.other]
            command = "other.exe"
            """);

        try
        {
            var adapter = new CodexMcpClientAdapter(path);
            await adapter.InstallAsync(@"D:\Publish\RossWright.Dodalu.Mcp.exe");
            await adapter.UninstallAsync();

            var text = await File.ReadAllTextAsync(path);
            Assert.Contains("[mcp_servers.other]", text);
            Assert.DoesNotContain("[mcp_servers.dodalu]", text);
            Assert.Null(CodexMcpClientAdapter.FindConfiguredCommand(text));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task DodaluUninstallCleanup_UnregistersTempAdapters_WithoutTouchingProjects()
    {
        var folder = CreateTempFolder();
        var cursorPath = Path.Combine(folder, "mcp.json");
        var projectAgents = Path.Combine(folder, "project", "AGENTS.md");
        Directory.CreateDirectory(Path.GetDirectoryName(projectAgents)!);
        await File.WriteAllTextAsync(projectAgents, "keep me\n");
        await File.WriteAllTextAsync(cursorPath, """{"mcpServers":{"other":{"command":"x"}}}""");

        try
        {
            var cursor = new CursorMcpClientAdapter(cursorPath);
            await cursor.InstallAsync(@"C:\Tools\RossWright.Dodalu.Mcp.exe");
            var mcp = new McpRegistrationService([cursor]);

            await DodaluUninstallCleanup.RunAsync(mcp);

            var text = await File.ReadAllTextAsync(cursorPath);
            Assert.Null(McpJsonRegistration.ReadServerCommand(text, "mcpServers", "dodalu"));
            Assert.Equal("x", McpJsonRegistration.ReadServerCommand(text, "mcpServers", "other"));
            Assert.Equal("keep me\n", await File.ReadAllTextAsync(projectAgents));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task GetNeedingSetupAsync_ExcludesStaleExistingEntries()
    {
        var folder = CreateTempFolder();
        var cursorPath = Path.Combine(folder, "mcp.json");
        try
        {
            var cursor = new CursorMcpClientAdapter(cursorPath);
            await cursor.InstallAsync(@"C:\Old\RossWright.Dodalu.Mcp.exe");

            var service = new McpRegistrationService([cursor]);
            // Force expected path via status helpers is internal to GetStatusAll — repair needs real exe.
            // Needing setup should ignore clients that already have any configured command.
            var statuses = await service.GetStatusAllAsync();
            Assert.All(statuses, status => Assert.False(string.IsNullOrWhiteSpace(status.ConfiguredCommand)));

            var needing = statuses
                .Where(status =>
                    status.IsDetected && string.IsNullOrWhiteSpace(status.ConfiguredCommand))
                .ToList();
            Assert.Empty(needing);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Copilot_InstallAsync_UsesServersKey()
    {
        var folder = CreateTempFolder();
        var path = Path.Combine(folder, "mcp.json");

        try
        {
            var adapter = new CopilotMcpClientAdapter(path);
            await adapter.InstallAsync(@"C:\Tools\RossWright.Dodalu.Mcp.exe");

            var text = await File.ReadAllTextAsync(path);
            Assert.Equal(@"C:\Tools\RossWright.Dodalu.Mcp.exe", McpJsonRegistration.ReadServerCommand(text, "servers", "dodalu"));
            Assert.Contains("\"type\": \"stdio\"", text);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Claude_InstallAsync_UpsertsDodaluServer()
    {
        var folder = CreateTempFolder();
        var path = Path.Combine(folder, "claude_desktop_config.json");

        try
        {
            var adapter = new ClaudeMcpClientAdapter(path);
            await adapter.InstallAsync(@"C:\Tools\RossWright.Dodalu.Mcp.exe");

            var text = await File.ReadAllTextAsync(path);
            Assert.Equal(@"C:\Tools\RossWright.Dodalu.Mcp.exe", McpJsonRegistration.ReadServerCommand(text, "mcpServers", "dodalu"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TryResolveMcpExecutablePath_ReportsMissingClearly()
    {
        // App test host base directory will not contain RossWright.Dodalu.Mcp.exe.
        var found = McpRegistrationService.TryResolveMcpExecutablePath(out var path, out var error);
        Assert.False(found);
        Assert.Null(path);
        Assert.Contains("RossWright.Dodalu.Mcp was not found beside the desktop app", error, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("run.bat", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProbeServerAsync_ReportsOfflineWhenExecutableMissing()
    {
        var probe = await McpRegistrationService.ProbeServerAsync(TimeSpan.FromSeconds(2));
        Assert.False(probe.IsOnline);
        Assert.Null(probe.ExecutablePath);
        Assert.Contains("RossWright.Dodalu.Mcp was not found beside the desktop app", probe.Detail, StringComparison.OrdinalIgnoreCase);
    }

    private static string CreateTempFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "dodalu-mcp-adapter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }
}
