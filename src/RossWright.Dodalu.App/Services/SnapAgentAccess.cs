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
    public const string DotConfigCopilot = "dot-config-copilot";
    public const string DotConfigClaude = "dot-config-claude";

    public static IReadOnlyList<SnapAgentPlug> Plugs { get; } =
    [
        new(DotCursor, "Grok Build", "read and write ~/.cursor"),
        new(CursorLocalBin, "Grok Build", "read ~/.local/bin/cursor and cursor-agent"),
        new(CursorHostFiles, "Grok Build", "read the host Cursor binary"),
        new(DotCodex, "Codex", "read and write ~/.codex"),
        new(DotConfigCopilot, "Copilot / VS Code", "read and write ~/.config/Code"),
        new(DotConfigClaude, "Claude Desktop", "read and write ~/.config/Claude")
    ];

    public const string DownloadSectionUrl = "https://dodalu.com/#download";

    public const string DownloadLinkText = "Get the AppImage or .deb";

    public const string StillMissingMessage =
        "A grant is still missing, so Dodalu has not changed this client's settings. "
        + "Run the commands that are still listed, then choose Done.";

    public const string StoreCommandIntro =
        "To continue to setup your AI apps to work with Dodalu, you need to run each command below in a terminal.";

    public const string SelectionStillMissingIntro =
        "Those grants are still not connected. Run each command below, then choose OK.";

    private const string StoreExplanation =
        "Dodalu was installed from the Snap Store, usually through Ubuntu App Center. "
        + "That install keeps the app in a tighter sandbox, so extra security grants are required "
        + "before it can integrate with AI clients.";

    private const string StoreAlternative =
        "You can instead reinstall from the website using the AppImage or the deb package. "
        + "Those builds integrate with AI clients without these grants.";

    public static IReadOnlyList<string> PlugsFor(McpClientKind kind) => kind switch
    {
        McpClientKind.Cursor => [DotCursor, CursorLocalBin, CursorHostFiles],
        McpClientKind.Codex => [DotCodex],
        McpClientKind.Copilot => [DotConfigCopilot],
        McpClientKind.Claude => [DotConfigClaude],
        _ => []
    };

    public static string ClientLabel(McpClientKind kind) => kind switch
    {
        McpClientKind.Cursor => "Grok Build",
        McpClientKind.Codex => "Codex",
        McpClientKind.Copilot => "Copilot / VS Code",
        McpClientKind.Claude => "Claude Desktop",
        _ => kind.ToString()
    };

    /// <summary>
    /// True outside a snap, and inside a snap once every plug for that client is connected.
    /// Other clients' plugs do not count.
    /// </summary>
    public static bool ClientIsReady(McpClientKind kind, Func<string, bool> isConnected, bool insideSnap)
    {
        if (!insideSnap)
        {
            return true;
        }

        foreach (var plug in PlugsFor(kind))
        {
            if (!isConnected(plug))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Inside a snap, a client we can see, or one the user has started
    /// connecting, while any of its plugs is still disconnected.
    /// No evidence and no connected plug stays "Not Detected".
    /// </summary>
    public static bool ClientIsBlocked(
        bool isDetected,
        McpClientKind kind,
        Func<string, bool> isConnected,
        bool insideSnap)
    {
        if (!insideSnap || ClientIsReady(kind, isConnected, insideSnap))
        {
            return false;
        }

        return isDetected || AnyPlugConnected(kind, isConnected);
    }

    /// <summary>
    /// Launch checklist ("Set up Dodalu MCP"). Outside a snap this is the
    /// detected clients that are not registered yet. Inside a snap, any
    /// disconnected plug keeps that client on the list. The filesystem probe
    /// is not required: connecting one Cursor plug, or none, still leaves
    /// the other plugs disconnected, and that used to return before the
    /// plugs were considered.
    /// </summary>
    public static bool IncludeInLaunchChecklist(
        bool isDetected,
        bool hasRegistration,
        McpClientKind kind,
        Func<string, bool> isConnected,
        bool insideSnap)
    {
        if (!insideSnap)
        {
            return isDetected && !hasRegistration;
        }

        if (!ClientIsReady(kind, isConnected, insideSnap: true))
        {
            return true;
        }

        return isDetected && !hasRegistration;
    }

    private static bool AnyPlugConnected(McpClientKind kind, Func<string, bool> isConnected)
    {
        foreach (var plug in PlugsFor(kind))
        {
            if (isConnected(plug))
            {
                return true;
            }
        }

        return false;
    }

    public static SnapAgentPrompt? BuildPrompt(Func<string, bool> isConnected, string? snapName)
    {
        var missing = Plugs.Where(plug => !isConnected(plug.Name));
        return BuildListedPrompt(missing, snapName);
    }

    /// <summary>
    /// Connect-to-AI-apps copy for the clients the user selected. Null outside a snap
    /// and when every plug those clients need is already connected. Other clients are omitted.
    /// </summary>
    public static SnapAgentPrompt? BuildSelectionPrompt(
        IEnumerable<McpClientKind> kinds,
        Func<string, bool> isConnected,
        string? snapName,
        bool insideSnap)
    {
        if (!insideSnap)
        {
            return null;
        }

        var needed = kinds.SelectMany(PlugsFor).ToHashSet(StringComparer.Ordinal);
        var missing = Plugs.Where(plug => needed.Contains(plug.Name) && !isConnected(plug.Name));
        return BuildListedPrompt(missing, snapName);
    }

    public static bool SelectionIsReady(
        IEnumerable<McpClientKind> kinds,
        Func<string, bool> isConnected,
        bool insideSnap)
    {
        if (!insideSnap)
        {
            return true;
        }

        foreach (var kind in kinds)
        {
            if (!ClientIsReady(kind, isConnected, insideSnap: true))
            {
                return false;
            }
        }

        return true;
    }

    private static SnapAgentPrompt? BuildListedPrompt(IEnumerable<SnapAgentPlug> missingPlugs, string? snapName)
    {
        var missing = missingPlugs.ToList();
        if (missing.Count == 0)
        {
            return null;
        }

        var name = SnapName(snapName);
        var commands = string.Join(
            Environment.NewLine,
            missing.Select(plug => ConnectCommand(name, plug.Name)));
        return new SnapAgentPrompt(
            StoreExplanation + Environment.NewLine + Environment.NewLine + StoreAlternative,
            commands,
            DownloadLinkText,
            DownloadSectionUrl,
            StoreCommandIntro);
    }

    /// <summary>
    /// Command lines for plugs this client still needs. Null outside a snap and when
    /// every plug for the client is already connected. Other clients are omitted.
    /// </summary>
    public static SnapAgentPrompt? BuildClientPrompt(
        McpClientKind kind,
        Func<string, bool> isConnected,
        string? snapName,
        bool insideSnap)
    {
        if (ClientIsReady(kind, isConnected, insideSnap))
        {
            return null;
        }

        var name = SnapName(snapName);
        var commands = string.Join(
            Environment.NewLine,
            PlugsFor(kind)
                .Where(plug => !isConnected(plug))
                .Select(plug => ConnectCommand(name, plug)));
        return new SnapAgentPrompt(
            $"Run these commands in a terminal so Dodalu can integrate with {ClientLabel(kind)}, then choose Done.",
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

public sealed record SnapAgentPrompt(
    string Message,
    string CopyText,
    string? LinkText = null,
    string? LinkUrl = null,
    string? CommandIntro = null);
