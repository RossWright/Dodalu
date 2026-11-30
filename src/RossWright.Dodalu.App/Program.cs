using Avalonia;
using Avalonia.Win32;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Services.Shell;
using Velopack;

namespace RossWright.Dodalu.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Chat clients spawn the AppImage / dodalu-mcp with --mcp; skip Velopack + UI.
        if (McpStdioDispatch.TryHandle(args))
        {
            return;
        }

        // MSI custom action / manual: no UI, no Velopack. Same cleanup as Setup uninstall.
        if (LaunchArguments.HasUninstallCleanupFlag(args))
        {
            DodaluUninstallCleanup.Run();
            return;
        }

        // Before any HWND / Velopack UI: same AUMID as shortcutAumid (velopack.Dodalu.App).
        if (OperatingSystem.IsWindows())
        {
            DodaluWindowsShellIds.EnsureProcessAppUserModelId();
        }

        // Defer apply until we explicitly call Apply* so multi-instance "Later" works.
        var velopack = VelopackApp.Build()
            .SetArgs(args)
            .SetAutoApplyOnStartup(false)
            .SetAppUserModelId(DodaluWindowsShellIds.AppUserModelId);
        if (OperatingSystem.IsWindows())
        {
            velopack = velopack
                .OnAfterUpdateFastCallback(_ =>
                {
                    try
                    {
                        var mcp = new McpRegistrationService(
                        [
                            new CodexMcpClientAdapter(),
                            new CursorMcpClientAdapter(),
                            new CopilotMcpClientAdapter(),
                            new ClaudeMcpClientAdapter()
                        ]);
                        mcp.RepairStaleRegistrationsAsync().GetAwaiter().GetResult();
                    }
                    catch
                    {
                        // FastCallback: never block update on MCP repair failure.
                    }
                })
                .OnBeforeUninstallFastCallback(_ => DodaluUninstallCleanup.Run());
        }

        velopack.Run();

        // Parse before UI so --leave-mcp is visible to MCP repair.
        LaunchArguments.Configure(args);

        BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect();

        // Win32-only popup hosting; ignored on Linux/macOS.
        if (OperatingSystem.IsWindows())
        {
            builder = builder.With(new Win32PlatformOptions
            {
                OverlayPopups = true
            });
        }

        return builder
            .WithInterFont()
            .LogToTrace();
    }
}
