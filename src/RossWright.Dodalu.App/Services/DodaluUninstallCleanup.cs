using RossWright.Dodalu.App.Services.Shell;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Best-effort cleanup for Velopack uninstall FastCallbacks (Windows).
/// Unregisters user-level MCP entries only — never edits project files.
/// </summary>
public static class DodaluUninstallCleanup
{
    public static void Run()
    {
        try
        {
            RunAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            _ = DodaluLog.ErrorAsync("Uninstall cleanup failed", ex);
        }
    }

    public static async Task RunAsync(McpRegistrationService? mcpRegistration = null)
    {
        mcpRegistration ??= new McpRegistrationService(
        [
            new CodexMcpClientAdapter(),
            new CursorMcpClientAdapter(),
            new CopilotMcpClientAdapter(),
            new ClaudeMcpClientAdapter()
        ]);

        try
        {
            await mcpRegistration.UninstallAllAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _ = DodaluLog.ErrorAsync("MCP unregister during uninstall failed", ex);
        }
    }
}
