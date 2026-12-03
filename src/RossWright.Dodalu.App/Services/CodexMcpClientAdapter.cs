using System.Text;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

public sealed class CodexMcpClientAdapter : IMcpClientAdapter
{
    private const string ServerName = "dodalu";

    public CodexMcpClientAdapter(string? configPath = null)
    {
        ConfigPath = string.IsNullOrWhiteSpace(configPath)
            ? GetGlobalConfigPath()
            : Path.GetFullPath(configPath);
    }

    public McpClientKind Kind => McpClientKind.Codex;

    public string DisplayName => "Codex";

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
                configuredCommand = FindConfiguredCommand(await File.ReadAllTextAsync(ConfigPath));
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

    public Task InstallAsync(string command) =>
        SnapAgentAccess.WriteAsync(SnapAgentAccess.DotCodex, async () =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            var block = BuildMcpConfigBlock(command);
            var existing = File.Exists(ConfigPath)
                ? await File.ReadAllTextAsync(ConfigPath)
                : "";
            var updated = ReplaceServerBlock(existing, block);
            await File.WriteAllTextAsync(ConfigPath, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        });

    public async Task UninstallAsync()
    {
        if (!File.Exists(ConfigPath))
        {
            return;
        }

        var existing = await File.ReadAllTextAsync(ConfigPath);
        var updated = RemoveServerBlock(existing);
        if (!string.Equals(existing, updated, StringComparison.Ordinal))
        {
            await File.WriteAllTextAsync(
                ConfigPath,
                updated,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }

    public string BuildInstallSnippet(string command) => BuildMcpConfigBlock(command).TrimEnd() + "\n";

    private static string GetGlobalConfigPath() =>
        Path.Combine(SnapUserHome.Current(), ".codex", "config.toml");

    internal static string BuildMcpConfigBlock(string command)
    {
        return $$"""
        [mcp_servers.{{ServerName}}]
        command = {{TomlString(command)}}
        args = []
        startup_timeout_sec = 20
        tool_timeout_sec = 60
        """;
    }

    internal static string ReplaceServerBlock(string existing, string block)
    {
        var without = RemoveServerBlock(existing).Replace("\r\n", "\n");
        var lines = without.Split('\n').ToList();
        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        if (lines.Count > 0)
        {
            lines.Add("");
        }

        lines.AddRange(block.Split('\n'));
        lines.Add("");
        return string.Join(Environment.NewLine, lines);
    }

    internal static string RemoveServerBlock(string existing)
    {
        var lines = existing.Replace("\r\n", "\n").Split('\n').ToList();
        var output = new List<string>();
        var skipping = false;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal))
            {
                if (IsDodaluMcpTable(trimmed))
                {
                    skipping = true;
                    continue;
                }

                skipping = false;
            }

            if (!skipping)
            {
                output.Add(line);
            }
        }

        while (output.Count > 0 && string.IsNullOrWhiteSpace(output[^1]))
        {
            output.RemoveAt(output.Count - 1);
        }

        if (output.Count == 0)
        {
            return "";
        }

        return string.Join(Environment.NewLine, output) + Environment.NewLine;
    }

    private static bool IsDodaluMcpTable(string trimmed)
    {
        return trimmed.Equals("[mcp_servers.dodalu]", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("[mcp_servers.dodalu.", StringComparison.OrdinalIgnoreCase);
    }

    internal static string? FindConfiguredCommand(string text)
    {
        var inDodaluBlock = false;
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal))
            {
                inDodaluBlock = IsDodaluMcpTable(trimmed);
                continue;
            }

            if (!inDodaluBlock || !trimmed.StartsWith("command", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var equals = trimmed.IndexOf('=');
            if (equals < 0)
            {
                return null;
            }

            return ParseTomlString(trimmed[(equals + 1)..].Trim());
        }

        return null;
    }

    private static string? ParseTomlString(string value)
    {
        if (value.Length < 2 || value[0] != '"' || value[^1] != '"')
        {
            return value;
        }

        return value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
    }

    private static string TomlString(string value)
    {
        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
