using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Manual-connect plugs a strict snap needs before it can see each AI client.
/// The dialog pastes <c>sudo snap connect</c> lines for the plugs that are not connected.
/// </summary>
public static class SnapAgentAccess
{
    public const string DotCursor = "dot-cursor";
    public const string CursorLocalBin = "cursor-local-bin";
    public const string CursorHostFiles = "cursor-host-files";
    public const string DotCodex = "dot-codex";
    public const string DotConfigCode = "dot-config-code";
    public const string DotConfigClaude = "dot-config-claude";

    public static IReadOnlyList<SnapAgentPlug> Plugs { get; } =
    [
        new(DotCursor, "Cursor", "read and write ~/.cursor"),
        new(CursorLocalBin, "Cursor", "read ~/.local/bin/cursor and cursor-agent"),
        new(CursorHostFiles, "Cursor", "read the host Cursor binary"),
        new(DotCodex, "Codex", "read and write ~/.codex"),
        new(DotConfigCode, "Copilot / VS Code", "read and write ~/.config/Code"),
        new(DotConfigClaude, "Claude Desktop", "read and write ~/.config/Claude")
    ];

    public static SnapAgentPrompt? BuildPrompt(Func<string, bool> isConnected, string? snapName)
    {
        var missing = Plugs.Where(plug => !isConnected(plug.Name)).ToList();
        if (missing.Count == 0)
        {
            return null;
        }

        var name = SnapName(snapName);
        var details = string.Join(
            Environment.NewLine,
            missing.Select(plug => $"• {plug.Client} — {plug.Detail}"));
        var commands = string.Join(
            Environment.NewLine,
            missing.Select(plug => ConnectCommand(name, plug.Name)));
        return new SnapAgentPrompt(
            "This Snap cannot see these AI clients until the plugs are connected. "
            + "Paste the lines below in a terminal, then choose Refresh. "
            + "Plugs that are already connected are left out."
            + Environment.NewLine
            + Environment.NewLine
            + details,
            commands);
    }

    public static string ConnectCommand(string? snapName, string plugName) =>
        $"sudo snap connect {SnapName(snapName)}:{plugName}";

    public static string WriteDeniedMessage(string plugName, string? snapName) =>
        "This Snap cannot update that client's config until the "
        + $"{plugName} plug is connected. Run this, then try again:"
        + Environment.NewLine
        + Environment.NewLine
        + ConnectCommand(snapName, plugName);

    public static async Task WriteAsync(string plugName, Func<Task> write)
    {
        try
        {
            await write();
        }
        catch (Exception ex) when (IsSnapConfigDenied(ex))
        {
            throw new InvalidOperationException(
                WriteDeniedMessage(plugName, Environment.GetEnvironmentVariable("SNAP_NAME")),
                ex);
        }
    }

    private static bool IsSnapConfigDenied(Exception ex) =>
        SnapUserHome.IsInsideSnap()
        && ex is UnauthorizedAccessException or IOException;

    private static string SnapName(string? snapName) =>
        string.IsNullOrWhiteSpace(snapName) ? "dodalu" : snapName.Trim();
}

public sealed record SnapAgentPlug(string Name, string Client, string Detail);

public sealed record SnapAgentPrompt(string Message, string CopyText);
