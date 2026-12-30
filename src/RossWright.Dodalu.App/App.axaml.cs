using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using RossWright.MetalChain;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Services.Shell;
using RossWright.Dodalu.App.Services.Updates;
using RossWright.Dodalu.App.Views;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;

namespace RossWright.Dodalu.App;

public sealed partial class App : Application
{
    private ServiceProvider? _services;

    internal static IServiceProvider Services { get; private set; } =
        new UninitializedServiceProvider();

    public override void Initialize()
    {
        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            _ = DodaluLog.ErrorAsync("Unhandled UI dispatcher exception", args.Exception);
            if (args.Exception is InvalidOperationException
                && args.Exception.Message.Contains("Unable to create child window for native control host", StringComparison.OrdinalIgnoreCase))
            {
                args.Handled = true;
            }
        };

        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _services = BuildServices();
            Services = _services;
            desktop.MainWindow = Services.GetRequiredService<MainWindow>();
            desktop.Exit += (_, _) => _services?.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection()
            .AddSingleton<DodaluLookStore>()
            .AddSingleton<DodaluLookSeedService>()
            .AddSingleton<DodaluBoardStore>()
            .AddSingleton<DodaluWorkStore>()
            .AddSingleton<CardNotesStore>()
            .AddSingleton<DodaluProjectCatalog>()
            .AddSingleton<RecentFolderService>()
            .AddSingleton<IRecentProjectsShellList>(_ => RecentProjectsShellList.Create())
            .AddSingleton<DodaluProjectService>()
            .AddSingleton<AppOptionsService>()
            .AddSingleton<BoardUndoService>(sp =>
            {
                var options = sp.GetRequiredService<AppOptionsService>();
                return new BoardUndoService(() =>
                    TimeSpan.FromSeconds(options.Current.ExternalUndoCoalesceSeconds));
            })
            .AddSingleton<ProjectOptionsService>()
            .AddSingleton<ProjectShellSessionService>()
            .AddSingleton<ProjectPaneLayoutService>()
            .AddSingleton<CardDocumentService>()
            .AddSingleton<CardAttachmentService>()
            .AddSingleton<HelpDocumentService>()
            .AddSingleton<BoardWallpaperService>()
            .AddSingleton<WallpaperHistoryService>()
            .AddSingleton<IMcpClientAdapter>(_ => new CodexMcpClientAdapter())
            .AddSingleton<IMcpClientAdapter>(_ => new CursorMcpClientAdapter())
            .AddSingleton<IMcpClientAdapter>(_ => new CopilotMcpClientAdapter())
            .AddSingleton<IMcpClientAdapter>(_ => new ClaudeMcpClientAdapter())
            .AddSingleton<McpRegistrationService>()
            .AddSingleton<AgentGuidanceService>()
            .AddSingleton<AppInstanceCoordinator>()
            .AddSingleton<IAppUpdateService, VelopackUpdateService>()
            .AddTransient<MainWindow>()
            .AddMetalChain();
        services.AddMetalChainHandlers(typeof(MoveCardStageHandler));
        services.AddMetalChainHandlers(typeof(CreateCardHandler));
        services.AddMetalChainHandlers(typeof(UpdateCardHandler));
        services.AddMetalChainHandlers(typeof(ReplaceStagesHandler));
        services.AddMetalChainHandlers(typeof(ReplaceTagsHandler));
        services.AddMetalChainHandlers(typeof(UpdateBoardAppearanceHandler));
        services.AddMetalChainHandlers(typeof(UpdateBoardPreferencesHandler));
        services.AddMetalChainHandlers(typeof(UpdateBoardFeaturesHandler));
        services.AddMetalChainHandlers(typeof(ArchiveCardsHandler));
        services.AddMetalChainHandlers(typeof(DeleteCardsHandler));
        services.AddMetalChainHandlers(typeof(MoveCardsToStageHandler));
        services.AddMetalChainHandlers(typeof(AdjustCardsTagsHandler));
        services.AddMetalChainHandlers(typeof(PutCardsInBucketHandler));
        services.AddMetalChainHandlers(typeof(MoveCardsToParentHandler));
        services.AddMetalChainHandlers(typeof(DeleteBucketHandler));
        services.AddMetalChainHandlers(typeof(GetCardEffortHandler));
        services.AddMetalChainHandlers(typeof(SetCardInitialEstimateHandler));
        services.AddMetalChainHandlers(typeof(AddWorkEntryHandler));
        services.AddMetalChainHandlers(typeof(UpdateWorkEntryHandler));
        services.AddMetalChainHandlers(typeof(DeleteWorkEntryHandler));
        services.AddMetalChainHandlers(typeof(ListCardNotesHandler));
        services.AddMetalChainHandlers(typeof(AddCardNoteHandler));
        services.AddMetalChainHandlers(typeof(DeleteCardNoteHandler));
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
    }

    private sealed class UninitializedServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType)
        {
            throw new InvalidOperationException("Dodalu services are not initialized yet.");
        }
    }
}
