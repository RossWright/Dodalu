using System.Text.Json.Nodes;
using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class AgentGuidanceServiceTests
{
    [Fact]
    public async Task ApplyGuidance_WritesMarkedBlocks_ForSelectedClients()
    {
        var root = CreateTempProject();
        try
        {
            var service = new AgentGuidanceService();
            await service.ApplyGuidanceAsync(root, [McpClientKind.Cursor, McpClientKind.Claude]);

            var agents = await File.ReadAllTextAsync(Path.Combine(root, "AGENTS.md"));
            Assert.Contains(AgentGuidanceService.BeginMarker, agents);
            Assert.Contains("projectRoot", agents);
            Assert.Contains("Do not invent a workaround", agents);
            Assert.Contains("Do not call Dodalu Core", agents);

            var cursor = await File.ReadAllTextAsync(Path.Combine(root, ".cursor", "rules", "dodalu.mdc"));
            Assert.Contains(AgentGuidanceService.EndMarker, cursor);
            Assert.Contains("alwaysApply: true", cursor);
            Assert.StartsWith("---", cursor.TrimStart());

            var claude = await File.ReadAllTextAsync(Path.Combine(root, "CLAUDE.md"));
            Assert.Contains($"Guidance version: {AgentGuidanceService.CurrentGuidanceVersion}", claude);

            Assert.True(await service.IsGuidanceCurrentAsync(root, [McpClientKind.Cursor, McpClientKind.Claude]));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void EnsureCursorRuleDocument_RewritesFrontmatterAndBlock()
    {
        var existing = """
            ---
            description: old
            alwaysApply: false
            ---

            <!-- dodalu:mcp-begin -->
            old
            <!-- dodalu:mcp-end -->
            """;

        var updated = AgentGuidanceService.EnsureCursorRuleDocument(
            existing,
            """
            <!-- dodalu:mcp-begin -->
            new
            <!-- dodalu:mcp-end -->
            """);

        Assert.Contains("alwaysApply: true", updated);
        Assert.Contains("new", updated);
        Assert.DoesNotContain("old", updated);
        Assert.True(AgentGuidanceService.HasYamlFrontmatter(updated));
    }

    [Fact]
    public void ReplaceMarkedBlock_UpdatesExistingGuidance()
    {
        var existing = """
            # Project

            <!-- dodalu:mcp-begin -->
            old
            <!-- dodalu:mcp-end -->

            Keep me.
            """;

        var updated = AgentGuidanceService.ReplaceMarkedBlock(existing, """
            <!-- dodalu:mcp-begin -->
            new
            <!-- dodalu:mcp-end -->
            """);

        Assert.Contains("new", updated);
        Assert.DoesNotContain("old", updated);
        Assert.Contains("Keep me.", updated);
    }

    [Fact]
    public async Task RemoveClientGuidance_KeepsAgentsMd_WhenOtherClientsRemain()
    {
        var root = CreateTempProject();
        try
        {
            var service = new AgentGuidanceService();
            await service.ApplyGuidanceAsync(root, [McpClientKind.Cursor, McpClientKind.Claude]);

            await service.RemoveClientGuidanceAsync(
                root,
                McpClientKind.Claude,
                remainingClients: [McpClientKind.Cursor]);

            Assert.True(File.Exists(Path.Combine(root, "AGENTS.md")));
            Assert.Contains(AgentGuidanceService.BeginMarker, await File.ReadAllTextAsync(Path.Combine(root, "AGENTS.md")));
            Assert.True(File.Exists(Path.Combine(root, ".cursor", "rules", "dodalu.mdc")));
            Assert.False(File.Exists(Path.Combine(root, "CLAUDE.md")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RemoveClientGuidance_StripsAgentsMd_WhenLastClientRemoved()
    {
        var root = CreateTempProject();
        try
        {
            var service = new AgentGuidanceService();
            await service.ApplyGuidanceAsync(root, [McpClientKind.Cursor]);
            await File.WriteAllTextAsync(
                Path.Combine(root, "AGENTS.md"),
                """
                # Keep header

                <!-- dodalu:mcp-begin -->
                guidance
                <!-- dodalu:mcp-end -->
                """);

            await service.RemoveClientGuidanceAsync(
                root,
                McpClientKind.Cursor,
                remainingClients: []);

            Assert.False(File.Exists(Path.Combine(root, ".cursor", "rules", "dodalu.mdc")));
            var agents = await File.ReadAllTextAsync(Path.Combine(root, "AGENTS.md"));
            Assert.Contains("# Keep header", agents);
            Assert.DoesNotContain(AgentGuidanceService.BeginMarker, agents);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempProject()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-guidance-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}

public sealed class McpJsonRegistrationTests
{
    [Fact]
    public async Task UpsertsServerUnderMcpServersKey()
    {
        var folder = Path.Combine(Path.GetTempPath(), "dodalu-mcp-json-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "mcp.json");
        await File.WriteAllTextAsync(path, """{"mcpServers":{"other":{"command":"x"}}}""");

        try
        {
            var root = await McpJsonRegistration.LoadObjectAsync(path);
            var servers = McpJsonRegistration.EnsureObject(root, "mcpServers");
            servers["dodalu"] = new JsonObject
            {
                ["command"] = @"C:\Tools\RossWright.Dodalu.Mcp.exe",
                ["args"] = new JsonArray()
            };
            await McpJsonRegistration.SaveAsync(path, root);

            var text = await File.ReadAllTextAsync(path);
            Assert.Equal(@"C:\Tools\RossWright.Dodalu.Mcp.exe", McpJsonRegistration.ReadServerCommand(text, "mcpServers", "dodalu"));
            Assert.Equal("x", McpJsonRegistration.ReadServerCommand(text, "mcpServers", "other"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
