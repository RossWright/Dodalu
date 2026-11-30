namespace RossWright.Dodalu.App.Models;

public sealed class DodaluProject
{
    public int SchemaVersion { get; set; } = 1;
    public string ProjectId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string RootPath { get; set; } = "";
    /// <summary>
    /// When the board was first created. Default is unset (<c>default</c>) so JSON
    /// deserialize does not invent "now" when the field is missing.
    /// </summary>
    public DateTimeOffset CreatedUtc { get; set; }
    public AgentClientSettings AgentClients { get; set; } = new();
}

public sealed class AgentClientSettings
{
    public List<string> EnabledClients { get; set; } = [];
    public int GuidanceVersion { get; set; }
}

public static class ProjectThemeModes
{
    public const string System = "system";
    public const string Light = "light";
    public const string Dark = "dark";

    public static readonly string[] All = [System, Light, Dark];

    public static string Normalize(string? value)
    {
        if (string.Equals(value, Light, StringComparison.OrdinalIgnoreCase))
        {
            return Light;
        }

        if (string.Equals(value, Dark, StringComparison.OrdinalIgnoreCase))
        {
            return Dark;
        }

        return System;
    }

    public static string DisplayName(string mode) => Normalize(mode) switch
    {
        Light => "Light",
        Dark => "Dark",
        _ => "System"
    };

    /// <param name="systemIsDark">Resolved OS theme when showing the System entry.</param>
    public static string SystemDisplayName(bool systemIsDark) =>
        systemIsDark ? "System (Dark)" : "System (Light)";
}
