using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Where Copilot and Claude keep their user-level MCP config.
/// A strict snap rewrites <c>XDG_CONFIG_HOME</c> to the snap data directory.
/// Those clients still live under the real home's <c>.config</c>.
/// </summary>
public static class AgentConfigLocations
{
    public static string CurrentConfigHome() =>
        ConfigHome(
            SnapUserHome.IsInsideSnap(),
            SnapUserHome.Current(),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    public static string ConfigHome(bool insideSnap, string? realHome, string? applicationData)
    {
        if (insideSnap && !string.IsNullOrWhiteSpace(realHome))
        {
            return Path.Combine(realHome.Trim(), ".config");
        }

        return string.IsNullOrWhiteSpace(applicationData) ? "" : applicationData;
    }

    public static string CopilotMcpFile(string configHome) =>
        Path.Combine(configHome, "Code", "User", "mcp.json");

    public static string ClaudeConfigFile(string configHome) =>
        Path.Combine(configHome, "Claude", "claude_desktop_config.json");
}
