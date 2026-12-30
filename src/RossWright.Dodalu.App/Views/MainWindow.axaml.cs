using Avalonia.Input.Platform;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Microsoft.Extensions.DependencyInjection;
using RossWright.MetalChain;
using RossWright.MetalOculus.Avalonia;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Services.Shell;
using RossWright.Dodalu.App.Services.Updates;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class MainWindow : Window
{
    private const double DefaultWindowWidth = 1760;
    private const double DefaultWindowHeight = 960;

    private readonly AppOptionsService _appOptions;
    private readonly DodaluProjectService _projects;
    private readonly ProjectOptionsService _projectOptions;
    private readonly ProjectShellSessionService _shellSessions;
    private readonly ProjectPaneLayoutService _paneLayouts;
    private readonly CardDocumentService _cardDocuments;
    private readonly CardAttachmentService _cardAttachments;
    private readonly CardSpecPasteService _cardSpecPaste;
    private readonly CardClipboardUiService _cardClipboard = new();
    private List<(string Root, string Name, List<(string Id, string Title)> Stages)>? _otherBoardsMenuCache;
    private string? _otherBoardsMenuCacheExcludeRoot;
    private DateTimeOffset _otherBoardsMenuCacheUtc;
    private readonly HelpDocumentService _helpDocuments;
    private readonly BoardWallpaperService _wallpapers;
    private readonly WallpaperHistoryService _wallpaperHistory;
    private readonly DodaluProjectCatalog _projectCatalog;
    private readonly McpRegistrationService _mcpRegistration;
    private readonly AgentGuidanceService _agentGuidance;
    private readonly IAppUpdateService _updates;
    private readonly AppInstanceCoordinator _instances;
    private readonly IMediator _mediator;
    private readonly DodaluBoardStore _boardStore;
    private readonly DodaluWorkStore _workStore;
    private readonly CardNotesStore _notesStore;
    private readonly BoardUndoService _boardUndo;
    private readonly string _instanceId = Guid.NewGuid().ToString("N");
    private readonly DispatcherTimer _catalogHeartbeatTimer;
    private readonly ContentControl _welcomeHost;
    private readonly DockPanel _dashboardShell;
    private readonly Border _projectHeader;
    private readonly ContentControl _projectNameHost;
    private readonly Button _projectRootText;
    private readonly Button _projectBackButton;
    private readonly Button _undoButton;
    private readonly Button _redoButton;
    private readonly StackPanel _undoRedoHost;
    private readonly Button _manageTagsButton;
    private readonly StackPanel _boardSearchHost;
    private readonly Grid _boardSearchBoxHost;
    private readonly TextBox _boardSearchBox;
    private readonly Button _boardSearchClearButton;
    private readonly Button _boardSearchButton;
    private readonly StackPanel _boardSearchIncludeDocsHost;
    private readonly TextBlock _boardSearchIncludeDocsLabel;
    private readonly ToggleSwitch _boardSearchIncludeDocsSwitch;
    private bool _showProjectPath = true;
    private bool _showUndoRedo = true;
    private bool _showBoardTagFilter = true;
    private string _searchChrome = BoardSearchChrome.ToggleSpecs;
    private bool _applyingSearchIncludeSpecs;
    private readonly ToggleButton _boardEditButton;
    private readonly Button _settingsButton;
    private readonly ToggleButton _helpButton;
    private static readonly TimeSpan LocalStateWriteSuppress = TimeSpan.FromMilliseconds(1500);
    /// <summary>
    /// Live card/bucket/stage editor owns the soft-modal. Board re-renders tear down
    /// its PlacementTarget unless we release → refresh → reanchor.
    /// </summary>
    private bool _liveCardEditActive;
    private string? _liveEditCardId;
    private string? _liveEditStageId;
    private DodaluState? _deferredBoardStateAfterLiveEdit;
    private Border? _agentsIcon;
    private Popup? _agentsPopup;
    private AgentsFlyout? _agentsFlyout;
    private readonly Border _agentsDock;
    private readonly Border _agentsDockHeader;
    private readonly ContentControl _agentsHost;
    private readonly Button _agentsDockCloseButton;
    private AboutFlyout? _appSettingsFlyout;
    private Popup? _machineAgentsPopup;
    private BoardEditFlyout? _boardEditFlyout;
    private readonly Border _boardEditDock;
    private readonly Border _boardEditDockHeader;
    private readonly ContentControl _boardEditHost;
    private IInputElement? _boardEditFocusReturn;
    private TaskCompletionSource? _boardEditClosedTcs;
    private readonly MetalOculusPaneContainer _workspacePaneContainer;
    private readonly ContentControl _dashboardContentHost;
    private readonly MetalOculusPane _cardDocumentPanel;
    private readonly Button _cardDocumentBackButton;
    private readonly MetalOculusPane _helpPanel;
    private readonly Button _helpBackButton;
    private readonly Dictionary<MetalOculusPane, IInputElement?> _paneFocusReturn = [];
    private readonly LayoutTransformControl _uiZoomHost;
    private readonly Border _statusBar;
    private readonly TextBlock _statusBoardStatsText;
    private readonly Slider _statusZoomSlider;
    private readonly Button _statusZoomOutButton;
    private readonly TextBlock _statusZoomLabel;
    private readonly Button _statusZoomInButton;
    private ScaleTransform _uiZoomTransform = new() { ScaleX = 1, ScaleY = 1 };
    private double _uiZoom = UiZoomLevels.Default;
    private CancellationTokenSource? _uiZoomSaveCts;
    private bool _syncingZoomControls;
    private string? _currentProjectRoot;
    private bool _boardEditing;

    /// <summary>
    /// Board editing hides the header search cluster. Assign through this property so every
    /// path (gear, Agents pane, tags tab, leaving the board) re-applies header chrome and
    /// cannot leave the search box hidden after editing ends.
    /// </summary>
    private bool _isBoardEditing
    {
        get => _boardEditing;
        set
        {
            if (_boardEditing == value)
            {
                return;
            }

            _boardEditing = value;
            ApplyHeaderChrome();
        }
    }

    private DispatcherTimer? _boardSearchDebounce;
    private CancellationTokenSource? _boardSearchCts;
    private string _projectDisplayName = "";
    private TextBox? _projectTitleEditBox;
    private Action? _commitProjectTitleEdit;
    private ProjectOpenCommandController _projectOpenCommands = null!;
    private ProjectStateWatcherController _projectStateWatcher = null!;
    private ProjectDashboardController _dashboardController = null!;
    private CardDocumentPaneController _cardDocumentPane = null!;
    private HelpPaneController _helpPane = null!;
    private ExternalMarkdownEditorCommandController _externalMarkdownEditor = null!;
    private bool _isShuttingDown;
    private bool _helpLayoutRestored;
    private bool _allowCloseAfterMainWindowPlacementSave;
    private bool _savingMainWindowPlacementForClose;
    private bool _restoringWindowPlacement;
    private bool _trackingWindowGesture;
    private MetalOculusWindowPlacementState? _committedWindowPlacement;
    private MetalOculusWindowPlacementState? _windowGestureBefore;
    private DispatcherTimer? _windowGestureTimer;
    private byte[]? _knownShellJson;
    private bool _paneLayoutsSavedForShutdown;
    private bool _mcpSetupDismissedThisSession;
    // Card document layout / collapsed stages / selection all persist into the same
    // AppData shell session file via load-mutate-save; serialize those so concurrent
    // fire-and-forget saves cannot lose one another's update (card #00042).
    private readonly SemaphoreSlim _shellSessionGate = new(1, 1);

    public MainWindow()
        : this(
            App.Services.GetRequiredService<AppOptionsService>(),
            App.Services.GetRequiredService<DodaluProjectService>(),
            App.Services.GetRequiredService<ProjectOptionsService>(),
            App.Services.GetRequiredService<ProjectShellSessionService>(),
            App.Services.GetRequiredService<ProjectPaneLayoutService>(),
            App.Services.GetRequiredService<CardDocumentService>(),
            App.Services.GetRequiredService<CardAttachmentService>(),
            App.Services.GetRequiredService<HelpDocumentService>(),
            App.Services.GetRequiredService<BoardWallpaperService>(),
            App.Services.GetRequiredService<WallpaperHistoryService>(),
            App.Services.GetRequiredService<DodaluProjectCatalog>(),
            App.Services.GetRequiredService<McpRegistrationService>(),
            App.Services.GetRequiredService<AgentGuidanceService>(),
            App.Services.GetRequiredService<IAppUpdateService>(),
            App.Services.GetRequiredService<AppInstanceCoordinator>(),
            App.Services.GetRequiredService<IMediator>(),
            App.Services.GetRequiredService<DodaluBoardStore>(),
            App.Services.GetRequiredService<DodaluWorkStore>(),
            App.Services.GetRequiredService<CardNotesStore>(),
            App.Services.GetRequiredService<BoardUndoService>())
    {
    }

    public MainWindow(
        AppOptionsService appOptions,
        DodaluProjectService projects,
        ProjectOptionsService projectOptions,
        ProjectShellSessionService shellSessions,
        ProjectPaneLayoutService paneLayouts,
        CardDocumentService cardDocuments,
        CardAttachmentService cardAttachments,
        HelpDocumentService helpDocuments,
        BoardWallpaperService wallpapers,
        WallpaperHistoryService wallpaperHistory,
        DodaluProjectCatalog projectCatalog,
        McpRegistrationService mcpRegistration,
        AgentGuidanceService agentGuidance,
        IAppUpdateService updates,
        AppInstanceCoordinator instances,
        IMediator mediator,
        DodaluBoardStore boardStore,
        DodaluWorkStore workStore,
        CardNotesStore notesStore,
        BoardUndoService boardUndo)
    {
        _appOptions = appOptions;
        _projects = projects;
        _projectOptions = projectOptions;
        _shellSessions = shellSessions;
        _paneLayouts = paneLayouts;
        _cardDocuments = cardDocuments;
        _cardAttachments = cardAttachments;
        _cardSpecPaste = new CardSpecPasteService(cardAttachments);
        _helpDocuments = helpDocuments;
        _wallpapers = wallpapers;
        _wallpaperHistory = wallpaperHistory;
        _projectCatalog = projectCatalog;
        _mcpRegistration = mcpRegistration;
        _agentGuidance = agentGuidance;
        _updates = updates;
        _instances = instances;
        _mediator = mediator;
        _boardStore = boardStore;
        _workStore = workStore;
        _notesStore = notesStore;
        _boardUndo = boardUndo;

        InitializeComponent();

        _welcomeHost = this.FindControl<ContentControl>("WelcomeHost")!;
        _dashboardShell = this.FindControl<DockPanel>("DashboardShell")!;
        _projectHeader = this.FindControl<Border>("ProjectHeader")!;
        _projectBackButton = this.FindControl<Button>("ProjectBackButton")!;
        _projectNameHost = this.FindControl<ContentControl>("ProjectNameHost")!;
        _projectRootText = this.FindControl<Button>("ProjectRootText")!;
        _projectRootText.Click += (_, _) => FolderReveal.TryOpen(_currentProjectRoot);
        _undoButton = this.FindControl<Button>("UndoButton")!;
        _redoButton = this.FindControl<Button>("RedoButton")!;
        _undoRedoHost = this.FindControl<StackPanel>("UndoRedoHost")!;
        _manageTagsButton = this.FindControl<Button>("ManageTagsButton")!;
        _boardSearchHost = this.FindControl<StackPanel>("BoardSearchHost")!;
        _boardSearchBoxHost = this.FindControl<Grid>("BoardSearchBoxHost")!;
        _boardSearchBox = this.FindControl<TextBox>("BoardSearchBox")!;
        _boardSearchClearButton = this.FindControl<Button>("BoardSearchClearButton")!;
        _boardSearchButton = this.FindControl<Button>("BoardSearchButton")!;
        _boardSearchIncludeDocsHost = this.FindControl<StackPanel>("BoardSearchIncludeDocsHost")!;
        _boardSearchIncludeDocsLabel = this.FindControl<TextBlock>("BoardSearchIncludeDocsLabel")!;
        _boardSearchIncludeDocsSwitch = this.FindControl<ToggleSwitch>("BoardSearchIncludeDocsSwitch")!;
        _boardEditButton = this.FindControl<ToggleButton>("BoardEditButton")!;
        _settingsButton = this.FindControl<Button>("SettingsButton")!;
        _helpButton = this.FindControl<ToggleButton>("HelpButton")!;
        _workspacePaneContainer = this.FindControl<MetalOculusPaneContainer>("WorkspacePaneContainer")!;
        _dashboardContentHost = this.FindControl<ContentControl>("DashboardContentHost")!;
        _boardEditDock = this.FindControl<Border>("BoardEditDock")!;
        _boardEditDockHeader = this.FindControl<Border>("BoardEditDockHeader")!;
        _boardEditHost = this.FindControl<ContentControl>("BoardEditHost")!;
        _agentsDock = this.FindControl<Border>("AgentsDock")!;
        _agentsDockHeader = this.FindControl<Border>("AgentsDockHeader")!;
        _agentsHost = this.FindControl<ContentControl>("AgentsHost")!;
        _agentsDockCloseButton = this.FindControl<Button>("AgentsDockCloseButton")!;
        _agentsDockCloseButton.Click += async (_, _) => await CloseAgentsPaneAsync();
        _cardDocumentPanel = this.FindControl<MetalOculusPane>("CardDocumentPanel")!;
        _cardDocumentBackButton = this.FindControl<Button>("CardDocumentBackButton")!;
        _helpPanel = this.FindControl<MetalOculusPane>("HelpPanel")!;
        _helpBackButton = this.FindControl<Button>("HelpBackButton")!;
        _uiZoomHost = this.FindControl<LayoutTransformControl>("UiZoomHost")
            ?? throw new InvalidOperationException("UiZoomHost missing from MainWindow.");
        if (_uiZoomHost.LayoutTransform is ScaleTransform existingZoom)
        {
            _uiZoomTransform = existingZoom;
        }
        else
        {
            _uiZoomHost.LayoutTransform = _uiZoomTransform;
        }

        _statusBar = this.FindControl<Border>("StatusBar")!;
        _statusBoardStatsText = this.FindControl<TextBlock>("StatusBoardStatsText")!;
        _statusZoomSlider = this.FindControl<Slider>("StatusZoomSlider")!;
        _statusZoomOutButton = this.FindControl<Button>("StatusZoomOutButton")!;
        _statusZoomLabel = this.FindControl<TextBlock>("StatusZoomLabel")!;
        _statusZoomInButton = this.FindControl<Button>("StatusZoomInButton")!;
        ConfigureStatusBar();

        _cardDocumentPanel.SaveLayoutAsync = SaveCardDocumentLayoutAsync;
        _cardDocumentPanel.CloseRequested += (_, _) => CompleteCardDocumentClose();
        _helpPanel.SaveLayoutAsync = SaveHelpLayoutAsync;
        _helpPanel.CloseRequested += (_, _) => CompleteHelpClose();
        AddHandler(
            InputElement.PointerPressedEvent,
            OnProjectTitleEditPointerPressed,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        AddHandler(
            InputElement.KeyDownEvent,
            OnBoardUndoRedoKeyDown,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        AddHandler(
            InputElement.KeyDownEvent,
            OnCardClipboardKeyDown,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        AddHandler(
            InputElement.KeyDownEvent,
            OnAttachmentPasteKeyDown,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnWindowCardClipboardDragOver, handledEventsToo: true);
        AddHandler(DragDrop.DropEvent, OnWindowCardClipboardDrop, handledEventsToo: true);
        AddHandler(
            InputElement.KeyDownEvent,
            OnHelpKeyDown,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        AddHandler(
            InputElement.KeyDownEvent,
            OnUiZoomKeyDown,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        AddHandler(
            InputElement.KeyDownEvent,
            OnDashboardKeyboardNavigate,
            RoutingStrategies.Tunnel);
        AddHandler(
            InputElement.PointerWheelChangedEvent,
            OnUiZoomPointerWheel,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);

        var projectShell = new ProjectShellController(
            _appOptions,
            _projects,
            _projectOptions);
        _projectOpenCommands = new ProjectOpenCommandController(projectShell);
        _projectStateWatcher = new ProjectStateWatcherController(_projects);
        _projectStateWatcher.StateReloaded += async (_, args) =>
            await OnForeignBoardStateReloadedAsync(args.ProjectRoot, args.State);
        _boardStore.BeforePersist = OnBoardPersist;
        _workStore.BeforeUpdate = OnWorkBeforeUpdate;
        _boardStore.LookStore.BeforeSave = OnLookBeforeSave;
        _projects.ShellBeforeSave = OnShellBeforeSave;
        _appOptions.BeforeChromeChange = OnAppChromeBeforeChange;
        _boardUndo.Changed += (_, _) => Dispatcher.UIThread.Post(UpdateUndoRedoButtons);
        _dashboardController = new ProjectDashboardController(_projects, _mediator, _cardDocuments);
        _cardDocumentPane = new CardDocumentPaneController(_cardDocuments);
        _cardDocumentPane.NavigationRequested += async (_, args) => await NavigateCardDocumentAsync(args.Href);
        _cardDocumentPane.DocumentDeleted += (_, _) => CloseCardDocument();
        _helpPane = new HelpPaneController(_helpDocuments);
        _helpPane.NavigationRequested += async (_, args) => await NavigateHelpAsync(args.Href);
        _externalMarkdownEditor = new ExternalMarkdownEditorCommandController(_appOptions);
        _workspacePaneContainer.ConfigurePanes();

        _catalogHeartbeatTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(45)
        };
        _catalogHeartbeatTimer.Tick += async (_, _) => await HeartbeatCatalogAsync();

        // Prefer multi-res .ico over PNG so Win32 ICON_BIG (taskbar) is valid.
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Dodalu/Assets/logo.ico")));
        Background = AppBackgroundBrush();
        ConfigureStaticShellControls();
        if (OperatingSystem.IsWindows())
        {
            WindowsTaskbarIcon.ApplyToMainWindowWhenReady(this);
        }

        Opened += async (_, _) =>
        {
            if (OperatingSystem.IsWindows())
            {
                // Avalonia may re-apply Window.Icon after first layout; pin exe icons again.
                WindowsTaskbarIcon.ApplyFromProcessExecutable(this);
            }

            await _appOptions.LoadAsync();
            ApplyAppTheme(_appOptions.Current.ThemeMode);
            RebuildZoomControls();
            ApplyUiZoom(_appOptions.Current.UiZoom, persist: false);
            RestoreHelpLayout();
            _instances.Register();
            RestoreMainWindowPlacement();
            StartWindowGestureTracking();
            await MaybePromptForUpdateAsync();
            await OpenFromLaunchOrWelcomeAsync();
        };
        Closing += OnMainWindowClosing;
        Closed += OnMainWindowClosed;
        ActualThemeVariantChanged += (_, _) =>
        {
            // Brush-only: do not rebuild Welcome/Dashboard here. ShowWelcomeAsync would
            // recreate the page and tear down an open Settings soft-modal mid theme pick.
            Background = AppBackgroundBrush();
            ApplyShellThemeBrushes();
        };
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <summary>
    /// Persist layout, release project resources, then apply a deferred update when this
    /// is the last instance. Must run from <see cref="OnMainWindowClosing"/> (awaited)
    /// — not from <c>Closed</c> — or Velopack never gets a chance to apply.
    /// </summary>
    private async Task<bool> PrepareExitAndMaybeApplyDeferredUpdateAsync()
    {
        _isShuttingDown = true;
        _catalogHeartbeatTimer.Stop();
        await UnregisterCatalogAsync();
        _projectStateWatcher.Dispose();

        if (!_paneLayoutsSavedForShutdown)
        {
            await SavePaneLayoutsForShutdownAsync();
        }

        CloseCardDocument();
        CloseHelp(closeFloatingWindow: false);

        var isLast = _instances.UnregisterAndIsLastInstance();
        if (!isLast || !_updates.HasDeferredUpdate)
        {
            return false;
        }

        try
        {
            // Does not return when Velopack starts the updater.
            return _updates.TryApplyDeferredOnLastInstanceExit();
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not apply deferred Dodalu update", ex);
            return false;
        }
    }

    private void OnMainWindowClosed(object? sender, EventArgs e)
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    private async Task MaybePromptForUpdateAsync()
    {
        try
        {
            var settings = _appOptions.Current;
            var mode = WhenUpdateAvailableModes.Normalize(
                settings.WhenUpdateAvailable,
                settings.AutoCheckUpdatesOnStart);
            if (!SelfUpdateCapability.ShouldCheckOnStart(
                    mode,
                    _updates.InAppSelfUpdateAvailable,
                    VelopackUpdateService.IsSnapInstall,
                    SelfUpdateCapability.LooksLikeMacAppBundle(AppContext.BaseDirectory),
                    SelfUpdateCapability.HasNoSelfUpdateSidecar(AppContext.BaseDirectory),
                    _updates.UpdateChecksAllowed))
            {
                return;
            }

            await PromptForUpdateIfAvailableAsync(
                interactiveIfNone: false,
                honorPreference: true);
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not check for Dodalu updates", ex);
        }
    }

    /// <summary>
    /// Runs an update check and, when an update exists, prompts or applies
    /// according to Settings. Manual Check always prompts (or reports up to date).
    /// </summary>
    private async Task PromptForUpdateIfAvailableAsync(
        bool interactiveIfNone,
        bool honorPreference = false)
    {
        var result = await _updates.CheckForUpdateAsync();
        if (result.Update is null)
        {
            if (interactiveIfNone)
            {
                await ConfirmDialog.ShowMessageAsync(
                    this,
                    "Updates",
                    result.StatusMessage,
                    "OK");
            }

            return;
        }

        var canApply = _updates.InAppSelfUpdateAvailable;
        var mode = WhenUpdateAvailableModes.Effective(
            _appOptions.Current.WhenUpdateAvailable,
            canApply,
            _appOptions.Current.AutoCheckUpdatesOnStart);

        if (honorPreference && canApply)
        {
            if (mode == WhenUpdateAvailableModes.InstallNow)
            {
                await ApplyUpdateNowAsync(result.Update);
                return;
            }

            if (mode == WhenUpdateAvailableModes.InstallOnQuit)
            {
                await DeferUpdateUntilExitAsync(result.Update);
                return;
            }
        }

        var outcome = await UpdateAvailableDialog.ShowAsync(
            this,
            result.Update,
            canApply,
            _updates.CanSaveManualInstaller);
        switch (outcome)
        {
            case UpdatePromptOutcome.UpdateNow:
                await ApplyUpdateNowAsync(result.Update);
                return;
            case UpdatePromptOutcome.UpdateOnExit:
                await DeferUpdateUntilExitAsync(result.Update);
                return;
            case UpdatePromptOutcome.SaveInstaller:
                await SaveManualInstallerAsync(result.Update);
                return;
            default:
                return;
        }
    }

    private async Task SaveManualInstallerAsync(AppUpdateInfo update)
    {
        var fileName = update.ManualInstallerFileName
                       ?? $"Dodalu-{update.Version}-win-x64.msi";
        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = ".msi";
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Dodalu installer",
            SuggestedFileName = fileName,
            DefaultExtension = ext.TrimStart('.'),
            FileTypeChoices =
            [
                new FilePickerFileType("Installer")
                {
                    Patterns = [$"*{ext}"]
                }
            ]
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await UpdateProgressDialog.RunAsync(
                this,
                $"Downloading Dodalu {update.Version}…",
                async progress =>
                {
                    var downloadProgress = new Progress<int>(progress.SetDownloadProgress);
                    await _updates.DownloadManualInstallerAsync(
                        update,
                        path,
                        downloadProgress);
                    progress.SetIndeterminate("Download complete.");
                });

            await ConfirmDialog.ShowMessageAsync(
                this,
                "Updates",
                $"Saved {Path.GetFileName(path)}. Dodalu did not run it — install it when you are ready.",
                "OK");
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not save Dodalu installer", ex);
            await ConfirmDialog.ShowMessageAsync(
                this,
                "Updates",
                $"Could not save the installer: {ex.Message}",
                "OK");
        }
    }

    private async Task ApplyUpdateNowAsync(AppUpdateInfo update)
    {
        try
        {
            await UpdateProgressDialog.RunAsync(
                this,
                $"Downloading Dodalu {update.Version}…",
                async progress =>
                {
                    var downloadProgress = new Progress<int>(progress.SetDownloadProgress);
                    var phase = new Progress<string>(status => progress.SetIndeterminate(status));
                    if (!_updates.CanApplyWithoutElevation)
                    {
                        progress.SetStatus(
                            $"Downloading Dodalu {update.Version}…",
                            "A password prompt may appear when applying — approve it to finish.");
                    }

                    await _updates.ApplyAndRestartAsync(
                        update,
                        downloadProgress,
                        phase);
                });
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not apply Dodalu update", ex);
            await ConfirmDialog.ShowMessageAsync(
                this,
                "Updates",
                $"Could not install the update: {ex.Message}",
                "OK");
        }
    }

    private async Task DeferUpdateUntilExitAsync(AppUpdateInfo update)
    {
        try
        {
            await UpdateProgressDialog.RunAsync(
                this,
                $"Downloading Dodalu {update.Version}…",
                async progress =>
                {
                    var downloadProgress = new Progress<int>(progress.SetDownloadProgress);
                    await _updates.DownloadAndDeferUntilExitAsync(
                        update,
                        downloadProgress);
                    progress.SetIndeterminate("Download complete.");
                });

            await ConfirmDialog.ShowMessageAsync(
                this,
                "Updates",
                _updates.CanApplyWithoutElevation
                    ? "Update downloaded. It will install when the last Dodalu window closes."
                    : "Update downloaded. When Dodalu exits you may be asked for your password "
                      + "to replace the AppImage under /opt. Approve that prompt to finish updating.",
                "OK");
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not download update for exit apply", ex);
            await ConfirmDialog.ShowMessageAsync(
                this,
                "Updates",
                $"Could not download the update: {ex.Message}",
                "OK");
        }
    }

    private async Task AttachFilesToCardAsync(
        string projectRoot,
        string cardId,
        IReadOnlyList<string> absolutePaths)
    {
        if (absolutePaths.Count == 0)
        {
            return;
        }

        var needsCopy = AttachmentCopySizing.PathsNeedingCopy(projectRoot, absolutePaths);
        if (needsCopy.Count > 0
            && !await ConfirmAttachmentCopyAsync(
                projectRoot,
                AttachmentCopySizing.Measure(needsCopy),
                launcher: null))
        {
            return;
        }

        _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
        var result = await _cardAttachments.AddFilesDetailedAsync(
            projectRoot,
            cardId,
            absolutePaths,
            CardAttachmentSources.Drop);
        if (result.Added.Count == 0)
        {
            return;
        }

        var state = await _projects.LoadStateAsync(projectRoot);
        await RefreshDashboardStateAsync(projectRoot, state);
    }

    private Task<bool> ConfirmAttachmentCopyAsync(
        string projectRoot,
        IReadOnlyList<AttachmentCopySizing.Entry> entries,
        Control? launcher)
    {
        // Copies are intentional (card folder ownership); no size gate.
        _ = projectRoot;
        _ = entries;
        _ = launcher;
        return Task.FromResult(true);
    }

    private void WireCardDocumentPaneForProject(string projectRoot)
    {
        _cardDocumentPane.ProjectRoot = projectRoot;
        _cardDocumentPane.TryBuildPasteMarkdownAsync = async cardId =>
            await TryBuildSpecPasteMarkdownAsync(projectRoot, cardId);
        _cardDocumentPane.TryBuildDropMarkdownAsync = async (cardId, transfer) =>
            await TryBuildSpecDropMarkdownAsync(projectRoot, cardId, transfer);
    }

    private async Task<string?> TryBuildSpecPasteMarkdownAsync(string projectRoot, string cardId)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return null;
        }

        _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
        var markdown = await _cardSpecPaste.TryBuildPasteMarkdownAsync(
            projectRoot,
            cardId,
            clipboard,
            entries => ConfirmAttachmentCopyAsync(projectRoot, entries, launcher: null));
        if (markdown is not null)
        {
            await CaptureBoardStateAfterLocalWriteAsync(projectRoot);
        }

        return markdown;
    }

    private async Task<string?> TryBuildSpecDropMarkdownAsync(
        string projectRoot,
        string cardId,
        IDataTransfer transfer)
    {
        _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
        var markdown = await _cardSpecPaste.TryBuildDropMarkdownAsync(
            projectRoot,
            cardId,
            transfer,
            entries => ConfirmAttachmentCopyAsync(projectRoot, entries, launcher: null));
        if (markdown is not null)
        {
            await CaptureBoardStateAfterLocalWriteAsync(projectRoot);
        }

        return markdown;
    }

    private async void OnCardClipboardKeyDown(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl || e.Handled)
        {
            return;
        }

        if (e.Key is not (Key.C or Key.X or Key.V))
        {
            return;
        }

        if (KeyboardFocusNavigation.IsTypingSurface(FocusManager?.GetFocusedElement()))
        {
            return;
        }

        if (_dashboardContentHost.Content is not DashboardView dashboard
            || string.IsNullOrWhiteSpace(_currentProjectRoot)
            || dashboard.IsBoardEditing)
        {
            return;
        }

        // Spec: when cards are selected, board clipboard wins even over Spec/title focus.
        if (e.Key is Key.C or Key.X)
        {
            if (!dashboard.HasCardSelection)
            {
                return;
            }

            e.Handled = true;
            if (e.Key == Key.C)
            {
                await CopyCardsToClipboardAsync(_currentProjectRoot, dashboard.SelectedCardIds);
            }
            else
            {
                await CutCardsToClipboardAsync(_currentProjectRoot, dashboard.SelectedCardIds);
            }

            return;
        }

        // Paste: prefer Dodalu card MIME when present.
        var clipboard = Clipboard;
        if (clipboard is null)
        {
            return;
        }

        var payload = await _cardClipboard.TryReadAsync(clipboard);
        if (payload is null)
        {
            return;
        }

        e.Handled = true;
        var target = dashboard.ResolvePasteTarget(
            preferSelectionParent: true,
            allowPointerFallback: true);
        await PasteCardsFromClipboardAsync(_currentProjectRoot, target, launcher: null);
    }

    private void OnWindowCardClipboardDragOver(object? sender, DragEventArgs e)
    {
        var text = e.DataTransfer?.TryGetText();
        if (!string.IsNullOrWhiteSpace(text)
            && text.StartsWith("dodalu-column:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (CardClipboardUiService.CanAcceptCardClipboardDrag(e.DataTransfer))
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private async void OnWindowCardClipboardDrop(object? sender, DragEventArgs e)
    {
        if (e.Handled
            || string.IsNullOrWhiteSpace(_currentProjectRoot)
            || _dashboardContentHost.Content is not DashboardView dashboard)
        {
            return;
        }

        var payload = CardClipboardUiService.TryReadFromDataTransfer(e.DataTransfer);
        if (payload is null)
        {
            return;
        }

        e.Handled = true;
        e.DragEffects = DragDropEffects.Copy;
        var target = dashboard.ResolveDropTargetAt(e.GetPosition(dashboard));
        await ApplyClipboardPasteAsync(
            _currentProjectRoot,
            payload,
            target,
            clipboard: null,
            launcher: this);
    }

    private async Task CutCardsToClipboardAsync(string projectRoot, IReadOnlyList<string> cardIds)
    {
        var clipboard = Clipboard;
        if (clipboard is null || cardIds.Count == 0)
        {
            return;
        }

        try
        {
            var payload = await _cardClipboard.Operations.BuildPayloadAsync(projectRoot, cardIds, "cut");
            await _cardClipboard.WriteAsync(clipboard, payload);
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(this, "Could not cut cards", ex.Message, "OK");
        }
    }

    private async Task CopyCardsToClipboardAsync(string projectRoot, IReadOnlyList<string> cardIds)
    {
        var clipboard = Clipboard;
        if (clipboard is null || cardIds.Count == 0)
        {
            return;
        }

        try
        {
            var payload = await _cardClipboard.Operations.BuildPayloadAsync(projectRoot, cardIds, "copy");
            await _cardClipboard.WriteAsync(clipboard, payload);
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(this, "Could not copy cards", ex.Message, "OK");
        }
    }

    private async Task PasteCardsFromClipboardAsync(
        string projectRoot,
        CardClipboardPasteTarget target,
        Control? launcher)
    {
        var clipboard = Clipboard;
        if (clipboard is null)
        {
            return;
        }

        var payload = await _cardClipboard.TryReadAsync(clipboard);
        if (payload is null)
        {
            return;
        }

        await ApplyClipboardPasteAsync(projectRoot, payload, target, clipboard, launcher);
    }

    private async Task CopyCardsToDestinationAsync(
        string sourceProjectRoot,
        IReadOnlyList<string> cardIds,
        string destinationProjectRoot,
        string targetStageId,
        Control? launcher)
    {
        try
        {
            var payload = await _cardClipboard.Operations.BuildPayloadAsync(
                sourceProjectRoot,
                cardIds,
                "copy");
            await ApplyClipboardPasteAsync(
                destinationProjectRoot,
                payload,
                new CardClipboardPasteTarget { Parent = CardParent.ForStage(targetStageId) },
                clipboard: null,
                launcher);
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(this, "Could not copy cards", ex.Message, "OK");
        }
    }

    private async Task ApplyClipboardPasteAsync(
        string destinationProjectRoot,
        CardClipboardPayload payload,
        CardClipboardPasteTarget target,
        IClipboard? clipboard,
        Control? launcher)
    {
        try
        {
            _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
            var result = await _cardClipboard.Operations.PasteAsync(
                destinationProjectRoot,
                payload,
                target);
            if (!result.Ok)
            {
                await ConfirmDialog.ShowMessageAsync(
                    this,
                    "Could not paste cards",
                    result.Error ?? "Paste failed.",
                    "OK");
                return;
            }

            if (result.ConvertedCutToCopy && clipboard is not null)
            {
                await _cardClipboard.WriteAsync(clipboard, payload.CloneAsCopy());
            }

            if (result.Failures.Count > 0)
            {
                await ConfirmDialog.ShowMessageAsync(
                    this,
                    "Paste partially completed",
                    string.Join(Environment.NewLine, result.Failures),
                    "OK");
            }

            if (string.Equals(
                    Path.GetFullPath(destinationProjectRoot),
                    Path.GetFullPath(_currentProjectRoot ?? ""),
                    StringComparison.OrdinalIgnoreCase))
            {
                var state = await _projects.LoadStateAsync(destinationProjectRoot);
                await RefreshDashboardStateAsync(destinationProjectRoot, state);
            }
            else if (payload.IsCut
                && !string.IsNullOrWhiteSpace(_currentProjectRoot)
                && payload.IsSameProject(_currentProjectRoot))
            {
                var state = await _projects.LoadStateAsync(_currentProjectRoot);
                await RefreshDashboardStateAsync(_currentProjectRoot, state);
            }
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(this, "Could not paste cards", ex.Message, "OK");
        }
    }

    private async Task PopulateOtherBoardsCopyToMenuAsync(
        string currentProjectRoot,
        OtherBoardsCopyToMenuEventArgs args)
    {
        // Already filled for this context menu — do not Clear while nested flyouts may open.
        if (args.Menu.Items.Count > 0
            && args.Menu.Items.OfType<MenuItem>().All(item =>
                item.Header is not string header
                || (!header.Contains("loading", StringComparison.OrdinalIgnoreCase)
                    && !header.Contains("no other boards", StringComparison.OrdinalIgnoreCase))))
        {
            return;
        }

        await EnsureOtherBoardsMenuCacheAsync(currentProjectRoot);

        var built = new List<MenuItem>();
        foreach (var board in _otherBoardsMenuCache
                     ?? Enumerable.Empty<(string Root, string Name, List<(string Id, string Title)> Stages)>())
        {
            var destRoot = board.Root;
            var boardItem = new MenuItem { Header = board.Name };
            foreach (var stage in board.Stages)
            {
                var targetStageId = stage.Id;
                var stageItem = new MenuItem { Header = stage.Title };
                stageItem.Click += async (_, _) =>
                    await CopyCardsToDestinationAsync(
                        currentProjectRoot,
                        args.CardIds,
                        destRoot,
                        targetStageId,
                        args.Launcher);
                boardItem.Items.Add(stageItem);
            }

            if (boardItem.Items.Count > 0)
            {
                built.Add(boardItem);
            }
        }

        args.Menu.Items.Clear();
        if (built.Count == 0)
        {
            args.Menu.Items.Add(new MenuItem { Header = "(no other boards)", IsEnabled = false });
            return;
        }

        foreach (var item in built)
        {
            args.Menu.Items.Add(item);
        }
    }

    private async Task EnsureOtherBoardsMenuCacheAsync(string currentProjectRoot)
    {
        var exclude = Path.GetFullPath(currentProjectRoot);
        if (_otherBoardsMenuCache is not null
            && string.Equals(_otherBoardsMenuCacheExcludeRoot, exclude, StringComparison.OrdinalIgnoreCase)
            && DateTimeOffset.UtcNow - _otherBoardsMenuCacheUtc < TimeSpan.FromSeconds(45))
        {
            return;
        }

        await _appOptions.EnsureLoadedAsync();
        var knownRoots = _appOptions.Current.KnownBoards
            .Where(root =>
                !string.IsNullOrWhiteSpace(root)
                && Directory.Exists(root)
                && File.Exists(Path.Combine(root, DodaluBoardStore.ContentFileName))
                && !string.Equals(
                    Path.GetFullPath(root),
                    exclude,
                    StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var boardEntries = new List<(string Root, string Name, List<(string Id, string Title)> Stages)>();
        foreach (var rootPath in knownRoots)
        {
            try
            {
                var state = await _projects.LoadStateAsync(rootPath);
                var name = string.IsNullOrWhiteSpace(state.DisplayName)
                    ? new DirectoryInfo(rootPath).Name
                    : state.DisplayName;
                var stages = state.Stages
                    .OrderBy(s => s.Index)
                    .Select(s => (s.Id, BoardColorPalette.DisplayStageTitle(s.Title)))
                    .ToList();
                boardEntries.Add((rootPath, name, stages));
            }
            catch
            {
                // Hide stale/unreadable boards.
            }
        }

        _otherBoardsMenuCache = boardEntries
            .OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _otherBoardsMenuCacheExcludeRoot = exclude;
        _otherBoardsMenuCacheUtc = DateTimeOffset.UtcNow;
    }

    private async void OnAttachmentPasteKeyDown(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl || e.Key != Key.V || e.Handled)
        {
            return;
        }

        if (KeyboardFocusNavigation.IsTypingSurface(FocusManager?.GetFocusedElement()))
        {
            return;
        }

        if (_dashboardContentHost.Content is not DashboardView dashboard)
        {
            return;
        }

        var cardId = dashboard.LastSelectedCardId;
        if (string.IsNullOrWhiteSpace(cardId))
        {
            return;
        }

        if (_liveCardEditActive)
        {
            return;
        }

        var projectRoot = _currentProjectRoot;
        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            return;
        }

        var clipboard = Clipboard;
        if (clipboard is null)
        {
            return;
        }

        var paths = await AttachmentInputPaths.FromClipboardAsync(clipboard);
        if (paths.Count > 0)
        {
            e.Handled = true;
            await AttachFilesToCardAsync(projectRoot, cardId, paths);
            return;
        }

        var bitmap = await clipboard.TryGetBitmapAsync();
        if (bitmap is null)
        {
            return;
        }

        await using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        var bytes = stream.ToArray();
        if (bytes.Length == 0)
        {
            return;
        }

        e.Handled = true;
        if (!await ConfirmAttachmentCopyAsync(
                projectRoot,
                [new AttachmentCopySizing.Entry("", "Pasted image", bytes.Length)],
                launcher: null))
        {
            return;
        }

        _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
        await _cardAttachments.AddImageBytesAsync(projectRoot, cardId, bytes, ".png");
        var state = await _projects.LoadStateAsync(projectRoot);
        await RefreshDashboardStateAsync(projectRoot, state);
    }

    private void ConfigureStatusBar()
    {
        _statusZoomSlider.PropertyChanged += (_, e) =>
        {
            if (_syncingZoomControls || e.Property != RangeBase.ValueProperty)
            {
                return;
            }

            ApplyUiZoom(_statusZoomSlider.Value / 100.0);
        };
        _statusZoomOutButton.Click += (_, _) => ApplyUiZoom(UiZoomLevels.StepDown(_uiZoom));
        _statusZoomInButton.Click += (_, _) => ApplyUiZoom(UiZoomLevels.StepUp(_uiZoom));
        RebuildZoomControls();
        RefreshStatusBoardStats(null);
    }

    private void RebuildZoomControls()
    {
        _syncingZoomControls = true;
        try
        {
            _statusZoomSlider.Minimum = UiZoomLevels.Min * 100;
            _statusZoomSlider.Maximum = UiZoomLevels.Max * 100;
            _statusZoomSlider.TickFrequency = UiZoomLevels.Step * 100;
            SyncZoomControlsFromZoom();
        }
        finally
        {
            _syncingZoomControls = false;
        }
    }

    private void SyncZoomControlsFromZoom()
    {
        var wasSyncing = _syncingZoomControls;
        _syncingZoomControls = true;
        try
        {
            _statusZoomSlider.Value = _uiZoom * 100;
            _statusZoomLabel.Text = FormatZoomPercentLabel(_uiZoom);
            _statusZoomOutButton.IsEnabled = _uiZoom > UiZoomLevels.Min + 0.001;
            _statusZoomInButton.IsEnabled = _uiZoom < UiZoomLevels.Max - 0.001;
        }
        finally
        {
            _syncingZoomControls = wasSyncing;
        }
    }

    private static string FormatZoomPercentLabel(double zoom) =>
        $"{Math.Round(zoom * 100, MidpointRounding.AwayFromZero):0}%";

    private void RefreshStatusBoardStats(DodaluState? state)
    {
        if (state is null || string.IsNullOrWhiteSpace(_currentProjectRoot))
        {
            _statusBoardStatsText.Text = "";
            return;
        }

        var totalCards = state.Cards.Count;
        var activeCards = state.Cards.Count(card => !card.IsArchived);
        var cardsLabel = state.Features.UsesCardArchive && totalCards != activeCards
            ? $"{activeCards} cards ({totalCards - activeCards} archived)"
            : $"{activeCards} cards";

        var updated = "";
        try
        {
            var statePath = _boardStore.GetContentPath(_currentProjectRoot);
            if (File.Exists(statePath))
            {
                var local = File.GetLastWriteTime(statePath);
                updated = $" · Updated {local:g}";
            }
        }
        catch
        {
            // Stats stay useful without mtime.
        }

        _statusBoardStatsText.Text = cardsLabel + updated;
    }

    private void ConfigureStaticShellControls()
    {
        ConfigureIconButton(_undoButton, UndoIconPath, "Undo (Ctrl+Z)", 18);
        _undoButton.Click += async (_, _) => await UndoBoardAsync();
        ConfigureIconButton(_redoButton, RedoIconPath, "Redo (Ctrl+Shift+Z)", 18);
        _redoButton.Click += async (_, _) => await RedoBoardAsync();

        ConfigureIconButton(_manageTagsButton, TagIconPath, "Filter board by tags", 18);
        _manageTagsButton.Click += (_, _) =>
        {
            if (_dashboardContentHost.Content is DashboardView dashboard)
            {
                dashboard.ShowBoardTagFilter(_manageTagsButton);
            }
        };

        ConfigureBoardSearchControls();

        ConfigureIconButton(_boardEditButton, GearIconPath, "Edit board", 18);
        _boardEditButton.IsCheckedChanged += async (_, _) =>
        {
            var editing = _boardEditButton.IsChecked == true;
            if (editing == _isBoardEditing)
            {
                return;
            }

            _isBoardEditing = editing;
            UpdateBoardEditButtonAppearance();
            UpdateHeaderToolVisibility();
            if (!_isBoardEditing)
            {
                _commitProjectTitleEdit?.Invoke();
                await CloseBoardEditPaneAsync();
            }

            UpdateProjectTitleDisplay();
            UpdateBoardSearchChrome();
            if (_dashboardContentHost.Content is DashboardView dashboard)
            {
                dashboard.IsBoardEditing = _isBoardEditing;
            }

            if (_isBoardEditing)
            {
                await OpenBoardEditPaneAsync();
            }
        };

        ConfigureAgentsButton(_settingsButton, "Agents");
        _settingsButton.Click += async (_, _) => await OpenBoardSettingsAsync();

        ConfigureIconButton(_helpButton, HelpIconPath, "Help for this board (F1)", 18);
        _helpButton.Click += async (_, _) => await ToggleHelpAsync(HelpDocumentService.BoardPage);

        ConfigureIconButton(_projectBackButton, BackIconPath, "Back to projects (Ctrl+click opens Boards in a new window)", 18);
        KeyModifiers backModifiers = KeyModifiers.None;
        _projectBackButton.AddHandler(
            InputElement.PointerPressedEvent,
            (_, args) => backModifiers = args.KeyModifiers,
            RoutingStrategies.Tunnel);
        _projectBackButton.Click += async (_, _) =>
        {
            var ctrl = backModifiers.HasFlag(KeyModifiers.Control)
                || backModifiers.HasFlag(KeyModifiers.Meta);
            backModifiers = KeyModifiers.None;
            if (ctrl)
            {
                if (!DodaluProcessLauncher.TryLaunchBoardsPage(out var error))
                {
                    await ConfirmDialog.ShowMessageAsync(
                        this,
                        "Could not open new window",
                        error ?? "Dodalu could not launch another instance.",
                        "OK");
                }

                return;
            }

            await ShowWelcomeAsync();
        };

        ConfigureIconButton(_cardDocumentBackButton, BackIconPath, "Back", 14);
        _cardDocumentBackButton.Click += async (_, _) => await NavigateCardDocumentBackAsync();
        _cardDocumentPanel.TitleToolTip = "Open Spec in external editor";
        _cardDocumentPanel.TitleClicked += async (_, _) => await OpenCurrentCardDocumentExternallyAsync();

        ConfigureIconButton(_helpBackButton, BackIconPath, "Back", 14);
        _helpBackButton.Click += async (_, _) => await NavigateHelpBackAsync();
        UpdateHelpBackButton();

        ApplyShellThemeBrushes();
        UpdateBoardEditButtonAppearance();
        UpdateHeaderToolVisibility();
        UpdateUndoRedoButtons();
        UpdateBoardSearchChrome();
    }

    private void ConfigureBoardSearchControls()
    {
        ConfigureIconButton(_boardSearchButton, SearchIconPath, "Search", 18);
        ConfigureIconButton(_boardSearchClearButton, SearchClearIconPath, "Clear search", 14);
        _boardSearchClearButton.CornerRadius = new CornerRadius(14);

        _boardSearchDebounce = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _boardSearchDebounce.Tick += (_, _) =>
        {
            _boardSearchDebounce.Stop();
            _ = ApplyBoardSearchAsync(fromDebounce: true);
        };

        _boardSearchBox.TextChanged += (_, _) =>
        {
            UpdateBoardSearchClearVisibility();
            _boardSearchDebounce?.Stop();
            if (string.IsNullOrWhiteSpace(_boardSearchBox.Text)
                && _dashboardContentHost.Content is DashboardView { HasTextSearch: true })
            {
                // Cleared by typing — drop the filter without waiting for debounce.
                _ = ApplyBoardSearchAsync(fromDebounce: false);
                return;
            }

            _boardSearchDebounce?.Start();
        };
        _boardSearchBox.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Return))
            {
                return;
            }

            _boardSearchDebounce?.Stop();
            _ = ApplyBoardSearchAsync(fromDebounce: false);
            e.Handled = true;
        };

        _boardSearchButton.Click += (_, _) =>
        {
            _boardSearchDebounce?.Stop();
            _ = ApplyBoardSearchAsync(fromDebounce: false);
        };
        _boardSearchClearButton.Click += (_, _) => ClearBoardSearch();
        _boardSearchIncludeDocsSwitch.IsCheckedChanged += (_, _) =>
        {
            if (!_applyingSearchIncludeSpecs)
            {
                _ = PersistSearchIncludeSpecsAsync(_boardSearchIncludeDocsSwitch.IsChecked == true);
            }

            if (_dashboardContentHost.Content is DashboardView { HasTextSearch: true }
                || BoardTextSearch.HasQuery(_boardSearchBox.Text))
            {
                _boardSearchDebounce?.Stop();
                _ = ApplyBoardSearchAsync(fromDebounce: false);
            }
        };
    }

    private void ClearBoardSearch()
    {
        _boardSearchDebounce?.Stop();
        _boardSearchCts?.Cancel();
        if (!string.IsNullOrEmpty(_boardSearchBox.Text))
        {
            _boardSearchBox.Text = "";
        }

        if (_dashboardContentHost.Content is DashboardView dashboard)
        {
            dashboard.ClearTextSearch();
        }

        UpdateBoardSearchClearVisibility();
    }

    private async Task ApplyBoardSearchAsync(bool fromDebounce)
    {
        if (_dashboardContentHost.Content is not DashboardView dashboard
            || string.IsNullOrWhiteSpace(_currentProjectRoot)
            || _isBoardEditing)
        {
            return;
        }

        var projectRoot = _currentProjectRoot;
        var query = BoardTextSearch.NormalizeQuery(_boardSearchBox.Text);
        var includeDocs = BoardSearchChrome.Normalize(_searchChrome) switch
        {
            BoardSearchChrome.AlwaysIncludeSpecs => true,
            BoardSearchChrome.NeverIncludeSpecs => false,
            _ => _boardSearchIncludeDocsSwitch.IsChecked == true
        };
        if (!BoardTextSearch.HasQuery(query))
        {
            dashboard.ClearTextSearch();
            UpdateBoardSearchClearVisibility();
            return;
        }

        _boardSearchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _boardSearchCts = cts;
        HashSet<string>? docMatches = null;
        if (includeDocs)
        {
            try
            {
                docMatches = await FindCardsMatchingDocsAsync(projectRoot, query, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (cts.IsCancellationRequested
                || !string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        if (cts.IsCancellationRequested)
        {
            return;
        }

        // Ignore stale debounce results if the box changed again.
        if (fromDebounce
            && !string.Equals(query, BoardTextSearch.NormalizeQuery(_boardSearchBox.Text), StringComparison.Ordinal))
        {
            return;
        }

        dashboard.SetTextSearch(query, includeDocs, docMatches);
        UpdateBoardSearchClearVisibility();
    }

    private async Task<HashSet<string>> FindCardsMatchingDocsAsync(
        string projectRoot,
        string query,
        CancellationToken cancellationToken)
    {
        var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var state = await _projects.LoadStateAsync(projectRoot);
        cancellationToken.ThrowIfCancellationRequested();

        foreach (var card in state.Cards)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!BackingDocumentConventions.IsVersionedMarkdownPath(card.BackingDoc))
            {
                continue;
            }

            var relative = BackingDocumentConventions.NormalizePath(card.BackingDoc!);
            var absolute = Path.GetFullPath(
                Path.Combine(projectRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!File.Exists(absolute))
            {
                continue;
            }

            string markdown;
            try
            {
                markdown = await File.ReadAllTextAsync(absolute, cancellationToken);
            }
            catch
            {
                continue;
            }

            if (BoardTextSearch.MatchesDocument(markdown, query))
            {
                matches.Add(card.Id);
            }
        }

        return matches;
    }

    private void UpdateBoardSearchClearVisibility()
    {
        var hasText = !string.IsNullOrWhiteSpace(_boardSearchBox.Text);
        var hasFilter = _dashboardContentHost.Content is DashboardView { HasTextSearch: true };
        _boardSearchClearButton.IsVisible = hasText || hasFilter;
    }

    private void UpdateBoardSearchChrome()
    {
        ApplyHeaderChrome();
        UpdateBoardSearchClearVisibility();
        ApplyBoardSearchTheme();
    }

    private void ApplyBoardSearchTheme()
    {
        var dark = IsDark;
        _boardSearchBox.Background = new SolidColorBrush(Color.Parse(dark ? "#2a3340" : "#ffffff"));
        _boardSearchBox.Foreground = IconForegroundBrush();
        _boardSearchBox.BorderBrush = DividerBrush();
        _boardSearchIncludeDocsLabel.Foreground = MutedBrush();
        ConfigureIconButton(_boardSearchButton, SearchIconPath, "Search", 18);
        ConfigureIconButton(_boardSearchClearButton, SearchClearIconPath, "Clear search", 14);
        _boardSearchClearButton.CornerRadius = new CornerRadius(14);
        _boardSearchClearButton.Background = Brushes.Transparent;
        _boardSearchClearButton.BorderThickness = new Thickness(0);
    }

    private void UpdateBoardEditButtonAppearance()
    {
        if (_boardEditButton.IsChecked != _isBoardEditing)
        {
            _boardEditButton.IsChecked = _isBoardEditing;
        }

        ToolTip.SetTip(_boardEditButton, _isBoardEditing ? "Done editing board" : "Edit board");
    }

    private void UpdateManageTagsButtonVisibility() => UpdateHeaderToolVisibility();

    private void UpdateHeaderToolVisibility()
    {
        _ = RefreshHeaderFeatureButtonsAsync();
    }

    private async Task RefreshHeaderFeatureButtonsAsync()
    {
        var features = BoardFeatures.CreateDefault();
        var projectRoot = _currentProjectRoot;
        if (!string.IsNullOrWhiteSpace(projectRoot))
        {
            var state = await _projects.LoadStateAsync(projectRoot);
            if (!string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                // Board changed while loading; a later refresh owns the header now.
                return;
            }

            features = state.Features;
        }

        ApplySearchIncludeSpecs(features.SearchIncludeSpecs == true);
        _showProjectPath = features.ShowsProjectPath;
        _showUndoRedo = features.ShowsUndoRedo;
        _showBoardTagFilter = features.ShowsBoardTagFilter;
        _searchChrome = features.SearchChromeMode;
        ApplyHeaderChrome();
        UpdateBoardSearchClearVisibility();
        ApplyBoardSearchTheme();
    }

    private void ApplyHeaderChrome()
    {
        ApplyProjectPathVisibility();
        _undoRedoHost.IsVisible = _showUndoRedo;

        if (string.IsNullOrWhiteSpace(_currentProjectRoot))
        {
            _manageTagsButton.IsVisible = false;
            _boardSearchHost.IsVisible = false;
            return;
        }

        var searchMode = BoardSearchChrome.Normalize(_searchChrome);
        var showBox = searchMode != BoardSearchChrome.Hidden;
        var showInclude = searchMode == BoardSearchChrome.ToggleSpecs;
        _manageTagsButton.IsVisible = _showBoardTagFilter;
        _boardSearchBoxHost.IsVisible = showBox;
        _boardSearchButton.IsVisible = showBox;
        _boardSearchIncludeDocsHost.IsVisible = showInclude;
        if (searchMode == BoardSearchChrome.AlwaysIncludeSpecs)
        {
            ApplySearchIncludeSpecs(true);
        }
        else if (searchMode == BoardSearchChrome.NeverIncludeSpecs)
        {
            ApplySearchIncludeSpecs(false);
        }

        _boardSearchHost.IsVisible = _showBoardTagFilter || showBox;

        // Search and tag filtering are inert during structural editing, but their settings live
        // in the Board panel — keep the chrome on screen (disabled) so the choices are visible.
        _boardSearchHost.IsEnabled = !_isBoardEditing;
    }

    /// <summary>Sets the Include specs switch without persisting it back to the board.</summary>
    private void ApplySearchIncludeSpecs(bool includeSpecs)
    {
        if (_boardSearchIncludeDocsSwitch.IsChecked == includeSpecs)
        {
            return;
        }

        _applyingSearchIncludeSpecs = true;
        try
        {
            _boardSearchIncludeDocsSwitch.IsChecked = includeSpecs;
        }
        finally
        {
            _applyingSearchIncludeSpecs = false;
        }
    }

    private async Task PersistSearchIncludeSpecsAsync(bool includeSpecs)
    {
        var projectRoot = _currentProjectRoot;
        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            return;
        }

        var state = await _projects.LoadStateAsync(projectRoot);
        if (state.Features.SearchIncludeSpecs == includeSpecs)
        {
            return;
        }

        var features = state.Features.Clone();
        features.SearchIncludeSpecs = includeSpecs;
        await _mediator.Send(new UpdateBoardFeaturesRequest(projectRoot, features));
    }

    private void ApplyProjectPathVisibility()
    {
        if (string.IsNullOrWhiteSpace(_currentProjectRoot)
            || ProjectPathDisplay.IsAppDataBoard(_currentProjectRoot))
        {
            _projectRootText.IsVisible = false;
            return;
        }

        _projectRootText.IsVisible = _showProjectPath;
    }

    private void RestoreMainWindowPlacement()
    {
        _restoringWindowPlacement = true;
        try
        {
            this.LoadPlacement(
                _appOptions.Current.MainWindowPlacement,
                DefaultWindowWidth,
                DefaultWindowHeight);
        }
        finally
        {
            _restoringWindowPlacement = false;
        }

        _committedWindowPlacement = this.SavePlacement();
    }

    private void StartWindowGestureTracking()
    {
        PositionChanged += (_, _) => NoteWindowGeometry();
        SizeChanged += (_, _) => NoteWindowGeometry();
        _windowGestureTimer = new DispatcherTimer
        {
            Interval = BoardUndoService.DefaultGestureCoalesceWindow
        };
        _windowGestureTimer.Tick += (_, _) => _ = CommitWindowGestureAsync();
    }

    private DateTimeOffset _ignoreWindowGestureUntil;

    /// <summary>
    /// Opening a board restores pane layout. Those writes are not edits.
    /// </summary>
    private DateTimeOffset _suspendAutomaticShellSaveUntil;

    private bool _applyingStoredPaneLayout;

    private void NoteWindowGeometry()
    {
        if (DateTimeOffset.UtcNow < _ignoreWindowGestureUntil)
        {
            _trackingWindowGesture = false;
            _windowGestureBefore = null;
            _windowGestureTimer?.Stop();
            _committedWindowPlacement = this.SavePlacement();
            return;
        }

        if (_boardUndo.SuppressRecording
            || _restoringWindowPlacement
            || _savingMainWindowPlacementForClose
            || _windowGestureTimer is null)
        {
            return;
        }

        if (!_trackingWindowGesture)
        {
            _trackingWindowGesture = true;
            _windowGestureBefore = _committedWindowPlacement;
        }

        _windowGestureTimer.Stop();
        _windowGestureTimer.Start();
    }

    private async Task CommitWindowGestureAsync()
    {
        _windowGestureTimer?.Stop();
        if (!_trackingWindowGesture)
        {
            return;
        }

        _trackingWindowGesture = false;
        var before = _windowGestureBefore;
        _windowGestureBefore = null;
        var current = this.SavePlacement();
        if (current is null || before is null || WindowPlacementsEqual(before, current))
        {
            return;
        }

        _committedWindowPlacement = current;
        if (_boardUndo.SuppressRecording || DateTimeOffset.UtcNow < _ignoreWindowGestureUntil)
        {
            await SaveMainWindowPlacementAsync();
            return;
        }

        _boardUndo.Record(
            new UndoSurfaces
            {
                AppChromeJson = _boardUndo.SerializeAppChrome(new AppChromeSnapshot
                {
                    HasWindowPlacement = true,
                    MainWindowPlacement = before
                })
            },
            coalesceKey: "app:window");
        await SaveMainWindowPlacementAsync();
    }

    private static bool WindowPlacementsEqual(
        MetalOculusWindowPlacementState left,
        MetalOculusWindowPlacementState right) =>
        left.IsMaximized == right.IsMaximized
        && Nearly(left.X, right.X)
        && Nearly(left.Y, right.Y)
        && Nearly(left.Width, right.Width)
        && Nearly(left.Height, right.Height);

    private static bool Nearly(double? left, double? right) =>
        left is null && right is null
        || left is { } a && right is { } b && Math.Abs(a - b) < 0.5;

    private async Task SaveMainWindowPlacementAsync()
    {
        var settings = _appOptions.Current;
        settings.MainWindowPlacement = this.SavePlacement()
            ?? settings.MainWindowPlacement;
        await _appOptions.SaveAsync(settings);
    }

    private async void OnMainWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowCloseAfterMainWindowPlacementSave)
        {
            return;
        }

        e.Cancel = true;
        if (_savingMainWindowPlacementForClose)
        {
            return;
        }

        _savingMainWindowPlacementForClose = true;
        _isShuttingDown = true;
        await SaveShutdownLayoutAsync();

        // Apply while Closing is still in flight. Closed + async void was racing process teardown.
        if (await PrepareExitAndMaybeApplyDeferredUpdateAsync())
        {
            return;
        }

        _allowCloseAfterMainWindowPlacementSave = true;
        Close();
    }

    private async Task SaveShutdownLayoutAsync()
    {
        await SaveMainWindowPlacementForShutdownAsync();
        await SavePaneLayoutsForShutdownWithLoggingAsync();
    }

    private async Task SaveMainWindowPlacementForShutdownAsync()
    {
        try
        {
            await CommitWindowGestureAsync();
            await SaveMainWindowPlacementAsync();
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not save main window placement", ex);
        }
    }

    private async Task SavePaneLayoutsForShutdownWithLoggingAsync()
    {
        try
        {
            await SavePaneLayoutsForShutdownAsync();
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not save pane layout for shutdown", ex);
        }
    }

    private async Task SavePaneLayoutsForShutdownAsync()
    {
        _cardDocumentPanel.CaptureLayout();
        await SaveCardDocumentLayoutAsync();
        _helpPanel.CaptureLayout();
        await SaveHelpLayoutAsync();
        _paneLayoutsSavedForShutdown = true;
    }

    private void ApplyShellThemeBrushes()
    {
        _projectHeader.Background = SurfaceBrush();
        _projectHeader.BorderBrush = DividerBrush();
        ApplyProjectRootLinkChrome();
        _statusBar.Background = SurfaceBrush();
        _statusBar.BorderBrush = DividerBrush();
        _statusBoardStatsText.Foreground = MutedBrush();
        _statusZoomLabel.Foreground = MutedBrush();
        if (_agentsIcon is not null)
        {
            _agentsIcon.Background = IconForegroundBrush();
        }
        _cardDocumentPanel.SetPaneBrushes(AppBackgroundBrush(), SurfaceBrush(), DividerBrush());
        _cardDocumentPanel.FloatingBackground = AppBackgroundBrush();
        _boardEditDock.Background = SurfaceBrush();
        _boardEditDock.BorderBrush = DividerBrush();
        _boardEditDockHeader.Background = SurfaceBrush();
        _boardEditDockHeader.BorderBrush = DividerBrush();
        _agentsDock.Background = SurfaceBrush();
        _agentsDock.BorderBrush = DividerBrush();
        _agentsDockHeader.Background = SurfaceBrush();
        _agentsDockHeader.BorderBrush = DividerBrush();
        _helpPanel.SetPaneBrushes(AppBackgroundBrush(), SurfaceBrush(), DividerBrush());
        _helpPanel.FloatingBackground = AppBackgroundBrush();
        ApplyBoardSearchTheme();
    }

    private async Task ShowWelcomeAsync()
    {
        _catalogHeartbeatTimer.Stop();
        await UnregisterCatalogAsync();
        _projectStateWatcher.ClearProject();
        await CloseBoardEditPaneAsync();
        ResetDashboard();
        _currentProjectRoot = null;
        _cardDocumentPane.ProjectRoot = null;
        _cardDocumentPane.TryBuildPasteMarkdownAsync = null;
        _cardDocumentPane.TryBuildDropMarkdownAsync = null;
        _isBoardEditing = false;
        ClearBoardSearch();
        UpdateUndoRedoButtons();
        UpdateManageTagsButtonVisibility();
        _projectDisplayName = "";
        ClearProjectTitleEditTracking();
        UpdateBoardEditButtonAppearance();
        UpdateProjectTitleDisplay();
        ApplyAppTheme(_appOptions.Current.ThemeMode);
        _dashboardShell.IsVisible = false;
        _welcomeHost.IsVisible = true;
        RefreshWindowTitle();
        RefreshStatusBoardStats(null);

        var settings = _appOptions.Current;
        var knownBoards = await _projectOpenCommands.LoadKnownBoardsAsync();
        var boards = await BuildBoardTilesAsync(knownBoards, settings);
        var welcome = new WelcomeView();
        welcome.NewBoardRequested += async (_, launcher) =>
            await RunNewBoardWizardAsync(launcher);
        welcome.OpenBoardRequested += async (_, folder) => await OpenRecentProjectAsync(folder);
        welcome.RemoveBoardRequested += async (_, folder) =>
        {
            await _projectOpenCommands.RemoveKnownBoardAsync(folder);
            await ShowWelcomeAsync();
        };
        welcome.LaunchBoardRequested += (_, folder) => LaunchBoardInNewInstance(folder);
        welcome.AboutRequested += (_, _) => OpenAppSettingsPane();
        welcome.AgentsRequested += (_, launcher) => OpenMachineAgents(launcher);
        welcome.HelpRequested += async (_, _) => await ToggleHelpAsync(HelpDocumentService.BoardsPage);
        welcome.BoardSortPrefsChanged += async (_, args) =>
        {
            if (args.LockArrangement is { Count: > 0 } arrangement)
            {
                await _appOptions.ReorderKnownBoardsAsync(arrangement);
            }

            await _appOptions.SetBoardSortPrefsAsync(args.AutoSort, args.SortBy, args.Descending);
            await ShowWelcomeAsync();
        };
        welcome.BoardsReordered += async (_, order) =>
        {
            await _appOptions.ReorderKnownBoardsAsync(order);
            // Manual drag always pins As Arranged when coming from an auto-sort.
            var settings = _appOptions.Current;
            if (settings.BoardAutoSort)
            {
                await _appOptions.SetBoardSortPrefsAsync(
                    autoSort: false,
                    BoardSortBy.AsArranged,
                    settings.BoardSortDescending);
            }

            await ShowWelcomeAsync();
        };
        welcome.SetBoardSortPrefs(
            settings.BoardAutoSort,
            BoardSortModes.FromSettings(settings.BoardAutoSort, settings.BoardSortBy),
            settings.BoardSortDescending);
        welcome.SetBoards(boards);
        await AttachMcpSetupPanelAsync(welcome);
        _welcomeHost.Content = welcome;
        welcome.FocusDefaultTarget();
        UpdateHelpToggleAppearance();
    }

    private async Task<IReadOnlyList<BoardTileModel>> BuildBoardTilesAsync(
        IReadOnlyList<string> folders,
        AppSettings settings)
    {
        var tiles = new List<BoardTileModel>();
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            DodaluState? state = null;
            Bitmap? wallpaper = null;
            string? background = null;
            string title = new DirectoryInfo(folder).Name;
            DateTimeOffset? activity = null;
            DateTimeOffset? created = null;

            try
            {
                var project = await _projects.LoadProjectAsync(folder);
                if (!string.IsNullOrWhiteSpace(project.DisplayName))
                {
                    title = project.DisplayName;
                }

                created = project.CreatedUtc;

                state = await _projects.LoadStateAsync(folder);
                background = state.Appearance.BackgroundColor;
                var wallpaperPath = _wallpapers.ResolveWallpaperAbsolutePath(
                    folder,
                    state.Appearance.WallpaperFile);
                if (BoardWallpaperService.IsBuiltInDefault(state.Appearance.WallpaperFile))
                {
                    wallpaper = BoardWallpaperService.LoadBuiltInDefaultBitmap();
                }
                else if (wallpaperPath is not null)
                {
                    wallpaper = new Bitmap(wallpaperPath);
                }

                var statePath = _boardStore.GetContentPath(folder);
                if (File.Exists(statePath))
                {
                    activity = File.GetLastWriteTimeUtc(statePath);
                }
            }
            catch
            {
                // Tile still shows path/title even if state fails to load.
            }

            DateTimeOffset? lastAccess = null;
            foreach (var pair in settings.BoardLastAccessUtc)
            {
                if (string.Equals(pair.Key, folder, StringComparison.OrdinalIgnoreCase))
                {
                    lastAccess = pair.Value;
                    break;
                }
            }

            tiles.Add(new BoardTileModel
            {
                Path = folder,
                Title = title,
                LastActivityUtc = activity,
                CreatedUtc = created,
                LastAccessUtc = lastAccess,
                State = state,
                Wallpaper = wallpaper,
                BackgroundColor = background
            });
        }

        return BoardCatalogOrdering.Apply(tiles, settings);
    }

    private async Task CreateLocalBoardAsync(Control? launcher)
    {
        await RunNewBoardWizardAsync(launcher, NewBoardWizardDestination.Quick);
    }

    private async Task RunNewBoardWizardAsync(
        Control? launcher,
        NewBoardWizardDestination? initialDestination = null)
    {
        var result = await NewBoardWizardDialog.ShowAsync(this, launcher, initialDestination);
        if (result is null)
        {
            return;
        }

        if (result.Outcome == NewBoardWizardOutcome.OpenExisting
            && !string.IsNullOrWhiteSpace(result.ExistingRoot))
        {
            await OpenProjectAsync(result.ExistingRoot);
            return;
        }

        if (result.Outcome == NewBoardWizardOutcome.Create
            && result.IsTrelloImport
            && result.TrelloImport is not null)
        {
            try
            {
                var root = await _projects.CreateBoardFromTrelloImportAsync(result.TrelloImport);
                await OpenProjectAsync(root, openInBoardEditMode: true);
            }
            catch (Exception ex)
            {
                await ConfirmDialog.ShowMessageAsync(
                    this,
                    "Could not import Trello board",
                    ex.Message,
                    "OK");
            }

            return;
        }

        if (result.Outcome != NewBoardWizardOutcome.Create
            || string.IsNullOrWhiteSpace(result.StructureTemplateId))
        {
            return;
        }

        try
        {
            var store = new BoardTemplateStore();
            var structureLoad = await store.LoadAsync(result.StructureTemplateId);
            DodaluLook? look = null;
            string? lookDir = null;
            if (!string.IsNullOrWhiteSpace(result.LookTemplateId))
            {
                var lookLoad = await store.LoadAsync(result.LookTemplateId);
                look = lookLoad.Look;
                lookDir = lookLoad.Meta.HasLook ? store.GetTemplateDirectory(result.LookTemplateId) : null;
            }

            var root = await _projects.CreateBoardFromTemplatesAsync(
                result.DisplayName,
                result.DestinationRoot,
                structureLoad.Content,
                look,
                lookDir,
                result.Overrides,
                _appOptions.Current.ThemeMode);
            await OpenProjectAsync(root, openInBoardEditMode: true);
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(
                this,
                "Could not create board",
                ex.Message,
                "OK");
        }
    }

    private async Task SaveBoardAsTemplateAsync(string projectRoot, Control launcher)
    {
        try
        {
            var state = await _projects.LoadStateAsync(projectRoot);
            var look = await _projects.LoadLookAsync(projectRoot);
            var options = await SaveBoardTemplateDialog.ShowAsync(
                this,
                launcher,
                suggestedName: state.DisplayName);
            if (options is null)
            {
                return;
            }

            var wallpaper = _wallpapers.ResolveWallpaperAbsolutePath(
                projectRoot,
                state.ProjectId,
                look.Appearance.WallpaperFile);
            var store = new BoardTemplateStore();
            var saved = await store.SaveFromBoardAsync(state, look, options, wallpaper);
            await ConfirmDialog.ShowMessageAsync(
                this,
                "Template saved",
                $"“{saved.Name}” is available when creating a board.",
                "OK");
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(
                this,
                "Could not save template",
                ex.Message,
                "OK");
        }
    }

    private async Task LoadLookPresetAsync(string projectRoot, Control launcher)
    {
        try
        {
            var picked = await LoadLookPresetDialog.ShowAsync(this, launcher);
            if (picked is null)
            {
                return;
            }

            var store = new BoardTemplateStore();
            var loaded = await store.LoadAsync(picked.Id);
            if (loaded.Look is null)
            {
                await ConfirmDialog.ShowMessageAsync(
                    this,
                    "No look in template",
                    $"“{picked.Name}” does not include a look theme.",
                    "OK");
                return;
            }

            var current = await _projects.LoadStateAsync(projectRoot);
            _boardUndo.RecordLookLocal(projectRoot, current);

            var next = ApplyLookTemplateToBoard(current, loaded.Look);
            var templateDir = store.GetTemplateDirectory(picked.Id);
            next = await ImportLookWallpaperAsync(projectRoot, next, loaded.Look, templateDir);

            _projectStateWatcher.SuppressReloadsFor(LocalStateWriteSuppress);
            await _projects.SaveStateAsync(projectRoot, next);
            if (!string.IsNullOrWhiteSpace(loaded.Look.ThemeMode))
            {
                await SaveProjectThemeModeAsync(projectRoot, loaded.Look.ThemeMode);
            }

            await RefreshDashboardStateAsync(projectRoot, next);
            UpdateUndoRedoButtons();

            if (_boardEditDock.IsVisible)
            {
                await CloseBoardEditPaneAsync();
                await OpenBoardEditPaneAsync();
            }
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(this, "Could not load look preset", ex.Message, "OK");
        }
    }

    private static DodaluState ApplyLookTemplateToBoard(DodaluState current, DodaluLook templateLook)
    {
        var (content, currentLook) = DodaluBoardComposition.Split(current);
        var stageById = templateLook.Stages
            .Where(s => !string.IsNullOrWhiteSpace(s.Id))
            .GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var tagById = templateLook.Tags
            .Where(t => !string.IsNullOrWhiteSpace(t.Id))
            .GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var currentStageById = currentLook.Stages
            .Where(s => !string.IsNullOrWhiteSpace(s.Id))
            .GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var currentTagById = currentLook.Tags
            .Where(t => !string.IsNullOrWhiteSpace(t.Id))
            .GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var nextLook = new DodaluLook
        {
            SchemaVersion = DodaluLook.CurrentSchemaVersion,
            ProjectId = currentLook.ProjectId,
            Appearance = templateLook.Appearance.Clone(),
            SummaryDisplayLength = templateLook.SummaryDisplayLength > 0
                ? templateLook.SummaryDisplayLength
                : currentLook.SummaryDisplayLength,
            Features = currentLook.Features,
            ThemeMode = string.IsNullOrWhiteSpace(templateLook.ThemeMode)
                ? currentLook.ThemeMode
                : templateLook.ThemeMode,
            UseSharedLook = currentLook.UseSharedLook,
            SeedHash = currentLook.SeedHash,
            SeedUpdatedUtc = currentLook.SeedUpdatedUtc,
            Stages = content.Stages.Select(stage =>
            {
                if (stageById.TryGetValue(stage.Id, out var fromTemplate))
                {
                    return new StageLook
                    {
                        Id = stage.Id,
                        BackgroundColor = fromTemplate.BackgroundColor,
                        Width = fromTemplate.Width
                    };
                }

                if (currentStageById.TryGetValue(stage.Id, out var existing))
                {
                    return new StageLook
                    {
                        Id = stage.Id,
                        BackgroundColor = existing.BackgroundColor,
                        Width = existing.Width
                    };
                }

                return new StageLook { Id = stage.Id, BackgroundColor = "#2b3340", Width = 1 };
            }).ToList(),
            Tags = content.Tags.Select(tag =>
            {
                if (tagById.TryGetValue(tag.Id, out var fromTemplate))
                {
                    return new TagLook
                    {
                        Id = tag.Id,
                        Color = fromTemplate.Color,
                        ShowOnCards = fromTemplate.ShowOnCards
                    };
                }

                if (currentTagById.TryGetValue(tag.Id, out var existing))
                {
                    return new TagLook
                    {
                        Id = tag.Id,
                        Color = existing.Color,
                        ShowOnCards = existing.ShowOnCards
                    };
                }

                return new TagLook { Id = tag.Id, Color = TagColorPalette.Default };
            }).ToList()
        };

        return DodaluBoardComposition.Compose(content, nextLook);
    }

    private async Task<DodaluState> ImportLookWallpaperAsync(
        string projectRoot,
        DodaluState state,
        DodaluLook templateLook,
        string templateDirectory)
    {
        var file = templateLook.Appearance.WallpaperFile?.Trim();
        if (string.IsNullOrWhiteSpace(file)
            || BoardWallpaperService.IsBuiltInDefault(file))
        {
            return state;
        }

        var candidates = new[]
        {
            Path.Combine(templateDirectory, Path.GetFileName(file)),
            Path.Combine(templateDirectory, file.Replace('/', Path.DirectorySeparatorChar))
        };
        var source = candidates.FirstOrDefault(File.Exists);
        if (source is null)
        {
            var resolved = _wallpapers.ResolveWallpaperAbsolutePath(projectRoot, file);
            if (resolved is null || !File.Exists(resolved))
            {
                state.Appearance.WallpaperFile = BoardAppearance.DefaultWallpaperFile;
                return state;
            }

            source = resolved;
        }

        try
        {
            var imported = await _wallpapers.CopyWallpaperAsync(projectRoot, state.ProjectId, source);
            state.Appearance.WallpaperFile = imported;
        }
        catch
        {
            state.Appearance.WallpaperFile = BoardAppearance.DefaultWallpaperFile;
        }

        return state;
    }

    private void LaunchBoardInNewInstance(string projectRoot)
    {
        if (!DodaluProcessLauncher.TryLaunchOpenProject(projectRoot, out var error))
        {
            _ = ConfirmDialog.ShowMessageAsync(
                this,
                "Could not open new window",
                error ?? "Dodalu could not launch another instance.",
                "OK");
        }
    }

    private async Task OpenFromLaunchOrWelcomeAsync()
    {
        var launchRoot = LaunchArguments.OpenProjectRoot;
        if (!string.IsNullOrWhiteSpace(launchRoot))
        {
            await OpenRecentProjectAsync(launchRoot);
            // Missing-recent already swaps to welcome; success sets _currentProjectRoot.
            if (!string.IsNullOrWhiteSpace(_currentProjectRoot) || _welcomeHost.IsVisible)
            {
                return;
            }
        }

        await ShowWelcomeAsync();
    }

    private async Task PickFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Open Dodalu project folder",
            AllowMultiple = false
        });

        var folder = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(folder))
        {
            await OpenProjectAsync(folder);
        }
    }

    private async Task MoveQuickBoardToFolderAsync(string sourceRoot)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Move board to folder",
            AllowMultiple = false
        });

        var destination = folders.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(destination))
        {
            return;
        }

        if (!await SnapFileAccessPrompt.AllowAsync(this, destination))
        {
            return;
        }

        if (_projects.HasWorkspace(destination))
        {
            await ConfirmDialog.ShowMessageAsync(
                this,
                "Folder already has a board",
                $"{Path.GetFullPath(destination)} already contains a Dodalu project (dodalu.json). The move was cancelled. Pick a different folder.",
                "OK");
            return;
        }

        if (_boardEditFlyout is not null)
        {
            await _boardEditFlyout.FlushAsync();
        }

        await CloseBoardEditPaneAsync();
        await _projects.MoveLocalBoardToFolderAsync(sourceRoot, destination);
        await _appOptions.ReplaceKnownBoardPathAsync(sourceRoot, destination);
        await OpenProjectAsync(destination, openInBoardEditMode: true);
    }

    private async Task OpenProjectAsync(string projectRoot, bool openInBoardEditMode = false)
    {
        if (!await SnapFileAccessPrompt.AllowAsync(this, projectRoot))
        {
            return;
        }

        await WithoutUndoRecording(async () =>
        {
            var result = await _projectOpenCommands.OpenProjectAsync(
                projectRoot,
                ConfirmAddWorkspaceAsync);
            await ApplyProjectOpenCommandResultAsync(result, openInBoardEditMode);
        });
    }

    private async Task OpenRecentProjectAsync(string projectRoot, bool openInBoardEditMode = false)
    {
        if (!await SnapFileAccessPrompt.AllowAsync(this, projectRoot))
        {
            return;
        }

        await WithoutUndoRecording(async () =>
        {
            await ApplyProjectOpenCommandResultAsync(
                await _projectOpenCommands.OpenRecentProjectAsync(projectRoot),
                openInBoardEditMode);
        });
    }

    /// <summary>
    /// Opening a board repairs files and restores layout. That is not a user edit.
    /// </summary>
    private async Task WithoutUndoRecording(Func<Task> action)
    {
        var previous = _boardUndo.SuppressRecording;
        _boardUndo.SuppressRecording = true;
        _ignoreWindowGestureUntil = DateTimeOffset.UtcNow.AddSeconds(2);
        _suspendAutomaticShellSaveUntil = DateTimeOffset.MaxValue;
        try
        {
            await action();
        }
        finally
        {
            _boardUndo.SuppressRecording = previous;
            _trackingWindowGesture = false;
            _windowGestureBefore = null;
            _windowGestureTimer?.Stop();
            _committedWindowPlacement = this.SavePlacement();
            var settle = DateTimeOffset.UtcNow.AddSeconds(1);
            _ignoreWindowGestureUntil = settle;
            _suspendAutomaticShellSaveUntil = settle;
        }
    }

    private async Task<bool> ConfirmAddWorkspaceAsync(string projectRoot)
    {
        return await ConfirmDialog.ShowAsync(
            this,
            "Dodalu workspace not found",
            $"{projectRoot} does not contain a Dodalu board (dodalu.json). Add Dodalu workflow state to this folder?",
            "Add Dodalu",
            "Cancel");
    }

    private async Task ApplyProjectOpenCommandResultAsync(
        ProjectOpenCommandResult result,
        bool openInBoardEditMode = false)
    {
        switch (result.Outcome)
        {
            case ProjectOpenCommandOutcome.Opened when result.OpenedProject is not null:
                await ApplyOpenedProjectAsync(result.OpenedProject, openInBoardEditMode);
                return;
            case ProjectOpenCommandOutcome.Cancelled:
                return;
            case ProjectOpenCommandOutcome.MissingRecent:
                await ConfirmDialog.ShowMessageAsync(this, "Board removed from list", $"{result.ProjectRoot} no longer exists. Dodalu removed it from the board list.", "OK");
                await ShowWelcomeAsync();
                return;
            case ProjectOpenCommandOutcome.Failed:
                await ConfirmDialog.ShowMessageAsync(this, "Could not open project", result.ErrorMessage ?? "Dodalu could not open this project.", "OK");
                return;
        }
    }

    private async Task ApplyOpenedProjectAsync(ProjectOpenResult opened, bool openInBoardEditMode = false)
    {
        await RestoreCardDocumentLayoutAsync(opened.ProjectRoot);
        _currentProjectRoot = opened.ProjectRoot;
        WireCardDocumentPaneForProject(opened.ProjectRoot);
        _isBoardEditing = openInBoardEditMode;
        ClearBoardSearch();
        UpdateBoardEditButtonAppearance();
        await RegisterCatalogAsync(opened.ProjectRoot);
        _catalogHeartbeatTimer.Start();

        _projectStateWatcher.WatchProject(
            opened.ProjectRoot,
            [_boardStore.LookStore.GetShadowDirectory(opened.State.ProjectId)]);
        ApplyAppTheme(await _projects.GetThemeModeAsync(opened.ProjectRoot));
        await ShowDashboardAsync(opened.ProjectRoot, opened.State);
        UpdateUndoRedoButtons();

        await MaybePromptSharedLookUpdateAsync(opened.ProjectRoot);

        if (opened.IsNewWorkspace)
        {
            await PromptInitialAgentClientsAsync(opened.ProjectRoot);
        }
        else
        {
            await MaybeRefreshProjectAgentSetupAsync(opened.ProjectRoot);
        }
    }

    /// <summary>
    /// When this board opts in to shared UI prefs (<see cref="DodaluProjectService.GetUseSharedLookAsync"/>)
    /// and the project-root <c>dodalu.ui.json</c> seed differs from what was last adopted,
    /// asks whether to adopt it now. See #00042.
    /// </summary>
    private async Task MaybePromptSharedLookUpdateAsync(string projectRoot)
    {
        if (!await _projects.ShouldPromptForSharedLookUpdateAsync(projectRoot))
        {
            return;
        }

        var confirmed = await ConfirmDialog.ShowAsync(
            this,
            "Shared settings available",
            "New UI preferences are available for this board. Update this computer to match the project folder?",
            "Update",
            "Not now");

        if (!confirmed)
        {
            await _projects.DeclineSharedLookAsync(projectRoot);
            return;
        }

        await _projects.AdoptSharedLookAsync(projectRoot);
        ApplyAppTheme(await _projects.GetThemeModeAsync(projectRoot));
        await RefreshBoardAfterFeaturesChangeAsync(projectRoot);
    }

    private async Task ShowDashboardAsync(string projectRoot, DodaluState state)
    {
        ClearProjectTitleEditTracking();
        var project = await _projectOptions.GetAsync(projectRoot);
        var presentation = ProjectDashboardController.CreatePresentation(project.DisplayName);

        _projectDisplayName = presentation.ProjectName;
        UpdateProjectTitleDisplay(force: true);
        SetProjectRootLink(projectRoot);
        _settingsButton.Tag = projectRoot;
        var dashboard = _dashboardController.CreateDashboard(
            projectRoot,
            state,
            new DashboardActions(
                OpenCardDocumentAsync: card => OpenCardDocumentAsync(projectRoot, card),
                EditCardAsync: (card, launcher) => EditCardAsync(projectRoot, card, launcher),
                RemoveCardAsync: card => RemoveCardAsync(projectRoot, card),
                DeleteArchivedCardAsync: card => DeleteArchivedCardAsync(projectRoot, card),
                DeleteAllArchivedCardsAsync: launcher => DeleteAllArchivedCardsAsync(projectRoot, launcher),
                DeleteVisibleCardsAsync: (stageTitle, cardIds, launcher) =>
                    DeleteVisibleCardsAsync(projectRoot, stageTitle, cardIds, launcher),
                CreateCardAsync: (stageId, launcher) => CreateCardAsync(projectRoot, state, stageId, launcher),
                CreateBucketAsync: (stageId, launcher) => CreateBucketAsync(projectRoot, stageId, launcher),
                PutCardsInBucketAsync: (cardIds, launcher) => PutCardsInBucketAsync(projectRoot, cardIds, launcher),
                CreateCardInBucketAsync: (bucketId, launcher) =>
                    CreateCardInBucketAsync(projectRoot, bucketId, launcher),
                MoveCardsIntoBucketAsync: (cardIds, bucketId, beforeCardId) =>
                    MoveCardsIntoBucketAsync(projectRoot, cardIds, bucketId, beforeCardId),
                MoveCardStageAsync: (card, targetStage, beforeCardId, insertAtPosition) =>
                    MoveCardStageAsync(projectRoot, card, targetStage, beforeCardId, insertAtPosition),
                MoveVisibleCardsAsync: (cardIds, targetStage, beforeCardId, insertAtPosition) =>
                    MoveVisibleCardsAsync(projectRoot, cardIds, targetStage, beforeCardId, insertAtPosition),
                AdjustSelectedCardTagsAsync: (cardIds, addTagId, removeTagId) =>
                    AdjustSelectedCardTagsAsync(projectRoot, cardIds, addTagId, removeTagId),
                AddColumnAsync: launcher => AddColumnAsync(projectRoot, launcher),
                UpdateColumnAsync: (stage, launcher) => UpdateColumnAsync(projectRoot, stage, launcher),
                UpdateColumnTitleAsync: (stageId, title) => UpdateColumnTitleAsync(projectRoot, stageId, title),
                UpdateColumnWidthAsync: (stageId, width) => UpdateColumnWidthAsync(projectRoot, stageId, width),
                ReorderColumnsAsync: stages => ReorderColumnsAsync(projectRoot, stages),
                MoveColumnLeftAsync: stageId => MoveColumnAsync(projectRoot, stageId, delta: -1),
                MoveColumnRightAsync: stageId => MoveColumnAsync(projectRoot, stageId, delta: 1),
                SaveCollapsedStagesAsync: stageIds => SaveCollapsedStagesAsync(projectRoot, stageIds),
                SaveArchivedColumnCollapsedAsync: collapsed =>
                    SaveArchivedColumnCollapsedAsync(projectRoot, collapsed),
                AddWorkAsync: (card, launcher) => AddWorkFromBubbleAsync(projectRoot, card, launcher)));
        var shellSession = await _projects.LoadShellSessionAsync(projectRoot);
        dashboard.SetCollapsedStages(shellSession.CollapsedStageIds);
        dashboard.ArchivedColumnCollapsed = shellSession.ArchivedColumnCollapsed ?? true;
        dashboard.IsBoardEditing = _isBoardEditing;
        var workFile = state.Features.UsesEffort
            ? await _workStore.LoadAsync(projectRoot)
            : DodaluWorkFile.CreateEmpty();
        dashboard.SetBoard(projectRoot, state, workFile);
        dashboard.AddCardNoteAsync = (cardId, text) => AddCardNoteFromUiAsync(projectRoot, cardId, text);
        await RefreshNotesAsync(projectRoot, dashboard: dashboard);
        dashboard.ManageTagsRequested += async (_, launcher) => await OpenManageTagsAsync(launcher);
        dashboard.BoardTagFilterChanged += (_, _) => UpdateProjectTitleDisplay(force: true);
        dashboard.CardFilesDropped += async (_, request) =>
            await AttachFilesToCardAsync(projectRoot, request.CardId, request.AbsolutePaths);
        dashboard.CardClipboardCutRequested += async (_, request) =>
            await CutCardsToClipboardAsync(projectRoot, request.CardIds);
        dashboard.CardClipboardCopyRequested += async (_, request) =>
            await CopyCardsToClipboardAsync(projectRoot, request.CardIds);
        dashboard.CardClipboardPasteRequested += async (_, request) =>
            await PasteCardsFromClipboardAsync(
                projectRoot,
                new CardClipboardPasteTarget
                {
                    Parent = request.Parent,
                    BeforeCardId = request.BeforeCardId
                },
                request.Launcher);
        dashboard.CardClipboardCopyToRequested += async (_, request) =>
        {
            if (string.IsNullOrWhiteSpace(request.TargetStageId))
            {
                return;
            }

            await CopyCardsToDestinationAsync(
                projectRoot,
                request.CardIds,
                request.DestinationProjectRoot ?? projectRoot,
                request.TargetStageId,
                request.Launcher);
        };
        dashboard.OtherBoardsCopyToSubmenuOpening += async (_, args) =>
            await PopulateOtherBoardsCopyToMenuAsync(projectRoot, args);
        dashboard.CardClipboardDropRequested += async (_, request) =>
            await ApplyClipboardPasteAsync(
                projectRoot,
                request.Payload,
                new CardClipboardPasteTarget
                {
                    Parent = request.Parent,
                    BeforeCardId = request.BeforeCardId
                },
                clipboard: null,
                request.Launcher);
        _dashboardContentHost.Content = dashboard;
        CloseAppSettingsPane();
        _welcomeHost.IsVisible = false;
        _dashboardShell.IsVisible = true;
        RefreshWindowTitle();
        dashboard.FocusDefaultTarget();
        UpdateProjectTitleDisplay(force: true);
        UpdateHeaderToolVisibility();
        await RestoreShellSessionAsync(projectRoot, state, dashboard, shellSession);
        RefreshStatusBoardStats(state);
        _ = EnsureOtherBoardsMenuCacheAsync(projectRoot);
        if (_isBoardEditing)
        {
            await OpenBoardEditPaneAsync();
        }
    }

    private void SetProjectRootLink(string projectRoot)
    {
        if (ProjectPathDisplay.IsAppDataBoard(projectRoot))
        {
            _projectRootText.IsVisible = false;
            _projectRootText.Content = null;
            ToolTip.SetTip(_projectRootText, null);
            return;
        }

        _projectRootText.Content = new TextBlock
        {
            Text = ProjectPathDisplay.Format(projectRoot),
            FontSize = 12,
            TextDecorations = TextDecorations.Underline,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        ToolTip.SetTip(_projectRootText, projectRoot);
        ApplyProjectRootLinkChrome();
        ApplyProjectPathVisibility();
    }

    private void ApplyProjectRootLinkChrome()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var brush = new SolidColorBrush(Color.Parse(dark ? "#7eb6ff" : "#1a5fb4"));
        _projectRootText.Foreground = brush;
        if (_projectRootText.Content is TextBlock block)
        {
            block.Foreground = brush;
        }
    }

    private void UpdateProjectTitleDisplay(bool force = false)
    {
        if (!force && _projectTitleEditBox is not null)
        {
            return;
        }

        var title = string.IsNullOrWhiteSpace(_projectDisplayName)
            ? "(Untitled project)"
            : _projectDisplayName;
        Control titleControl;
        if (_isBoardEditing)
        {
            var button = new Button
            {
                Content = title,
                FontSize = 25,
                FontWeight = FontWeight.Bold,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Left,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Cursor = new Cursor(StandardCursorType.Ibeam),
                FocusAdorner = null
            };
            ToolTip.SetTip(button, "Edit project title");
            button.Click += (_, _) => BeginProjectTitleEdit();
            button.GotFocus += (_, _) =>
            {
                button.BorderBrush = DodaluBrand.AccentYellowBrush;
                button.BorderThickness = new Thickness(2);
            };
            button.LostFocus += (_, _) =>
            {
                button.BorderBrush = Brushes.Transparent;
                button.BorderThickness = new Thickness(0);
            };
            titleControl = button;
        }
        else
        {
            titleControl = new TextBlock
            {
                Text = title,
                FontSize = 25,
                FontWeight = FontWeight.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        _projectNameHost.Content = BuildProjectTitleContent(titleControl);
    }

    private Control BuildProjectTitleContent(Control titleControl)
    {
        var chips = (_dashboardContentHost.Content as DashboardView)?.CreateBoardFilterChips();
        if (chips is null)
        {
            return titleControl;
        }

        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                titleControl,
                chips.WithGridColumn(1)
            }
        };
    }

    private void BeginProjectTitleEdit()
    {
        if (string.IsNullOrWhiteSpace(_currentProjectRoot) || !_isBoardEditing)
        {
            return;
        }

        _commitProjectTitleEdit?.Invoke();

        var box = new TextBox
        {
            Text = _projectDisplayName,
            FontSize = 25,
            FontWeight = FontWeight.Bold,
            MinHeight = 36,
            MinWidth = 220
        };

        var committed = false;
        void Commit()
        {
            if (committed)
            {
                return;
            }

            committed = true;
            if (ReferenceEquals(_projectTitleEditBox, box))
            {
                ClearProjectTitleEditTracking();
            }

            var next = box.Text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(next))
            {
                next = new DirectoryInfo(_currentProjectRoot!).Name;
            }

            _projectDisplayName = next;
            UpdateProjectTitleDisplay(force: true);
            RefreshWindowTitle();
            _ = PersistProjectDisplayNameAsync(next);
        }

        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                Commit();
                args.Handled = true;
            }
            else if (args.Key == Key.Escape)
            {
                if (committed)
                {
                    return;
                }

                committed = true;
                if (ReferenceEquals(_projectTitleEditBox, box))
                {
                    ClearProjectTitleEditTracking();
                }

                UpdateProjectTitleDisplay(force: true);
                args.Handled = true;
            }
        };

        _projectTitleEditBox = box;
        _commitProjectTitleEdit = Commit;
        _projectNameHost.Content = BuildProjectTitleContent(box);
        Dispatcher.UIThread.Post(
            () =>
            {
                if (committed || !ReferenceEquals(_projectTitleEditBox, box))
                {
                    return;
                }

                box.Focus();
                box.SelectAll();
            },
            DispatcherPriority.Input);
    }

    private void OnProjectTitleEditPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_commitProjectTitleEdit is null || _projectTitleEditBox is null)
        {
            return;
        }

        if (IsInsideProjectTitleEdit(e.Source as Visual))
        {
            return;
        }

        _commitProjectTitleEdit.Invoke();
    }

    private bool IsInsideProjectTitleEdit(Visual? source)
    {
        while (source is not null)
        {
            if (ReferenceEquals(source, _projectTitleEditBox)
                || ReferenceEquals(source, _projectNameHost))
            {
                return true;
            }

            source = source.GetVisualParent();
        }

        return false;
    }

    private void ClearProjectTitleEditTracking()
    {
        _projectTitleEditBox = null;
        _commitProjectTitleEdit = null;
    }

    private async Task PersistProjectDisplayNameAsync(string displayName)
    {
        if (string.IsNullOrWhiteSpace(_currentProjectRoot))
        {
            return;
        }

        try
        {
            var project = await _projectOptions.GetAsync(_currentProjectRoot);
            if (string.Equals(project.DisplayName, displayName, StringComparison.Ordinal))
            {
                return;
            }

            project.DisplayName = displayName;
            await _projectOptions.SaveAsync(_currentProjectRoot, project);
            await RegisterCatalogAsync(_currentProjectRoot);
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not save project display name", ex, new Dictionary<string, string?>
            {
                ["projectRoot"] = _currentProjectRoot
            });
        }
    }

    private DialogPlacementMode CurrentDialogPlacement => _appOptions.Current.DialogPlacement;

    private async Task OpenBoardEditPaneAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentProjectRoot))
        {
            return;
        }

        if (_agentsDock.IsVisible)
        {
            await CloseAgentsPaneAsync();
        }

        if (_boardEditDock.IsVisible && _boardEditFlyout is not null)
        {
            return;
        }

        var projectRoot = _currentProjectRoot;
        var state = await _projects.LoadStateAsync(projectRoot);
        var themeMode = await _projects.GetThemeModeAsync(projectRoot);
        var useSharedLook = await _projects.GetUseSharedLookAsync(projectRoot);
        var flyout = new BoardEditFlyout(
            projectRoot,
            state.ProjectId,
            _mediator,
            _wallpapers,
            _wallpaperHistory,
            state.Appearance,
            state.Features.Clone(),
            themeMode,
            previewAsync: async (appearance, wallpaperOverride) =>
            {
                if (_dashboardContentHost.Content is DashboardView dashboard
                    && string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
                {
                    dashboard.PreviewAppearance(appearance, wallpaperOverride);
                }

                await Task.CompletedTask;
            },
            themeChangedAsync: async mode => await SaveProjectThemeModeAsync(projectRoot, mode),
            featuresChangedAsync: desired => TrySetBoardFeaturesAsync(projectRoot, desired),
            specDocumentsDirectory: state.SpecDocumentsDirectory,
            summaryDisplayLength: state.SummaryDisplayLength,
            preferencesChangedAsync: async () => await RefreshBoardAfterFeaturesChangeAsync(projectRoot),
            useSharedLook: useSharedLook,
            useSharedLookChangedAsync: async use => await _projects.SetUseSharedLookAsync(projectRoot, use),
            showSharedLook: !ProjectPathDisplay.IsAppDataBoard(projectRoot),
            moveToFolderAsync: async () => await MoveQuickBoardToFolderAsync(projectRoot),
            showMoveToFolder: ProjectPathDisplay.IsAppDataBoard(projectRoot),
            effortSuffix: state.EffortSuffix,
            saveAsTemplateAsync: async launcher => await SaveBoardAsTemplateAsync(projectRoot, launcher),
            loadLookPresetAsync: async launcher => await LoadLookPresetAsync(projectRoot, launcher),
            tags: state.Tags,
            tagUsageById: state.Cards
                .SelectMany(card => card.Tags ?? [])
                .Where(tagId => !string.IsNullOrWhiteSpace(tagId))
                .GroupBy(tagId => tagId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase),
            persistTagsAsync: async catalog =>
            {
                await ApplyDashboardCardCommandResultAsync(
                    projectRoot,
                    await _dashboardController.ReplaceTagsAsync(projectRoot, catalog));
            },
            appearanceCommittedAsync: async () =>
            {
                if (!string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase)
                    || _dashboardContentHost.Content is not DashboardView dashboard)
                {
                    return;
                }

                dashboard.RememberPersistedState(await _projects.LoadStateAsync(projectRoot));
            });

        _boardEditFocusReturn ??= FocusManager?.GetFocusedElement();
        _boardEditFlyout = flyout;
        _boardEditHost.Content = flyout;
        _boardEditDock.IsVisible = true;
        KeyboardFocusNavigation.ScheduleFocusInto(flyout);
        await Task.CompletedTask;
    }

    private async Task CloseBoardEditPaneAsync()
    {
        if (_boardEditFlyout is not null)
        {
            await _boardEditFlyout.FlushAsync();
        }

        _boardEditFlyout = null;
        _boardEditHost.Content = null;
        _boardEditDock.IsVisible = false;
        RestoreBoardEditFocusReturn();
        _boardEditClosedTcs?.TrySetResult();
        _boardEditClosedTcs = null;
    }

    private void RestoreBoardEditFocusReturn()
    {
        var element = _boardEditFocusReturn;
        _boardEditFocusReturn = null;
        if (element is InputElement input
            && element is Visual visual
            && visual.IsAttachedToVisualTree()
            && visual.IsEffectivelyVisible)
        {
            input.Focus();
        }
    }

    private async Task SaveProjectThemeModeAsync(string projectRoot, string themeMode)
    {
        var normalized = ProjectThemeModes.Normalize(themeMode);
        ApplyAppTheme(normalized);
        var current = await _projects.GetThemeModeAsync(projectRoot);
        if (string.Equals(current, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await _projects.SetThemeModeAsync(projectRoot, normalized);
    }

    private static void ApplyAppTheme(string? themeMode)
    {
        if (Application.Current is null)
        {
            return;
        }

        Application.Current.RequestedThemeVariant = ProjectThemeModes.Normalize(themeMode) switch
        {
            ProjectThemeModes.Light => ThemeVariant.Light,
            ProjectThemeModes.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    private async Task AddColumnAsync(string projectRoot, Control? launcher)
    {
        var state = await _projects.LoadStateAsync(projectRoot);
        var maxOrder = state.Stages.Select(stage => stage.Index).DefaultIfEmpty(0).Max();
        var stageId = CreateUniqueStageId("New stage", state);
        var stages = state.Stages
            .OrderBy(stage => stage.Index)
            .Select(CloneStage)
            .ToList();
        stages.Add(new StageDefinition
        {
            Id = stageId,
            Title = "New stage",
            Index = maxOrder + 10,
            BackgroundColor = BoardColorPalette.ForTheme(IsDark)[0],
            Width = StageDefinition.MinWidth
        });

        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.ReplaceStagesAsync(projectRoot, stages));

        var created = (await _projects.LoadStateAsync(projectRoot)).Stages
            .FirstOrDefault(stage => string.Equals(stage.Id, stageId, StringComparison.OrdinalIgnoreCase));
        if (created is null)
        {
            return;
        }

        // Anchor to the new stage header (same as edit), not the tall ghost column.
        Control? stageLauncher = launcher;
        if (_dashboardContentHost.Content is DashboardView dashboard)
        {
            stageLauncher = await dashboard.PrepareColumnEditLauncherAsync(created.Id) ?? launcher;
        }

        await OpenLiveColumnEditorAsync(projectRoot, created, stageLauncher);
    }

    private async Task UpdateColumnAsync(string projectRoot, StageDefinition stage, Control? launcher)
    {
        await OpenLiveColumnEditorAsync(projectRoot, stage, launcher);
    }

    private async Task OpenLiveColumnEditorAsync(
        string projectRoot,
        StageDefinition stage,
        Control? launcher)
    {
        var latest = await _projects.LoadStateAsync(projectRoot);
        var working = latest.Stages.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, stage.Id, StringComparison.OrdinalIgnoreCase)) ?? stage;

        _liveCardEditActive = true;
        _liveEditCardId = null;
        _liveEditStageId = working.Id;
        _deferredBoardStateAfterLiveEdit = null;
        _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
        bool deleted;
        try
        {
            deleted = await ColumnEditDialog.ShowLiveAsync(
                this,
                working.Title,
                working.BackgroundColor,
                working.Width,
                launcher,
                persistAsync: async patch =>
                {
                    _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
                    var state = await _projects.LoadStateAsync(projectRoot);
                    var stages = state.Stages
                        .OrderBy(item => item.Index)
                        .Select(item =>
                        {
                            var clone = CloneStage(item);
                            if (string.Equals(clone.Id, working.Id, StringComparison.OrdinalIgnoreCase))
                            {
                                clone.Title = patch.Title;
                                clone.BackgroundColor = patch.BackgroundColor;
                                clone.Width = patch.Width;
                            }

                            return clone;
                        })
                        .ToList();

                    await ApplyDashboardCardCommandResultAsync(
                        projectRoot,
                        await _dashboardController.ReplaceStagesAsync(projectRoot, stages));
                },
                previewColor: hex =>
                {
                    if (_dashboardContentHost.Content is DashboardView dashboard)
                    {
                        dashboard.PreviewStageBackground(working.Id, hex);
                    }
                },
                allowDelete: true);
        }
        finally
        {
            _liveCardEditActive = false;
            _liveEditCardId = null;
            _liveEditStageId = null;
            _projectStateWatcher.SuppressReloadsUntil(DateTimeOffset.UtcNow.Add(LocalStateWriteSuppress));
            var deferred = _deferredBoardStateAfterLiveEdit;
            _deferredBoardStateAfterLiveEdit = null;
            if (deferred is not null
                && string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                await RefreshDashboardStateAsync(projectRoot, deferred);
            }
            else if (string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                var state = await _projects.LoadStateAsync(projectRoot);
                await RefreshDashboardStateAsync(projectRoot, state);
            }
        }

        if (deleted)
        {
            await RemoveColumnAsync(projectRoot, working.Id);
        }
    }

    private async Task UpdateColumnTitleAsync(string projectRoot, string stageId, string title)
    {
        var state = await _projects.LoadStateAsync(projectRoot);
        var stages = state.Stages
            .OrderBy(item => item.Index)
            .Select(item =>
            {
                var clone = CloneStage(item);
                if (string.Equals(clone.Id, stageId, StringComparison.OrdinalIgnoreCase))
                {
                    clone.Title = title;
                }

                return clone;
            })
            .ToList();

        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.ReplaceStagesAsync(projectRoot, stages));
    }

    private async Task UpdateColumnWidthAsync(string projectRoot, string stageId, int width)
    {
        var normalized = DodaluBoardRules.NormalizeStageWidth(width);
        var state = await _projects.LoadStateAsync(projectRoot);
        var stages = state.Stages
            .OrderBy(item => item.Index)
            .Select(item =>
            {
                var clone = CloneStage(item);
                if (string.Equals(clone.Id, stageId, StringComparison.OrdinalIgnoreCase))
                {
                    clone.Width = normalized;
                }

                return clone;
            })
            .ToList();

        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.ReplaceStagesAsync(projectRoot, stages));
    }

    private async Task RemoveColumnAsync(string projectRoot, string stageId)
    {
        var state = await _projects.LoadStateAsync(projectRoot);
        if (state.Stages.Count <= 1)
        {
            await ConfirmDialog.ShowMessageAsync(this, "Cannot remove stage", "At least one stage is required.", "OK");
            return;
        }

        var stage = state.Stages.FirstOrDefault(item =>
            string.Equals(item.Id, stageId, StringComparison.OrdinalIgnoreCase));
        if (stage is null)
        {
            return;
        }

        var cards = state.Cards
            .Where(card => DodaluBoardRules.IsTopLevelInStage(card, stageId))
            .ToList();
        if (cards.Count > 0)
        {
            var others = state.Stages
                .Where(item => !string.Equals(item.Id, stageId, StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.Index)
                .ToList();
            var decision = await RemoveColumnDialog.ShowAsync(
                this,
                stage.Title,
                others,
                state.Features.UsesCardArchive,
                CurrentDialogPlacement);
            if (decision is null)
            {
                return;
            }

            if (decision.Disposition == RemoveColumnDisposition.MoveCards)
            {
                if (string.IsNullOrWhiteSpace(decision.TargetStageId))
                {
                    return;
                }

                foreach (var card in cards)
                {
                    await _mediator.Send(new MoveCardStageRequest(projectRoot, card.Id, decision.TargetStageId));
                }
            }
            else if (decision.Disposition == RemoveColumnDisposition.DeleteCards)
            {
                await _mediator.Send(new DeleteCardsRequest(
                    projectRoot,
                    cards.Select(card => card.Id).ToList()));
            }
            else
            {
                await _mediator.Send(new ArchiveCardsRequest(
                    projectRoot,
                    cards.Select(card => card.Id).ToList()));
            }

            state = await _projects.LoadStateAsync(projectRoot);
        }

        var remaining = state.Stages
            .Where(item => !string.Equals(item.Id, stageId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Index)
            .Select((item, index) =>
            {
                var clone = CloneStage(item);
                clone.Index = (index + 1) * 10;
                return clone;
            })
            .ToList();

        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.ReplaceStagesAsync(projectRoot, remaining));
    }

    private async Task ReorderColumnsAsync(string projectRoot, IReadOnlyList<StageDefinition> stages)
    {
        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.ReplaceStagesAsync(projectRoot, stages));
    }

    private async Task SaveCollapsedStagesAsync(string projectRoot, IReadOnlyList<string> stageIds)
    {
        await _shellSessionGate.WaitAsync();
        try
        {
            var session = await _projects.LoadShellSessionAsync(projectRoot);
            session.CollapsedStageIds = stageIds.ToList();
            await _projects.SaveShellSessionAsync(projectRoot, session);
            RememberShell(session);
        }
        finally
        {
            _shellSessionGate.Release();
        }
    }

    private async Task SaveArchivedColumnCollapsedAsync(string projectRoot, bool collapsed)
    {
        await _shellSessionGate.WaitAsync();
        try
        {
            var session = await _projects.LoadShellSessionAsync(projectRoot);
            session.ArchivedColumnCollapsed = collapsed;
            await _projects.SaveShellSessionAsync(projectRoot, session);
            RememberShell(session);
        }
        finally
        {
            _shellSessionGate.Release();
        }
    }

    private async Task MoveColumnAsync(string projectRoot, string stageId, int delta)
    {
        var state = await _projects.LoadStateAsync(projectRoot);
        var ordered = state.Stages.OrderBy(stage => stage.Index).Select(CloneStage).ToList();
        var index = ordered.FindIndex(stage =>
            string.Equals(stage.Id, stageId, StringComparison.OrdinalIgnoreCase));
        var target = index + delta;
        if (index < 0 || target < 0 || target >= ordered.Count)
        {
            return;
        }

        (ordered[index], ordered[target]) = (ordered[target], ordered[index]);
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].Index = (i + 1) * 10;
        }

        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.ReplaceStagesAsync(projectRoot, ordered));
    }

    private static StageDefinition CloneStage(StageDefinition stage)
    {
        return new StageDefinition
        {
            Id = stage.Id,
            Title = stage.Title,
            Index = stage.Index,
            BackgroundColor = stage.BackgroundColor,
            Width = stage.Width
        };
    }

    private static string CreateUniqueStageId(string baseId, DodaluState state)
    {
        var normalized = DodaluBoardRules.NormalizeStageId(baseId, baseId);
        if (!state.Stages.Any(stage => string.Equals(stage.Id, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            return normalized;
        }

        for (var suffix = 2; suffix < 10_000; suffix++)
        {
            var candidate = $"{normalized}-{suffix}";
            if (!state.Stages.Any(stage => string.Equals(stage.Id, candidate, StringComparison.OrdinalIgnoreCase)))
            {
                return candidate;
            }
        }

        return $"{normalized}-{Guid.NewGuid():N}"[..32];
    }

    private async Task OpenBoardSettingsAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentProjectRoot))
        {
            return;
        }

        if (_agentsDock.IsVisible)
        {
            await CloseAgentsPaneAsync();
            return;
        }

        if (_agentsPopup is { IsOpen: true })
        {
            _agentsPopup.Close();
            _agentsPopup = null;
        }

        if (_boardEditDock.IsVisible)
        {
            await CloseBoardEditPaneAsync();
            _isBoardEditing = false;
            UpdateBoardEditButtonAppearance();
            if (_dashboardContentHost.Content is DashboardView dashboard)
            {
                dashboard.IsBoardEditing = false;
            }
        }

        var projectRoot = _currentProjectRoot;
        var content = new AgentsFlyout(
            projectRoot,
            _projects,
            _mcpRegistration,
            _agentGuidance);
        content.AttachDismiss(() => _ = CloseAgentsPaneAsync());
        _agentsFlyout = content;
        _agentsHost.Content = content;
        _agentsDock.IsVisible = true;
        KeyboardFocusNavigation.ScheduleFocusInto(content);
        await Task.CompletedTask;
    }

    private async Task CloseAgentsPaneAsync()
    {
        var projectRoot = _currentProjectRoot;
        _agentsFlyout = null;
        _agentsHost.Content = null;
        _agentsDock.IsVisible = false;

        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            return;
        }

        await RefreshDashboardStateAsync(
            projectRoot,
            await _projects.LoadStateAsync(projectRoot));
    }

    private void OpenAppSettingsPane()
    {
        if (_welcomeHost.Content is not WelcomeView welcome)
        {
            return;
        }

        if (welcome.IsSettingsOpen)
        {
            CloseAppSettingsPane();
            return;
        }

        if (_machineAgentsPopup is { IsOpen: true })
        {
            _machineAgentsPopup.Close();
            _machineAgentsPopup = null;
        }

        var content = new AboutFlyout(
            _appOptions,
            _updates,
            _mcpRegistration,
            async () => await PromptForUpdateIfAvailableAsync(interactiveIfNone: true),
            themeChangedAsync: async mode =>
            {
                await _appOptions.SetThemeModeAsync(mode);
                ApplyAppTheme(mode);
            },
            mode: AboutFlyoutMode.AppSettings,
            embedded: true);
        _appSettingsFlyout = content;
        welcome.ShowSettingsContent(content);
        KeyboardFocusNavigation.ScheduleFocusInto(content);
    }

    private void CloseAppSettingsPane()
    {
        _appSettingsFlyout = null;
        if (_welcomeHost.Content is WelcomeView welcome)
        {
            welcome.HideSettingsContent();
        }
    }

    private void OpenMachineAgents(Control launcher)
    {
        if (_welcomeHost.Content is WelcomeView { IsSettingsOpen: true })
        {
            CloseAppSettingsPane();
        }

        if (_machineAgentsPopup is { IsOpen: true })
        {
            _machineAgentsPopup.Close();
            return;
        }

        var content = new AboutFlyout(
            _appOptions,
            _updates,
            _mcpRegistration,
            mode: AboutFlyoutMode.MachineAgents);
        var popup = LightDismissPopupHelper.ShowNear(
            this,
            launcher,
            content,
            minWidth: 400,
            minHeight: 200);
        _machineAgentsPopup = popup;
        popup.Closed += (_, _) =>
        {
            if (ReferenceEquals(_machineAgentsPopup, popup))
            {
                _machineAgentsPopup = null;
            }
        };
    }

    private async Task CreateCardAsync(
        string projectRoot,
        DodaluState state,
        string stageId,
        Control? launcher)
    {
        var created = await _dashboardController.CreateCardAsync(
            projectRoot,
            stageId,
            title: "New card",
            summary: null);
        await ApplyDashboardCardCommandResultAsync(projectRoot, created);
        if (created.Outcome != DashboardCardCommandOutcome.Refreshed || created.Card is null)
        {
            return;
        }

        // Board refresh rebuilds the stage UI, so the + button launcher is detached.
        // Wait for the new card to lay out and scroll into view before anchoring the editor.
        var dashboard = _dashboardContentHost.Content as DashboardView;
        dashboard?.SelectCreatedCard(created.Card.Id);
        var cardLauncher = dashboard is null
            ? null
            : await dashboard.PrepareCardEditLauncherAsync(created.Card.Id);
        await OpenLiveCardEditorAsync(projectRoot, created.Card, cardLauncher, createdInThisSession: true);
    }

    private async Task CreateBucketAsync(string projectRoot, string stageId, Control? launcher)
    {
        var created = await _dashboardController.CreateBucketAsync(
            projectRoot,
            stageId,
            title: "New bucket");
        await ApplyDashboardCardCommandResultAsync(projectRoot, created);
        if (created.Outcome != DashboardCardCommandOutcome.Refreshed || created.Card is null)
        {
            return;
        }

        var dashboard = _dashboardContentHost.Content as DashboardView;
        var bucketLauncher = dashboard is null
            ? launcher
            : await dashboard.PrepareCardEditLauncherAsync(created.Card.Id) ?? launcher;
        await OpenLiveBucketEditorAsync(projectRoot, created.Card, bucketLauncher);
    }

    private async Task PutCardsInBucketAsync(
        string projectRoot,
        IReadOnlyList<string> cardIds,
        Control? launcher)
    {
        var created = await _dashboardController.PutCardsInBucketAsync(
            projectRoot,
            cardIds,
            title: "New bucket");
        await ApplyDashboardCardCommandResultAsync(projectRoot, created);
        if (_dashboardContentHost.Content is DashboardView dashboardAfterCreate)
        {
            dashboardAfterCreate.ClearCardSelection();
        }

        if (created.Outcome != DashboardCardCommandOutcome.Refreshed || created.Card is null)
        {
            return;
        }

        var dashboard = _dashboardContentHost.Content as DashboardView;
        var bucketLauncher = dashboard is null
            ? launcher
            : await dashboard.PrepareCardEditLauncherAsync(created.Card.Id) ?? launcher;
        await OpenLiveBucketEditorAsync(projectRoot, created.Card, bucketLauncher);
    }

    private async Task CreateCardInBucketAsync(string projectRoot, string bucketId, Control? launcher)
    {
        var created = await _dashboardController.CreateCardInBucketAsync(projectRoot, bucketId, "New card");
        await ApplyDashboardCardCommandResultAsync(projectRoot, created);
        if (created.Outcome != DashboardCardCommandOutcome.Refreshed || created.Card is null)
        {
            return;
        }

        var dashboard = _dashboardContentHost.Content as DashboardView;
        dashboard?.SelectCreatedCard(created.Card.Id);
        var cardLauncher = dashboard is null
            ? launcher
            : await dashboard.PrepareCardEditLauncherAsync(created.Card.Id) ?? launcher;
        await OpenLiveCardEditorAsync(projectRoot, created.Card, cardLauncher, createdInThisSession: true);
    }

    private async Task MoveCardsIntoBucketAsync(
        string projectRoot,
        IReadOnlyList<string> cardIds,
        string bucketId,
        string? beforeCardId)
    {
        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.MoveCardsIntoBucketAsync(projectRoot, cardIds, bucketId, beforeCardId));
    }

    private async Task EditCardAsync(string projectRoot, CardRecord card, Control? launcher = null)
    {
        if (DodaluBoardRules.IsBucket(card))
        {
            await EditBucketAsync(projectRoot, card, launcher);
            return;
        }

        await OpenLiveCardEditorAsync(projectRoot, card, launcher);
    }

    private async Task EditBucketAsync(string projectRoot, CardRecord bucket, Control? launcher)
    {
        await OpenLiveBucketEditorAsync(projectRoot, bucket, launcher);
    }

    private async Task OpenLiveBucketEditorAsync(
        string projectRoot,
        CardRecord bucket,
        Control? launcher)
    {
        var latest = await _projects.LoadStateAsync(projectRoot);
        var working = latest.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, bucket.Id, StringComparison.OrdinalIgnoreCase)) ?? bucket;

        _liveCardEditActive = true;
        _liveEditCardId = working.Id;
        _liveEditStageId = null;
        _deferredBoardStateAfterLiveEdit = null;
        _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
        bool deleted;
        try
        {
            deleted = await BucketCreateDialog.ShowLiveAsync(
                this,
                working.Title,
                working.Tags,
                latest.Tags,
                launcher,
                persistAsync: async patch =>
                {
                    _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
                    if (!BucketFieldsMatch(working, patch))
                    {
                        await ApplyDashboardCardCommandResultAsync(
                            projectRoot,
                            await _dashboardController.UpdateCardAsync(
                                projectRoot,
                                working,
                                patch.Title,
                                summary: null,
                                backingDoc: null,
                                tagIds: patch.TagIds,
                                ensureDocument: false));
                        working.Title = patch.Title;
                        working.Tags = patch.TagIds.ToList();
                    }

                    await ApplyLiveStageIfChangedAsync(projectRoot, working, patch.StageId);
                },
                manageTagsAsync: OpenManageTagsReturningCatalogAsync,
                allowDelete: true,
                useCardArchive: latest.Features.UsesCardArchive,
                stages: latest.Stages,
                selectedStageId: DodaluBoardRules.GetParentStageId(latest, working));
        }
        finally
        {
            _liveCardEditActive = false;
            _liveEditCardId = null;
            _liveEditStageId = null;
            _projectStateWatcher.SuppressReloadsUntil(DateTimeOffset.UtcNow.Add(LocalStateWriteSuppress));
            var deferred = _deferredBoardStateAfterLiveEdit;
            _deferredBoardStateAfterLiveEdit = null;
            if (deferred is not null
                && string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                await RefreshDashboardStateAsync(projectRoot, deferred);
            }
        }

        if (deleted)
        {
            var latestAfterEdit = await _projects.LoadStateAsync(projectRoot);
            var current = latestAfterEdit.Cards.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, working.Id, StringComparison.OrdinalIgnoreCase));
            if (current is null || !DodaluBoardRules.IsBucket(current))
            {
                return;
            }

            if (DodaluBoardRules.ActiveChildCount(latestAfterEdit, current.Id) > 0)
            {
                await DeleteBucketAsync(projectRoot, current, launcher);
            }
            else
            {
                await RemoveCardAsync(projectRoot, current);
            }
        }
    }

    private async Task DeleteBucketAsync(string projectRoot, CardRecord bucket, Control? launcher)
    {
        var state = await _projects.LoadStateAsync(projectRoot);
        var working = state.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, bucket.Id, StringComparison.OrdinalIgnoreCase));
        if (working is null || !DodaluBoardRules.IsBucket(working))
        {
            return;
        }

        var activeChildren = state.Cards
            .Where(card =>
                !card.IsArchived
                && card.Parent?.IsBucket(working.Id) == true)
            .ToList();
        if (activeChildren.Count == 0)
        {
            await RemoveCardAsync(projectRoot, working);
            return;
        }

        BucketChildDisposition disposition;
        string? targetStageId = null;
        {
            var bucketStageId = DodaluBoardRules.GetParentStageId(state, working);
            var stages = state.Stages
                .OrderBy(item =>
                    string.Equals(item.Id, bucketStageId, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(item => item.Index)
                .ToList();
            var decision = await RemoveColumnDialog.ShowAsync(
                this,
                working.Title,
                stages,
                state.Features.UsesCardArchive,
                CurrentDialogPlacement,
                launcher,
                windowTitle: "Delete bucket",
                message:
                    $"“{DashboardView.DisplayCardTitle(working)}” contains cards. Choose what to do with them before deleting the bucket.",
                moveOptionContent: "Move Cards to a Stage",
                confirmContent: "Delete");
            if (decision is null)
            {
                return;
            }

            if (decision.Disposition == RemoveColumnDisposition.MoveCards)
            {
                if (string.IsNullOrWhiteSpace(decision.TargetStageId))
                {
                    return;
                }

                disposition = BucketChildDisposition.MoveToStage;
                targetStageId = decision.TargetStageId;
            }
            else if (decision.Disposition == RemoveColumnDisposition.DeleteCards)
            {
                disposition = BucketChildDisposition.Delete;
            }
            else
            {
                disposition = BucketChildDisposition.Archive;
            }
        }

        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.DeleteBucketAsync(
                projectRoot,
                working.Id,
                disposition,
                targetStageId));
    }

    private async Task OpenLiveCardEditorAsync(
        string projectRoot,
        CardRecord card,
        Control? launcher,
        bool createdInThisSession = false)
    {
        var latest = await _projects.LoadStateAsync(projectRoot);
        var working = latest.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, card.Id, StringComparison.OrdinalIgnoreCase)) ?? card;
        var initialBackingDoc = working.BackingDoc;

        _liveCardEditActive = true;
        _liveEditCardId = working.Id;
        _liveEditStageId = null;
        _deferredBoardStateAfterLiveEdit = null;
        // Cover the whole edit session so autosave FS events do not tear down the popup
        // without a controlled release → refresh → reanchor.
        _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
        GetCardEffortResult? cardEffort = null;
        if (latest.Features.UsesEffort)
        {
            cardEffort = await _mediator.Send(new GetCardEffortRequest(projectRoot, working.Id));
        }

        var cardNotes = await _mediator.Send(new ListCardNotesRequest(projectRoot, working.Id));

        bool deleted;
        try
        {
            deleted = await CardEditDialog.ShowLiveAsync(
                this,
                projectRoot,
                working.Title,
                working.Summary,
                working.BackingDoc,
                working.Tags,
                latest.Tags,
                launcher,
                persistAsync: async patch =>
                {
                    var ensureDocument = !string.IsNullOrWhiteSpace(patch.BackingDoc)
                        && !string.Equals(
                            NormalizeOptionalPath(patch.BackingDoc),
                            NormalizeOptionalPath(initialBackingDoc),
                            StringComparison.OrdinalIgnoreCase);
                    if (ensureDocument)
                    {
                        initialBackingDoc = patch.BackingDoc;
                    }

                    // Keep suppress alive across rapid autosaves.
                    _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
                    var previousBacking = working.BackingDoc;
                    if (!CardFieldsMatch(working, patch))
                    {
                        await ApplyDashboardCardCommandResultAsync(
                            projectRoot,
                            await _dashboardController.UpdateCardAsync(
                                projectRoot,
                                working,
                                patch.Title,
                                patch.Summary,
                                patch.BackingDoc,
                                patch.TagIds,
                                ensureDocument: ensureDocument));
                        working.Title = patch.Title;
                        working.Summary = patch.Summary;
                        working.BackingDoc = patch.BackingDoc;
                        working.Tags = patch.TagIds.ToList();
                    }

                    await ApplyLiveStageIfChangedAsync(projectRoot, working, patch.StageId);

                    // Spec removed and file deleted — don't leave the docs pane on a ghost doc.
                    if (string.IsNullOrWhiteSpace(patch.BackingDoc)
                        && BackingDocumentConventions.IsVersionedMarkdownPath(previousBacking)
                        && !BackingDocumentExists(projectRoot, previousBacking))
                    {
                        CloseCardDocumentIfShowing(previousBacking);
                    }
                },
                manageTagsAsync: OpenManageTagsReturningCatalogAsync,
                openSpecAsync: async () =>
                {
                    var state = await _projects.LoadStateAsync(projectRoot);
                    var current = state.Cards.FirstOrDefault(candidate =>
                        string.Equals(candidate.Id, working.Id, StringComparison.OrdinalIgnoreCase));
                    if (current is not null)
                    {
                        await OpenCardDocumentAsync(projectRoot, current);
                    }
                },
                specDocumentsDirectory: latest.SpecDocumentsDirectory,
                summaryDisplayLength: latest.SummaryDisplayLength,
                allowDelete: true,
                useCardArchive: latest.Features.UsesCardArchive,
                stages: latest.Stages,
                selectedStageId: DodaluBoardRules.GetParentStageId(latest, working),
                useEffort: latest.Features.UsesEffort,
                effortSuffix: latest.EffortSuffix,
                cardId: working.Id,
                initialEstimate: cardEffort?.Snapshot.InitialEstimate,
                workEntries: cardEffort?.Entries,
                setInitialEstimateAsync: latest.Features.UsesEffort
                    ? async estimate =>
                    {
                        await _mediator.Send(new SetCardInitialEstimateRequest(projectRoot, working.Id, estimate));
                        await RefreshWorkFacesAsync(projectRoot);
                    }
                    : null,
                addWorkAsync: latest.Features.UsesEffort
                    ? async result =>
                    {
                        var created = await _mediator.Send(new AddWorkEntryRequest(
                            projectRoot,
                            working.Id,
                            result.Date,
                            result.Time,
                            result.Spent,
                            result.Remaining));
                        await RefreshWorkFacesAsync(projectRoot);
                        return created.Entry;
                    }
                    : null,
                updateWorkAsync: latest.Features.UsesEffort
                    ? async (entryId, result) =>
                    {
                        var updated = await _mediator.Send(new UpdateWorkEntryRequest(
                            projectRoot,
                            working.Id,
                            entryId,
                            result.Date,
                            result.Time,
                            ClearTime: result.Time is null,
                            result.Spent,
                            result.Remaining));
                        await RefreshWorkFacesAsync(projectRoot);
                        return updated.Entry;
                    }
                    : null,
                deleteWorkAsync: latest.Features.UsesEffort
                    ? async entryId =>
                    {
                        await _mediator.Send(new DeleteWorkEntryRequest(projectRoot, working.Id, entryId));
                        await RefreshWorkFacesAsync(projectRoot);
                    }
                    : null,
                initialAttachments: working.Attachments,
                addAttachmentFilesAsync: async (paths, source) =>
                {
                    _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
                    var added = await _cardAttachments.AddFilesAsync(projectRoot, working.Id, paths, source);
                    await CaptureBoardStateAfterLocalWriteAsync(projectRoot);
                    return added;
                },
                addAttachmentPasteAsync: async (bytes, extension) =>
                {
                    _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
                    var added = await _cardAttachments.AddImageBytesAsync(
                        projectRoot,
                        working.Id,
                        bytes,
                        extension);
                    await CaptureBoardStateAfterLocalWriteAsync(projectRoot);
                    return added;
                },
                removeAttachmentAsync: async (relativePath, deleteFile) =>
                {
                    _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
                    await _cardAttachments.RemoveAsync(projectRoot, working.Id, relativePath, deleteFile);
                    await CaptureBoardStateAfterLocalWriteAsync(projectRoot);
                },
                setAttachmentShowOnFaceAsync: async (relativePath, showOnFace) =>
                {
                    _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
                    await _cardAttachments.SetShowOnFaceAsync(
                        projectRoot,
                        working.Id,
                        relativePath,
                        showOnFace);
                    await CaptureBoardStateAfterLocalWriteAsync(projectRoot);
                },
                reorderAttachmentsAsync: async paths =>
                {
                    _projectStateWatcher.SuppressReloadsFor(TimeSpan.FromHours(1));
                    await _cardAttachments.ReorderAsync(projectRoot, working.Id, paths);
                    await CaptureBoardStateAfterLocalWriteAsync(projectRoot);
                },
                confirmAttachmentCopyAsync: async (entries, launcher) =>
                    await ConfirmAttachmentCopyAsync(projectRoot, entries, launcher),
                notes: cardNotes.Notes,
                addNoteAsync: text => AddCardNoteFromUiAsync(projectRoot, working.Id, text),
                deleteNoteAsync: noteId => DeleteCardNoteFromUiAsync(projectRoot, working.Id, noteId));
        }
        finally
        {
            _liveCardEditActive = false;
            _liveEditCardId = null;
            _liveEditStageId = null;
            // End the long edit-session suppress; keep a short window for the dismiss flush write.
            _projectStateWatcher.SuppressReloadsUntil(DateTimeOffset.UtcNow.Add(LocalStateWriteSuppress));
            _deferredBoardStateAfterLiveEdit = null;
            if (string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                // Reload from disk so attachment / face-image writes made under suppress
                // are not stuck only in dodalu.json while the board keeps a stale clone.
                var state = await _projects.LoadStateAsync(projectRoot);
                await RefreshDashboardStateAsync(projectRoot, state);
            }
        }

        if (deleted)
        {
            await RemoveCardAsync(projectRoot, working, skipConfirm: createdInThisSession);
        }
    }

    private async Task ApplyLiveStageIfChangedAsync(
        string projectRoot,
        CardRecord working,
        string? stageId)
    {
        if (string.IsNullOrWhiteSpace(stageId))
        {
            return;
        }

        var state = await _projects.LoadStateAsync(projectRoot);
        var current = state.Cards.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, working.Id, StringComparison.OrdinalIgnoreCase));
        if (current is null)
        {
            return;
        }

        var currentStage = DodaluBoardRules.GetParentStageId(state, current);
        if (string.Equals(currentStage, stageId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var result = await _dashboardController.MoveCardStageAsync(projectRoot, current, stageId);
        if (result.Outcome != DashboardCardCommandOutcome.Refreshed || result.State is null)
        {
            await ApplyDashboardCardCommandResultAsync(projectRoot, result);
            return;
        }

        working.Parent = CardParent.ForStage(stageId);
        // Stage moves need a full board rebuild; defer until the editor closes so the popup stays open.
        _projectStateWatcher.SuppressReloadsFor(LocalStateWriteSuppress);
        var deferred = await _projects.LoadStateAsync(projectRoot);
        ApplyLiveEditBoardPreview(deferred);
    }

    private static bool CardFieldsMatch(CardRecord working, CardLiveEditPatch patch) =>
        string.Equals(working.Title ?? "", patch.Title ?? "", StringComparison.Ordinal)
        && string.Equals(working.Summary ?? "", patch.Summary ?? "", StringComparison.Ordinal)
        && string.Equals(
            NormalizeOptionalPath(working.BackingDoc),
            NormalizeOptionalPath(patch.BackingDoc),
            StringComparison.OrdinalIgnoreCase)
        && TagsMatch(working.Tags, patch.TagIds);

    private static bool BucketFieldsMatch(CardRecord working, BucketLiveEditPatch patch) =>
        string.Equals(working.Title ?? "", patch.Title ?? "", StringComparison.Ordinal)
        && TagsMatch(working.Tags, patch.TagIds);

    private static bool TagsMatch(IReadOnlyList<string>? left, IReadOnlyList<string>? right)
    {
        var first = left ?? [];
        var second = right ?? [];
        if (first.Count != second.Count)
        {
            return false;
        }

        for (var i = 0; i < first.Count; i++)
        {
            if (!string.Equals(first[i], second[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static string? NormalizeOptionalPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        return path.Trim().Replace('\\', '/').TrimStart('/');
    }

    private static bool BackingDocumentExists(string projectRoot, string? backingDoc)
    {
        if (!BackingDocumentConventions.IsVersionedMarkdownPath(backingDoc))
        {
            return false;
        }

        var relative = BackingDocumentConventions.NormalizePath(backingDoc!);
        var absolute = Path.GetFullPath(Path.Combine(
            projectRoot,
            relative.Replace('/', Path.DirectorySeparatorChar)));
        return File.Exists(absolute);
    }

    private void CloseCardDocumentIfShowing(string? relativePath)
    {
        var current = _cardDocumentPane.CurrentDocument;
        if (current is null || string.IsNullOrWhiteSpace(relativePath))
        {
            return;
        }

        var open = NormalizeOptionalPath(current.RelativePath);
        var cleared = NormalizeOptionalPath(relativePath);
        if (!string.Equals(open, cleared, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        CloseCardDocument();
    }

    private async Task OpenManageTagsAsync(Control? launcher = null)
    {
        await EnsureBoardEditTagsTabAsync();
    }

    private async Task EnsureBoardEditTagsTabAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentProjectRoot))
        {
            return;
        }

        if (!_isBoardEditing)
        {
            // Set editing first so BoardEditButton.IsCheckedChanged does not double-open.
            _isBoardEditing = true;
            UpdateBoardEditButtonAppearance();
            UpdateHeaderToolVisibility();
            UpdateProjectTitleDisplay();
            UpdateBoardSearchChrome();
            if (_dashboardContentHost.Content is DashboardView dashboard)
            {
                dashboard.IsBoardEditing = true;
            }

            if (_boardEditButton.IsChecked != true)
            {
                _boardEditButton.IsChecked = true;
            }

            await OpenBoardEditPaneAsync();
        }
        else if (!_boardEditDock.IsVisible || _boardEditFlyout is null)
        {
            await OpenBoardEditPaneAsync();
        }

        _boardEditFlyout?.SelectTagsTab();
    }

    private async Task<IReadOnlyList<TagDefinition>?> OpenManageTagsReturningCatalogAsync(Control? launcher)
    {
        if (string.IsNullOrWhiteSpace(_currentProjectRoot))
        {
            return null;
        }

        var projectRoot = _currentProjectRoot;
        _boardEditClosedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await EnsureBoardEditTagsTabAsync();
        if (!_boardEditDock.IsVisible)
        {
            _boardEditClosedTcs = null;
            return null;
        }

        await _boardEditClosedTcs.Task;

        if (!string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var state = await _projects.LoadStateAsync(projectRoot);
        return state.Tags;
    }

    private async Task RemoveCardAsync(string projectRoot, CardRecord card, bool skipConfirm = false)
    {
        var state = await _projects.LoadStateAsync(projectRoot);
        if (state.Features.UsesCardArchive || skipConfirm)
        {
            // Soft-archive is undoable via Archived — no confirm.
            // Fresh create-then-delete also skips confirm (user abandoned the add flow).
            await ApplyDashboardCardCommandResultAsync(
                projectRoot,
                await _dashboardController.RemoveCardAsync(projectRoot, card));
            return;
        }

        var title = DashboardView.DisplayCardTitle(card);
        var confirmed = await ConfirmDialog.ShowAsync(
            this,
            "Delete card?",
            $"Permanently delete “{title}” from the board? Spec and files in the card folder are removed; other project links are left alone.",
            "Delete",
            "Cancel",
            CurrentDialogPlacement);
        if (!confirmed)
        {
            return;
        }

        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.RemoveCardAsync(projectRoot, card));
    }

    private async Task DeleteArchivedCardAsync(string projectRoot, CardRecord card)
    {
        var title = DashboardView.DisplayCardTitle(card);
        var confirmed = await ConfirmDialog.ShowAsync(
            this,
            "Delete archived card?",
            $"Permanently delete “{title}”? Spec and files in the card folder are removed; other project links are left alone.",
            "Delete",
            "Cancel",
            CurrentDialogPlacement);
        if (!confirmed)
        {
            return;
        }

        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.DeleteCardsAsync(projectRoot, [card.Id]));
    }

    private async Task DeleteAllArchivedCardsAsync(string projectRoot, Control? launcher)
    {
        var state = await _projects.LoadStateAsync(projectRoot);
        var cards = state.Cards.Where(card => card.IsArchived).ToList();
        if (cards.Count == 0)
        {
            return;
        }

        var countLabel = cards.Count == 1 ? "1 archived card" : $"{cards.Count} archived cards";
        var confirmed = await ConfirmDialog.ShowAsync(
            this,
            "Delete all archived cards?",
            $"Permanently delete {countLabel}? Specs and files in each card folder are removed; other project links are left alone.",
            "Delete",
            "Cancel",
            CurrentDialogPlacement,
            launcher);
        if (!confirmed)
        {
            return;
        }

        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.DeleteCardsAsync(
                projectRoot,
                cards.Select(card => card.Id).ToList()));
    }

    private async Task DeleteVisibleCardsAsync(
        string projectRoot,
        string? stageTitle,
        IReadOnlyList<string> cardIds,
        Control? launcher)
    {
        if (cardIds.Count == 0)
        {
            return;
        }

        var state = await _projects.LoadStateAsync(projectRoot);
        if (state.Features.UsesCardArchive)
        {
            // Soft-archive is undoable via Archived — no confirm.
            await ApplyDashboardCardCommandResultAsync(
                projectRoot,
                await _dashboardController.DeleteVisibleCardsAsync(projectRoot, cardIds));
            return;
        }

        var countLabel = cardIds.Count == 1 ? "1 card" : $"{cardIds.Count} cards";
        var stageBit = string.IsNullOrWhiteSpace(stageTitle) ? "" : $" from “{stageTitle}”";
        var confirmed = await ConfirmDialog.ShowAsync(
            this,
            "Delete cards?",
            $"Permanently delete {countLabel}{stageBit}? Specs and files in each card folder are removed; other project links are left alone.",
            "Delete",
            "Cancel",
            CurrentDialogPlacement,
            launcher);
        if (!confirmed)
        {
            return;
        }

        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.DeleteVisibleCardsAsync(projectRoot, cardIds));
    }

    private async Task<bool> TrySetBoardFeaturesAsync(string projectRoot, BoardFeatures desired)
    {
        var state = await _projects.LoadStateAsync(projectRoot);
        var current = state.Features;
        var turningArchiveOff = current.UsesCardArchive && !desired.UsesCardArchive;

        if (turningArchiveOff)
        {
            var archived = state.Cards.Where(card => card.IsArchived).ToList();
            if (archived.Count > 0)
            {
                var columns = state.Stages.OrderBy(stage => stage.Index).ToList();
                var decision = await DisableArchiveDialog.ShowAsync(
                    this,
                    archived.Count,
                    columns,
                    CurrentDialogPlacement,
                    _boardEditButton);
                if (decision is null)
                {
                    return false;
                }

                if (decision.Disposition == DisableArchiveDisposition.MoveToColumn)
                {
                    if (string.IsNullOrWhiteSpace(decision.TargetStageId))
                    {
                        return false;
                    }

                    await _mediator.Send(new MoveCardsToStageRequest(
                        projectRoot,
                        archived.Select(card => card.Id).ToList(),
                        decision.TargetStageId));
                }
                else
                {
                    var confirmed = await ConfirmDialog.ShowAsync(
                        this,
                        "Delete archived cards?",
                        $"Permanently delete {archived.Count} archived card(s) before turning off archive? Specs and files in each card folder are removed.",
                        "Delete",
                        "Cancel",
                        CurrentDialogPlacement,
                        _boardEditButton);
                    if (!confirmed)
                    {
                        return false;
                    }

                    await _mediator.Send(new DeleteCardsRequest(
                        projectRoot,
                        archived.Select(card => card.Id).ToList()));
                }
            }
        }

        await _mediator.Send(new UpdateBoardFeaturesRequest(projectRoot, desired.Clone()));

        await RefreshBoardAfterFeaturesChangeAsync(projectRoot);
        return true;
    }

    private async Task RefreshBoardAfterFeaturesChangeAsync(string projectRoot)
    {
        var state = await _projects.LoadStateAsync(projectRoot);
        if (!string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (_dashboardContentHost.Content is DashboardView dashboard)
        {
            var workFile = state.Features.UsesEffort
                ? await _workStore.LoadAsync(projectRoot)
                : DodaluWorkFile.CreateEmpty();
            dashboard.SetBoard(projectRoot, state, workFile);
        }

        UpdateHeaderToolVisibility();
    }

    private async Task RestoreShellSessionAsync(
        string projectRoot,
        DodaluState state,
        DashboardView dashboard,
        ProjectShellSession session)
    {
        try
        {
            if (!session.DocsPaneOpen || session.CurrentDocument is null)
            {
                CloseCardDocument();
                return;
            }

            var content = await _cardDocumentPane.RestoreSessionAsync(
                projectRoot,
                state,
                session.CurrentDocument,
                session.DocumentBackStack);
            if (content is not null)
            {
                await ShowCardDocumentAsync(content, persistShell: false);
            }
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not restore shell session", ex, new Dictionary<string, string?>
            {
                ["projectRoot"] = projectRoot
            });
        }
    }

    private async Task SaveShellSessionAsync()
    {
        if (DateTimeOffset.UtcNow < _suspendAutomaticShellSaveUntil || _applyingStoredPaneLayout)
        {
            return;
        }

        var projectRoot = _currentProjectRoot;
        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            return;
        }

        var recordUndo = !_boardUndo.SuppressRecording;
        await _shellSessionGate.WaitAsync();
        try
        {
            var dashboard = _dashboardContentHost.Content as DashboardView;
            var current = _cardDocumentPane.CurrentDocument;
            var session = await _projects.LoadShellSessionAsync(projectRoot);
            session.SelectedCardIds = [];
            session.LastSelectedCardId = null;
            session.DocsPaneOpen = current is not null;
            session.CurrentDocument = current is null
                ? null
                : new ProjectShellDocumentRef
                {
                    CardId = string.IsNullOrWhiteSpace(current.CardId) ? null : current.CardId,
                    RelativePath = current.RelativePath,
                    Anchor = current.Anchor
                };
            session.DocumentBackStack = _cardDocumentPane.BackStackOldestFirst
                .Select(doc => new ProjectShellDocumentRef
                {
                    CardId = string.IsNullOrWhiteSpace(doc.CardId) ? null : doc.CardId,
                    RelativePath = doc.RelativePath,
                    Anchor = doc.Anchor
                })
                .ToList();
            if (dashboard is not null)
            {
                session.ArchivedColumnCollapsed = dashboard.ArchivedColumnCollapsed;
            }

            await _projects.SaveShellSessionAsync(projectRoot, session, recordUndo: recordUndo);
            RememberShell(session);
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not save shell session", ex, new Dictionary<string, string?>
            {
                ["projectRoot"] = projectRoot
            });
        }
        finally
        {
            _shellSessionGate.Release();
        }
    }

    private async Task MoveCardStageAsync(
        string projectRoot,
        CardRecord card,
        string targetStage,
        string? beforeCardId = null,
        bool insertAtPosition = false)
    {
        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.MoveCardStageAsync(
                projectRoot,
                card,
                targetStage,
                beforeCardId,
                insertAtPosition));
    }

    private async Task MoveVisibleCardsAsync(
        string projectRoot,
        IReadOnlyList<string> cardIds,
        string targetStage,
        string? beforeCardId = null,
        bool insertAtPosition = false)
    {
        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.MoveVisibleCardsAsync(
                projectRoot,
                cardIds,
                targetStage,
                beforeCardId,
                insertAtPosition));
    }

    private async Task AdjustSelectedCardTagsAsync(
        string projectRoot,
        IReadOnlyList<string> cardIds,
        string? addTagId,
        string? removeTagId)
    {
        await ApplyDashboardCardCommandResultAsync(
            projectRoot,
            await _dashboardController.AdjustSelectedCardTagsAsync(
                projectRoot,
                cardIds,
                addTagId,
                removeTagId));
    }

    private async Task ApplyDashboardCardCommandResultAsync(
        string projectRoot,
        DashboardCardCommandResult result)
    {
        switch (result.Outcome)
        {
            case DashboardCardCommandOutcome.Refreshed when result.State is not null:
                _projectStateWatcher.SuppressReloadsFor(LocalStateWriteSuppress);
                if (_liveCardEditActive)
                {
                    // Do not RenderBoard — that destroys the popup launcher. Patch the face in place.
                    ApplyLiveEditBoardPreview(result.State);
                    return;
                }

                await RefreshDashboardStateAsync(projectRoot, result.State);
                return;
            case DashboardCardCommandOutcome.Failed:
                await ConfirmDialog.ShowMessageAsync(this, result.FailureTitle ?? "Could not update card", result.FailureMessage ?? "Dodalu could not update this card.", "OK");
                return;
            case DashboardCardCommandOutcome.NoChange:
                return;
        }
    }

    private void RememberShell(ProjectShellSession session)
    {
        _knownShellJson = JsonSerializer.SerializeToUtf8Bytes(
            session,
            DodaluJsonOptions.Create(indented: false));
    }

    private void OnBoardPersist(BoardPersistSnapshot snapshot)
    {
        if (_boardUndo.SuppressRecording)
        {
            return;
        }

        _projectStateWatcher.SuppressReloadsFor(LocalStateWriteSuppress);
        _boardUndo.Record(
            new UndoSurfaces
            {
                ProjectRoot = snapshot.ProjectRoot,
                ContentJson = snapshot.ContentJson,
                LookJson = snapshot.LookJson
            },
            coalesceKey: snapshot.CoalesceKey);
    }

    private void OnLookBeforeSave(string projectRoot, byte[] beforeJson)
    {
        if (_boardUndo.SuppressRecording)
        {
            return;
        }

        _projectStateWatcher.SuppressReloadsFor(LocalStateWriteSuppress);
        _boardUndo.Record(new UndoSurfaces
        {
            ProjectRoot = projectRoot,
            LookJson = beforeJson
        });
    }

    private void OnWorkBeforeUpdate(string projectRoot, byte[] beforeJson)
    {
        if (_boardUndo.SuppressRecording)
        {
            return;
        }

        _projectStateWatcher.SuppressReloadsFor(LocalStateWriteSuppress);
        _boardUndo.Record(new UndoSurfaces
        {
            ProjectRoot = projectRoot,
            WorkJson = beforeJson
        });
    }

    private void OnShellBeforeSave(string projectRoot, byte[] beforeJson, string? coalesceKey)
    {
        if (_boardUndo.SuppressRecording || beforeJson.Length == 0)
        {
            return;
        }

        _projectStateWatcher.SuppressReloadsFor(LocalStateWriteSuppress);
        _boardUndo.Record(
            new UndoSurfaces
            {
                ProjectRoot = projectRoot,
                ShellJson = beforeJson
            },
            coalesceKey: coalesceKey);
    }

    private void OnAppChromeBeforeChange(AppChromeSnapshot before, string? coalesceKey)
    {
        if (_boardUndo.SuppressRecording || before.IsEmpty)
        {
            return;
        }

        _boardUndo.Record(
            new UndoSurfaces
            {
                AppChromeJson = _boardUndo.SerializeAppChrome(before)
            },
            coalesceKey: coalesceKey);
    }

    private async Task OnForeignBoardStateReloadedAsync(string projectRoot, DodaluState state)
    {
        if (!string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (_liveCardEditActive)
        {
            _deferredBoardStateAfterLiveEdit = state;
            return;
        }

        if (_dashboardContentHost.Content is DashboardView { BoardState: { } before })
        {
            if (BoardStatesEqual(before, state))
            {
                await RecordForeignWorkAndShellAsync(projectRoot);
                await RefreshNotesAsync(projectRoot);
                return;
            }

            _boardUndo.RecordExternal(projectRoot, before);
            await RecordForeignWorkAndShellAsync(projectRoot);
        }

        await RefreshDashboardStateAsync(projectRoot, state);
        UpdateUndoRedoButtons();
    }

    private async Task RefreshNotesAsync(
        string projectRoot,
        bool rebuildExpanded = true,
        DashboardView? dashboard = null)
    {
        if (!string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // ShowDashboardAsync loads notes before the new dashboard is hosted, so the
        // caller can pass that instance. Other refreshes use the visible board.
        dashboard ??= _dashboardContentHost.Content as DashboardView;
        if (dashboard is null)
        {
            return;
        }

        var state = dashboard.BoardState ?? await _projects.LoadStateAsync(projectRoot);
        var notes = await _notesStore.LoadAllAsync(projectRoot, state.SpecDocumentsDirectory);
        dashboard.SetCardNotes(notes, rebuildExpanded);
    }

    private async Task<IReadOnlyList<CardNote>> AddCardNoteFromUiAsync(
        string projectRoot,
        string cardId,
        string text)
    {
        _projectStateWatcher.SuppressReloadsFor(LocalStateWriteSuppress);
        var result = await _mediator.Send(new AddCardNoteRequest(projectRoot, cardId, text));
        await RefreshNotesAsync(projectRoot);
        return result.Notes;
    }

    private async Task<IReadOnlyList<CardNote>> DeleteCardNoteFromUiAsync(
        string projectRoot,
        string cardId,
        string noteId)
    {
        _projectStateWatcher.SuppressReloadsFor(LocalStateWriteSuppress);
        var result = await _mediator.Send(new DeleteCardNoteRequest(projectRoot, cardId, noteId));
        await RefreshNotesAsync(projectRoot);
        return result.Notes;
    }

    private async Task RecordForeignWorkAndShellAsync(string projectRoot)
    {
        if (_dashboardContentHost.Content is DashboardView dashboard)
        {
            var json = DodaluJsonOptions.Create(indented: false);
            var currentWork = await _workStore.LoadAsync(projectRoot);
            var beforeWork = JsonSerializer.SerializeToUtf8Bytes(dashboard.WorkFile, json);
            var afterWork = JsonSerializer.SerializeToUtf8Bytes(currentWork, json);
            if (!beforeWork.AsSpan().SequenceEqual(afterWork))
            {
                _boardUndo.Record(
                    new UndoSurfaces { ProjectRoot = projectRoot, WorkJson = beforeWork },
                    BoardUndoOrigin.External,
                    coalesceKey: ExternalUndoKey(projectRoot),
                    coalesceWindow: ExternalUndoWindow());
            }
        }

        try
        {
            var session = await _projects.LoadShellSessionAsync(projectRoot);
            var afterShell = JsonSerializer.SerializeToUtf8Bytes(session, DodaluJsonOptions.Create(indented: false));
            if (_knownShellJson is { Length: > 0 }
                && !_knownShellJson.AsSpan().SequenceEqual(afterShell))
            {
                _boardUndo.Record(
                    new UndoSurfaces { ProjectRoot = projectRoot, ShellJson = _knownShellJson },
                    BoardUndoOrigin.External,
                    coalesceKey: ExternalUndoKey(projectRoot),
                    coalesceWindow: ExternalUndoWindow());
            }

            _knownShellJson = afterShell;
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not compare shell for undo", ex);
        }
    }

    private static string ExternalUndoKey(string projectRoot) =>
        "external:" + Path.GetFullPath(projectRoot).TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);

    private TimeSpan ExternalUndoWindow() =>
        TimeSpan.FromSeconds(Math.Max(0, _appOptions.Current.ExternalUndoCoalesceSeconds));

    private bool BoardStatesEqual(DodaluState left, DodaluState right)
    {
        var json = DodaluJsonOptions.Create(indented: false);
        return JsonSerializer.SerializeToUtf8Bytes(left, json)
            .AsSpan()
            .SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(right, json));
    }

    private void OnDashboardKeyboardNavigate(object? sender, KeyEventArgs e)
    {
        if (!_dashboardShell.IsVisible || _welcomeHost.IsVisible)
        {
            return;
        }

        var focused = FocusManager?.GetFocusedElement();
        if (focused is Visual visual
            && _dashboardContentHost.Content is DashboardView dashboard
            && dashboard.IsVisualAncestorOf(visual))
        {
            return;
        }

        KeyboardFocusNavigation.TryHandleArrowKey(_projectHeader, e);
    }

    private void OnBoardUndoRedoKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsMarkdownEditorFocused())
        {
            return;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl || e.Key != Key.Z)
        {
            return;
        }

        e.Handled = true;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _ = RedoBoardAsync();
            return;
        }

        _ = UndoBoardAsync();
    }

    private void OnHelpKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || IsMarkdownEditorFocused())
        {
            return;
        }

        if (e.Key == Key.F1)
        {
            e.Handled = true;
            _ = OpenHelpAsync(CurrentHelpContextPage());
            return;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl || e.KeyModifiers.HasFlag(KeyModifiers.Shift) || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return;
        }

        // Ctrl+/ — Oem2 is `/` on US layouts; Divide covers numpad.
        if (e.Key is not (Key.Oem2 or Key.Divide or Key.OemQuestion))
        {
            return;
        }

        e.Handled = true;
        _ = OpenHelpAsync(CurrentHelpContextPage());
    }

    private string CurrentHelpContextPage() =>
        _dashboardShell.IsVisible
            ? HelpDocumentService.BoardPage
            : HelpDocumentService.BoardsPage;

    private void OnUiZoomKeyDown(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl)
        {
            return;
        }

        // Keep Ctrl+Shift+Z for redo; plain Ctrl+Z is undo.
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            return;
        }

        switch (e.Key)
        {
            case Key.D0:
            case Key.NumPad0:
                e.Handled = true;
                ApplyUiZoom(UiZoomLevels.Default);
                return;
            case Key.OemPlus:
            case Key.Add:
                e.Handled = true;
                ApplyUiZoom(UiZoomLevels.StepUp(_uiZoom));
                return;
            case Key.OemMinus:
            case Key.Subtract:
                e.Handled = true;
                ApplyUiZoom(UiZoomLevels.StepDown(_uiZoom));
                return;
            default:
                return;
        }
    }

    private void OnUiZoomPointerWheel(object? sender, PointerWheelEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl)
        {
            return;
        }

        e.Handled = true;
        if (e.Delta.Y > 0 || e.Delta.X > 0)
        {
            ApplyUiZoom(UiZoomLevels.StepUp(_uiZoom));
            return;
        }

        if (e.Delta.Y < 0 || e.Delta.X < 0)
        {
            ApplyUiZoom(UiZoomLevels.StepDown(_uiZoom));
        }
    }

    private void ApplyUiZoom(double zoom, bool persist = true)
    {
        var normalized = UiZoomLevels.Normalize(zoom);
        UiZoomLevels.SetActive(normalized);
        if (Math.Abs(_uiZoom - normalized) < 0.001
            && Math.Abs(_uiZoomTransform.ScaleX - normalized) < 0.001)
        {
            SyncZoomControlsFromZoom();
            return;
        }

        _uiZoom = normalized;
        _uiZoomTransform.ScaleX = normalized;
        _uiZoomTransform.ScaleY = normalized;
        SyncZoomControlsFromZoom();

        if (!persist)
        {
            return;
        }

        _uiZoomSaveCts?.Cancel();
        _uiZoomSaveCts = new CancellationTokenSource();
        var token = _uiZoomSaveCts.Token;
        _ = PersistUiZoomAsync(normalized, token);
    }

    private void RefreshWindowTitle()
    {
        // Prefer an open board over shell visibility alone — ShowDashboard used to
        // refresh before marking the dashboard visible, which left Linux/Windows on "Dodalu".
        var onBoard = !string.IsNullOrWhiteSpace(_currentProjectRoot)
            && _dashboardShell.IsVisible;
        Title = onBoard
            ? ProjectDashboardController.CreatePresentation(_projectDisplayName).WindowTitle
            : "Dodalu";
    }

    private async Task PersistUiZoomAsync(double zoom, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(250, cancellationToken);
            await _appOptions.SetUiZoomAsync(zoom);
        }
        catch (OperationCanceledException)
        {
            // Newer zoom gesture superseded this save.
        }
    }

    private bool IsMarkdownEditorFocused()
    {
        var focused = FocusManager?.GetFocusedElement();
        for (var current = focused as Visual; current is not null; current = current.GetVisualParent())
        {
            if (current is TextEditor)
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateUndoRedoButtons()
    {
        var canUndo = _boardUndo.CanUndo();
        var canRedo = _boardUndo.CanRedo();
        _undoButton.IsEnabled = canUndo;
        _redoButton.IsEnabled = canRedo;
        ToolTip.SetTip(_undoButton, canUndo ? "Undo (Ctrl+Z)" : "Nothing to undo");
        ToolTip.SetTip(_redoButton, canRedo ? "Redo (Ctrl+Shift+Z)" : "Nothing to redo");
    }

    private async Task UndoBoardAsync()
    {
        try
        {
            await UndoBoardCoreAsync();
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not undo", ex);
        }
    }

    private async Task UndoBoardCoreAsync()
    {
        if (!_boardUndo.TryPeek(out var peek))
        {
            return;
        }

        if (peek.Origin == BoardUndoOrigin.External
            && !await ConfirmExternalBoardHistoryAsync())
        {
            return;
        }

        var current = await CaptureUndoSurfacesAsync(peek, redo: false);
        if (!_boardUndo.TryUndo(current, out var restored, out var filesToRestore))
        {
            return;
        }

        await ApplyUndoSurfacesAsync(restored, filesToRestore);
    }

    private async Task RedoBoardAsync()
    {
        try
        {
            await RedoBoardCoreAsync();
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not redo", ex);
        }
    }

    private async Task RedoBoardCoreAsync()
    {
        if (!_boardUndo.TryPeekRedo(out var peek))
        {
            return;
        }

        var current = await CaptureUndoSurfacesAsync(peek, redo: true);
        if (!_boardUndo.TryRedo(current, out var restored, out var filesToRestore))
        {
            return;
        }

        await ApplyUndoSurfacesAsync(restored, filesToRestore);
    }

    private async Task<bool> ConfirmExternalBoardHistoryAsync()
    {
        return await ConfirmDialog.ShowAsync(
            this,
            "Undo external change?",
            "Undo will revert changes made outside this window (MCP, another Dodalu window, or another machine).",
            "Undo",
            "Cancel");
    }

    private async Task<UndoSurfaces> CaptureUndoSurfacesAsync(UndoPeek peek, bool redo)
    {
        var surfaces = new UndoSurfaces { ProjectRoot = peek.ProjectRoot };
        var projectRoot = peek.ProjectRoot;
        if (!string.IsNullOrWhiteSpace(projectRoot) && (peek.HasContent || peek.HasLook))
        {
            var state = await ResolveCurrentBoardStateAsync(projectRoot);
            if (peek.HasContent)
            {
                surfaces = new UndoSurfaces
                {
                    ProjectRoot = projectRoot,
                    ContentJson = _boardUndo.SerializeContent(state),
                    LookJson = peek.HasLook ? _boardUndo.SerializeLook(state) : null,
                    WorkJson = surfaces.WorkJson,
                    ShellJson = surfaces.ShellJson,
                    AppChromeJson = surfaces.AppChromeJson
                };
            }
            else if (peek.HasLook)
            {
                surfaces = new UndoSurfaces
                {
                    ProjectRoot = projectRoot,
                    LookJson = _boardUndo.SerializeLook(state)
                };
            }
        }

        if (peek.HasWork && !string.IsNullOrWhiteSpace(projectRoot))
        {
            var work = string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase)
                && _dashboardContentHost.Content is DashboardView dashboard
                ? dashboard.WorkFile
                : await _workStore.LoadAsync(projectRoot);
            surfaces = CopySurfaces(surfaces, workJson: JsonSerializer.SerializeToUtf8Bytes(
                work,
                DodaluJsonOptions.Create(indented: false)));
        }

        if (peek.HasShell && !string.IsNullOrWhiteSpace(projectRoot))
        {
            var shellBytes = _knownShellJson;
            if (shellBytes is null || shellBytes.Length == 0
                || !string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                var session = await _projects.LoadShellSessionAsync(projectRoot);
                shellBytes = JsonSerializer.SerializeToUtf8Bytes(session, DodaluJsonOptions.Create(indented: false));
            }

            surfaces = CopySurfaces(surfaces, shellJson: shellBytes);
        }

        if (peek.HasAppChrome && _boardUndo.TryGetTop(redo, out var top) && top.HasAppChrome)
        {
            var shape = _boardUndo.DeserializeAppChrome(top.AppChromeJson!);
            surfaces = CopySurfaces(surfaces, appChromeJson: _boardUndo.SerializeAppChrome(CaptureAppChrome(shape)));
        }

        return surfaces;
    }

    private static UndoSurfaces CopySurfaces(
        UndoSurfaces source,
        byte[]? workJson = null,
        byte[]? shellJson = null,
        byte[]? appChromeJson = null) =>
        new()
        {
            ProjectRoot = source.ProjectRoot,
            ContentJson = source.ContentJson,
            LookJson = source.LookJson,
            WorkJson = workJson ?? source.WorkJson,
            ShellJson = shellJson ?? source.ShellJson,
            AppChromeJson = appChromeJson ?? source.AppChromeJson
        };

    private AppChromeSnapshot CaptureAppChrome(AppChromeSnapshot shape)
    {
        var settings = _appOptions.Current;
        return new AppChromeSnapshot
        {
            UiZoom = shape.UiZoom is null ? null : settings.UiZoom,
            HasWindowPlacement = shape.HasWindowPlacement,
            MainWindowPlacement = shape.HasWindowPlacement
                ? this.SavePlacement() ?? settings.MainWindowPlacement
                : null,
            HelpPane = shape.HelpPane is null ? null : settings.HelpPane,
            BoardEditPane = shape.BoardEditPane is null ? null : settings.BoardEditPane
        };
    }

    private async Task ApplyUndoSurfacesAsync(
        UndoSurfaces restored,
        IReadOnlyList<BackingFileSnapshot> filesToRestore)
    {
        _boardUndo.SuppressRecording = true;
        try
        {
            var projectRoot = restored.ProjectRoot;
            if (!string.IsNullOrWhiteSpace(projectRoot))
            {
                _projectStateWatcher.SuppressReloadsFor(LocalStateWriteSuppress);
                if (filesToRestore.Count > 0)
                {
                    BackingFileSnapshots.RestoreAll(projectRoot, filesToRestore);
                }
            }

            if (!string.IsNullOrWhiteSpace(projectRoot) && (restored.HasContent || restored.HasLook))
            {
                var current = await ResolveCurrentBoardStateAsync(projectRoot);
                var state = ComposeRestoredState(restored, current);
                await _projects.SaveStateAsync(projectRoot, state);
                if (string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
                {
                    var theme = DodaluBoardComposition.Split(state).Look.ThemeMode;
                    if (!string.IsNullOrWhiteSpace(theme))
                    {
                        ApplyAppTheme(theme);
                    }

                    await RefreshDashboardStateAsync(projectRoot, state);
                    if (_boardEditFlyout is not null)
                    {
                        _boardEditFlyout.AdoptSavedAppearance(state.Appearance);
                    }
                }
            }

            if (restored.HasWork && !string.IsNullOrWhiteSpace(projectRoot))
            {
                var work = _boardUndo.DeserializeWork(restored.WorkJson!);
                await _workStore.SaveAsync(projectRoot, work);
                if (string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase)
                    && _dashboardContentHost.Content is DashboardView dashboard)
                {
                    dashboard.SetWorkFile(work);
                }
            }

            if (restored.HasShell && !string.IsNullOrWhiteSpace(projectRoot))
            {
                var session = _boardUndo.DeserializeShell(restored.ShellJson!);
                await _projects.SaveShellSessionAsync(projectRoot, session);
                RememberShell(session);
                if (string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase)
                    && _dashboardContentHost.Content is DashboardView dashboard)
                {
                    dashboard.SetCollapsedStages(session.CollapsedStageIds);
                    dashboard.ArchivedColumnCollapsed = session.ArchivedColumnCollapsed != false;
                    await RestoreCardDocumentLayoutAsync(projectRoot);
                    if (dashboard.BoardState is { } state)
                    {
                        await RestoreShellSessionAsync(projectRoot, state, dashboard, session);
                    }
                }
            }

            if (restored.HasAppChrome)
            {
                await ApplyAppChromeAsync(_boardUndo.DeserializeAppChrome(restored.AppChromeJson!));
            }
        }
        finally
        {
            _boardUndo.SuppressRecording = false;
            UpdateUndoRedoButtons();
        }
    }

    private DodaluState ComposeRestoredState(UndoSurfaces restored, DodaluState current)
    {
        var (content, look) = DodaluBoardComposition.Split(current);
        if (restored.HasContent)
        {
            var json = DodaluJsonOptions.Create(indented: false);
            content = JsonSerializer.Deserialize<DodaluContent>(restored.ContentJson, json) ?? content;
        }

        if (restored.HasLook)
        {
            var json = DodaluJsonOptions.Create(indented: false);
            look = JsonSerializer.Deserialize<DodaluLook>(restored.LookJson, json) ?? look;
        }

        return DodaluBoardComposition.Compose(content, look);
    }

    private async Task ApplyAppChromeAsync(AppChromeSnapshot chrome)
    {
        if (chrome.UiZoom is { } zoom)
        {
            ApplyUiZoom(zoom, persist: true);
        }

        if (chrome.HasWindowPlacement)
        {
            _restoringWindowPlacement = true;
            try
            {
                this.LoadPlacement(chrome.MainWindowPlacement, DefaultWindowWidth, DefaultWindowHeight);
            }
            finally
            {
                _restoringWindowPlacement = false;
            }

            _committedWindowPlacement = this.SavePlacement();
            await SaveMainWindowPlacementAsync();
        }

        if (chrome.HelpPane is not null)
        {
            await _appOptions.SaveHelpPaneAsync(chrome.HelpPane);
            _helpLayoutRestored = false;
            RestoreHelpLayout();
        }

        if (chrome.BoardEditPane is not null)
        {
            await _appOptions.SaveBoardEditPaneAsync(chrome.BoardEditPane);
        }
    }

    private async Task<DodaluState> ResolveCurrentBoardStateAsync(string projectRoot)
    {
        if (_dashboardContentHost.Content is DashboardView { BoardState: { } state }
            && string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            return state;
        }

        return await _projects.LoadStateAsync(projectRoot);
    }

    private void TryDeleteBackingDocument(string projectRoot, string? backingDoc)
    {
        var snapshot = BackingFileSnapshots.DeleteAndCapture(projectRoot, backingDoc);
        if (snapshot is not null)
        {
            _boardUndo.StageBackingFileForNextRecord(projectRoot, snapshot);
        }
    }

    /// <summary>Used by card edit when clearing a spec with Delete file.</summary>
    internal void TryDeleteBackingDocumentForUndo(string projectRoot, string? backingDoc) =>
        TryDeleteBackingDocument(projectRoot, backingDoc);

    /// <summary>
    /// After a local board write during live card edit (attachments, face pin), patch the
    /// card face in place. Outside live edit, refresh the board immediately.
    /// </summary>
    private async Task CaptureBoardStateAfterLocalWriteAsync(string projectRoot)
    {
        if (!string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var state = await _projects.LoadStateAsync(projectRoot);
        if (_liveCardEditActive)
        {
            ApplyLiveEditBoardPreview(state);
            return;
        }

        await RefreshDashboardStateAsync(projectRoot, state);
    }

    /// <summary>
    /// Keep deferred state for the dismiss refresh, and update the visible card/stage face
    /// without tearing down the live-edit popup launcher.
    /// </summary>
    private void ApplyLiveEditBoardPreview(DodaluState state)
    {
        _deferredBoardStateAfterLiveEdit = state;
        if (_dashboardContentHost.Content is DashboardView dashboard)
        {
            dashboard.ApplyLiveEditPreview(state, _liveEditCardId, _liveEditStageId);
        }
    }

    private async Task RefreshDashboardStateAsync(string projectRoot, DodaluState state)
    {
        DodaluWorkFile? workFile = null;
        if (state.Features.UsesEffort)
        {
            workFile = await _workStore.LoadAsync(projectRoot);
        }

        if (_dashboardContentHost.Content is DashboardView dashboard
            && string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            // Keep the same DashboardView so in-memory UI state (card selection, filters) survives.
            dashboard.SetBoard(projectRoot, state, workFile ?? DodaluWorkFile.CreateEmpty());
            dashboard.AddCardNoteAsync = (cardId, text) => AddCardNoteFromUiAsync(projectRoot, cardId, text);
            await RefreshNotesAsync(projectRoot, dashboard: dashboard);
            dashboard.IsBoardEditing = _isBoardEditing;
            UpdateProjectTitleDisplay(force: true);
            UpdateHeaderToolVisibility();
            UpdateUndoRedoButtons();
            RefreshStatusBoardStats(state);
            return;
        }

        await ShowDashboardAsync(projectRoot, state);
        UpdateUndoRedoButtons();
    }

    private async Task AddWorkFromBubbleAsync(string projectRoot, CardRecord card, Control? launcher)
    {
        if (!string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            var effort = await _mediator.Send(new GetCardEffortRequest(projectRoot, card.Id));
            var close = await AddWorkDialog.ShowAsync(
                this,
                launcher,
                effort.Snapshot.Remaining);
            if (close.Saved is null)
            {
                return;
            }

            await _mediator.Send(new AddWorkEntryRequest(
                projectRoot,
                card.Id,
                close.Saved.Date,
                close.Saved.Time,
                close.Saved.Spent,
                close.Saved.Remaining));
            await RefreshWorkFacesAsync(projectRoot);
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(this, "Could not add work", ex.Message, "OK");
        }
    }

    private async Task RefreshWorkFacesAsync(string projectRoot)
    {
        if (!string.Equals(_currentProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (_dashboardContentHost.Content is not DashboardView dashboard)
        {
            return;
        }

        var state = dashboard.BoardState ?? await _projects.LoadStateAsync(projectRoot);
        if (!state.Features.UsesEffort)
        {
            dashboard.SetWorkFile(DodaluWorkFile.CreateEmpty());
            return;
        }

        dashboard.SetWorkFile(await _workStore.LoadAsync(projectRoot));
    }

    private void ResetDashboard()
    {
        _dashboardContentHost.Content = null;
        CloseCardDocument();
    }

    private async Task OpenCardDocumentAsync(string projectRoot, CardRecord card)
    {
        await ApplyCardDocumentCommandResultAsync(
            await _cardDocumentPane.OpenCardCommandAsync(projectRoot, card));
    }

    private async Task NavigateCardDocumentAsync(string href)
    {
        await ApplyCardDocumentCommandResultAsync(
            string.IsNullOrWhiteSpace(_currentProjectRoot)
                ? CardDocumentCommandResult.NoChange()
                : await _cardDocumentPane.NavigateCommandAsync(_currentProjectRoot, href));
    }

    private async Task NavigateCardDocumentBackAsync()
    {
        await ApplyCardDocumentCommandResultAsync(await _cardDocumentPane.NavigateBackCommandAsync());
    }

    private async Task ApplyCardDocumentCommandResultAsync(CardDocumentCommandResult result)
    {
        switch (result.Outcome)
        {
            case CardDocumentCommandOutcome.Shown when result.Content is not null:
                await ShowCardDocumentAsync(result.Content);
                return;
            case CardDocumentCommandOutcome.Failed:
                await ConfirmDialog.ShowMessageAsync(this, result.FailureTitle ?? "Could not open card document", result.FailureMessage ?? "Dodalu could not open this document.", "OK");
                return;
            case CardDocumentCommandOutcome.NoChange:
                UpdateCardDocumentBackButton();
                return;
        }
    }

    private async Task ShowCardDocumentAsync(CardDocumentPaneContent content, bool persistShell = true)
    {
        _cardDocumentPanel.Title = content.WindowTitle;
        if (!_cardDocumentPanel.IsOpen)
        {
            CapturePaneFocusReturn(_cardDocumentPanel);
        }

        await _cardDocumentPanel.ShowAsync(content.View);
        KeyboardFocusNavigation.ScheduleFocusInto(content.View);
        _cardDocumentPanel.Title = content.DisplayTitle;
        if (_cardDocumentPanel.FloatingWindow is { } window)
        {
            window.Title = content.WindowTitle;
        }

        UpdateCardDocumentBackButton();
        await SaveCardDocumentLayoutAsync();
        if (persistShell)
        {
            await SaveShellSessionAsync();
        }
    }

    private void UpdateCardDocumentBackButton()
    {
        _cardDocumentBackButton.IsEnabled = _cardDocumentPane.CanNavigateBack;
        _cardDocumentBackButton.Opacity = _cardDocumentBackButton.IsEnabled ? 1 : 0.45;
    }

    private async Task OpenCurrentCardDocumentExternallyAsync()
    {
        var result = await _externalMarkdownEditor.OpenAsync(_cardDocumentPane.CurrentDocument);
        if (result.Outcome != ExternalMarkdownEditorCommandOutcome.Failed || result.Document is null)
        {
            return;
        }

        await ConfirmDialog.ShowMessageAsync(this, "Could not open card document", $"Dodalu could not open {result.Document.RelativePath}.{Environment.NewLine}{Environment.NewLine}{result.ErrorMessage}", "OK");
    }

    private double DefaultCardDocumentWidth()
    {
        var available = _workspacePaneContainer.Bounds.Width;
        if (double.IsFinite(available) && available >= 900)
        {
            return Math.Max(420, Math.Floor(available / 2));
        }

        return 640;
    }

    private void CloseCardDocument()
    {
        CloseCardDocument(closeFloatingWindow: true);
    }

    private void CloseCardDocument(bool closeFloatingWindow)
    {
        _cardDocumentPanel.Close(closeFloatingWindow);
        CompleteCardDocumentClose();
    }

    private void CompleteCardDocumentClose()
    {
        _cardDocumentPanel.PaneContent = null;
        _cardDocumentPane.Clear();
        UpdateCardDocumentBackButton();
        RestorePaneFocusReturn(_cardDocumentPanel);
        if (!_isShuttingDown)
        {
            _ = SaveCardDocumentLayoutAsync();
            _ = SaveShellSessionAsync();
        }
    }

    private async Task RestoreCardDocumentLayoutAsync(string projectRoot)
    {
        var session = await _projects.LoadShellSessionAsync(projectRoot);
        var layout = _cardDocumentPanel.CaptureLayout();
        _paneLayouts.RestoreCardDocument(session, layout, DefaultCardDocumentWidth());
        _applyingStoredPaneLayout = true;
        try
        {
            _cardDocumentPanel.RestoreLayout(layout);
        }
        finally
        {
            _applyingStoredPaneLayout = false;
        }
    }

    private async Task SaveCardDocumentLayoutAsync()
    {
        if (DateTimeOffset.UtcNow < _suspendAutomaticShellSaveUntil || _applyingStoredPaneLayout)
        {
            return;
        }

        var projectRoot = _currentProjectRoot;
        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            return;
        }

        var recordUndo = !_boardUndo.SuppressRecording;
        try
        {
            var layout = _cardDocumentPanel.CaptureLayout();
            await _shellSessionGate.WaitAsync();
            try
            {
                var session = await _projects.LoadShellSessionAsync(projectRoot);
                _paneLayouts.SaveCardDocument(session, layout);
                await _projects.SaveShellSessionAsync(
                    projectRoot,
                    session,
                    recordUndo ? "shell:card-pane" : null,
                    recordUndo);
                RememberShell(session);
            }
            finally
            {
                _shellSessionGate.Release();
            }
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not save card document layout", ex, new Dictionary<string, string?>
            {
                ["projectRoot"] = projectRoot
            });
        }
    }

    private async Task ToggleHelpAsync(string page)
    {
        EnsureHelpLayoutRestored();
        if (_helpPanel.IsOpen)
        {
            CloseHelp();
            return;
        }

        await OpenHelpAsync(page);
    }

    private async Task OpenHelpAsync(string? page = null)
    {
        EnsureHelpLayoutRestored();
        var content = _helpPane.OpenPage(page ?? CurrentHelpContextPage());
        await ShowHelpAsync(content);
    }

    private async Task NavigateHelpAsync(string href)
    {
        var content = _helpPane.Navigate(href);
        if (content is null)
        {
            return;
        }

        await ShowHelpAsync(content);
    }

    private async Task NavigateHelpBackAsync()
    {
        var content = _helpPane.NavigateBack();
        if (content is null)
        {
            UpdateHelpBackButton();
            return;
        }

        await ShowHelpAsync(content);
    }

    private async Task ShowHelpAsync(HelpPaneContent content)
    {
        _helpPanel.Title = content.Document.Title;
        if (!_helpPanel.IsOpen)
        {
            CapturePaneFocusReturn(_helpPanel);
        }

        await _helpPanel.ShowAsync(content.View);
        KeyboardFocusNavigation.ScheduleFocusInto(content.View);
        if (_helpPanel.FloatingWindow is { } window)
        {
            window.Title = content.Document.Title;
        }

        UpdateHelpBackButton();
        UpdateHelpToggleAppearance();
        await SaveHelpLayoutAsync();
    }

    private void UpdateHelpBackButton()
    {
        _helpBackButton.IsEnabled = _helpPane.CanNavigateBack;
        _helpBackButton.Opacity = _helpBackButton.IsEnabled ? 1 : 0.45;
    }

    private void UpdateHelpToggleAppearance()
    {
        var open = _helpPanel.IsOpen;
        if (_helpButton.IsChecked != open)
        {
            _helpButton.IsChecked = open;
        }

        ToolTip.SetTip(_helpButton, open ? "Close Help (F1)" : "Help for this board (F1)");
        if (_welcomeHost.Content is WelcomeView welcome)
        {
            welcome.SetHelpOpen(open);
        }
    }

    private void CloseHelp(bool closeFloatingWindow = true)
    {
        _helpPanel.Close(closeFloatingWindow);
        CompleteHelpClose();
    }

    private void CompleteHelpClose()
    {
        _helpPanel.PaneContent = null;
        _helpPane.Clear();
        UpdateHelpBackButton();
        UpdateHelpToggleAppearance();
        RestorePaneFocusReturn(_helpPanel);
        if (!_isShuttingDown)
        {
            _ = SaveHelpLayoutAsync();
        }
    }

    private void CapturePaneFocusReturn(MetalOculusPane pane)
    {
        if (_paneFocusReturn.ContainsKey(pane))
        {
            return;
        }

        _paneFocusReturn[pane] = FocusManager?.GetFocusedElement();
    }

    private void RestorePaneFocusReturn(MetalOculusPane pane)
    {
        if (!_paneFocusReturn.Remove(pane, out var element))
        {
            return;
        }

        if (element is InputElement input
            && input is Visual visual
            && visual.IsAttachedToVisualTree()
            && visual.IsEffectivelyVisible)
        {
            input.Focus();
        }
    }

    private void RestoreHelpLayout()
    {
        var layout = _helpPanel.CaptureLayout();
        _paneLayouts.RestoreHelp(_appOptions.Current.HelpPane, layout);
        _applyingStoredPaneLayout = true;
        try
        {
            _helpPanel.RestoreLayout(layout);
        }
        finally
        {
            _applyingStoredPaneLayout = false;
        }

        _helpLayoutRestored = true;
    }

    private void EnsureHelpLayoutRestored()
    {
        if (!_helpLayoutRestored)
        {
            RestoreHelpLayout();
        }
    }

    private async Task SaveHelpLayoutAsync()
    {
        // Pane chrome can notify layout changes during ConfigurePanes / restore before
        // app settings have loaded. Never write Help geometry until after restore.
        if (!_helpLayoutRestored || _applyingStoredPaneLayout)
        {
            return;
        }

        try
        {
            var layout = _helpPanel.CaptureLayout();
            var help = new HelpPaneLayout();
            _paneLayouts.SaveHelp(help, layout);
            await _appOptions.SaveHelpPaneAsync(help);
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not save Help pane layout", ex);
        }
    }

    private async Task RegisterCatalogAsync(string projectRoot)
    {
        try
        {
            var displayName = (await _projectOptions.GetAsync(projectRoot)).DisplayName;
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = new DirectoryInfo(projectRoot).Name;
            }

            await _projectCatalog.RegisterAsync(_instanceId, projectRoot, displayName);
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not register open project catalog entry", ex);
        }
    }

    private async Task HeartbeatCatalogAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentProjectRoot))
        {
            return;
        }

        try
        {
            await _projectCatalog.HeartbeatAsync(_instanceId);
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not heartbeat open project catalog entry", ex);
        }
    }

    private async Task UnregisterCatalogAsync()
    {
        try
        {
            await _projectCatalog.UnregisterAsync(_instanceId);
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not unregister open project catalog entry", ex);
        }
    }

    private async Task AttachMcpSetupPanelAsync(WelcomeView welcome)
    {
        if (_mcpSetupDismissedThisSession || LaunchArguments.LeaveMcp)
        {
            return;
        }

        var allowed = AllClientKinds();
        if (allowed.Count == 0)
        {
            return;
        }

        welcome.McpSetupDismissed += (_, _) => _mcpSetupDismissedThisSession = true;
        welcome.McpSetupInstallRequested += async (_, selected) =>
        {
            if (selected.Count == 0)
            {
                _mcpSetupDismissedThisSession = true;
                welcome.HideMcpSetup();
                return;
            }

            _mcpSetupDismissedThisSession = true;
            welcome.HideMcpSetup();

            if (!await SnapAgentAccessPrompt.EnsureSelectionReadyAsync(this, selected))
            {
                return;
            }

            try
            {
                await _mcpRegistration.InstallOrUpdateAsync(selected);
            }
            catch (Exception ex)
            {
                await ConfirmDialog.ShowMessageAsync(this, "Could not register Dodalu MCP", ex.Message, "OK");
            }
        };

        if (!McpRegistrationService.TryResolveMcpExecutablePath(out _, out var resolveError))
        {
            welcome.ShowMcpSetupNotice(
                "Dodalu MCP not published",
                resolveError
                + " You can keep using the kanban board without MCP, use RossWright.Dodalu.Mcp.Cli from a published build, or publish and relaunch to register agent clients.");
            return;
        }

        IReadOnlyList<McpClientStatus> statuses;
        try
        {
            // Path/version drift on an existing entry: silent repair (user already opted in).
            await _mcpRegistration.RepairStaleRegistrationsAsync(allowed);
            statuses = await _mcpRegistration.GetStatusAllAsync(allowed);
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not inspect MCP client registration", ex);
            return;
        }

        var insideSnap = SnapUserHome.IsInsideSnap();
        var listed = statuses
            .Where(status => SnapAgentAccess.IncludeInLaunchChecklist(
                status.IsDetected,
                hasRegistration: !string.IsNullOrWhiteSpace(status.ConfiguredCommand),
                status.Kind,
                SnapPlug.IsConnected,
                insideSnap))
            .ToList();
        if (listed.Count == 0)
        {
            return;
        }

        var options = listed
            .Select(status => new AgentClientOption(
                status.Kind,
                DisplayName(status.Kind),
                IsSelected: true))
            .ToList();

        welcome.ShowMcpSetup(
            "Set up Dodalu MCP",
            "Dodalu detected these AI clients on your machine and can register Dodalu MCP for them so agents can work with your boards.",
            options);
    }

    private async Task PromptInitialAgentClientsAsync(string projectRoot)
    {
        var options = BuildClientOptions(selected: []);
        if (options.Count == 0)
        {
            return;
        }

        var result = await AgentClientPickerDialog.ShowAsync(
            this,
            "Agent clients",
            "Choose which AI clients should get Dodalu MCP guidance for this project. Dodalu will also register MCP for the selected clients when possible.",
            options);

        if (result.Outcome != AgentClientPickerOutcome.Install || result.Selected.Count == 0)
        {
            return;
        }

        await ApplyAgentClientSelectionAsync(projectRoot, result.Selected);
    }

    private async Task MaybeRefreshProjectAgentSetupAsync(string projectRoot)
    {
        var project = await _projects.LoadProjectAsync(projectRoot);
        var allowed = AllClientKinds().ToHashSet();
        var enabled = McpClientKindNames.ParseMany(project.AgentClients.EnabledClients)
            .Where(allowed.Contains)
            .ToList();
        if (enabled.Count == 0)
        {
            return;
        }

        try
        {
            await _mcpRegistration.RepairStaleRegistrationsAsync(enabled);
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not repair stale MCP registrations", ex);
        }

        var guidanceCurrent = await _agentGuidance.IsGuidanceCurrentAsync(projectRoot, enabled);
        if (guidanceCurrent
            && project.AgentClients.GuidanceVersion >= AgentGuidanceService.CurrentGuidanceVersion)
        {
            return;
        }

        var confirmed = await ConfirmDialog.ShowAsync(
            this,
            "Refresh agent guidance?",
            "Enabled agent clients for this project have missing or outdated Dodalu MCP guidance. Refresh now?",
            "Refresh",
            "Not now");
        if (!confirmed)
        {
            return;
        }

        await ApplyAgentClientSelectionAsync(projectRoot, enabled);
    }

    private async Task ApplyAgentClientSelectionAsync(string projectRoot, IReadOnlyList<McpClientKind> selected)
    {
        try
        {
            await _agentGuidance.ApplyGuidanceAsync(projectRoot, selected);
            await _agentGuidance.SaveEnabledClientsAsync(_projects, projectRoot, selected);
            if (selected.Count > 0)
            {
                await _mcpRegistration.InstallOrUpdateAsync(selected);
            }
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(this, "Could not update agent clients", ex.Message, "OK");
        }
    }

    private List<AgentClientOption> BuildClientOptions(IEnumerable<McpClientKind> selected)
    {
        var selectedSet = selected.ToHashSet();
        return AllClientKinds()
            .Select(kind => new AgentClientOption(kind, ClientOptionLabel(kind), selectedSet.Contains(kind)))
            .ToList();
    }

    private static IReadOnlyList<McpClientKind> AllClientKinds()
    {
        return
        [
            McpClientKind.Codex,
            McpClientKind.Cursor,
            McpClientKind.Copilot,
            McpClientKind.Claude
        ];
    }

    private static string ClientOptionLabel(McpClientKind kind)
    {
        return kind switch
        {
            McpClientKind.Codex => "Codex (AGENTS.md + ~/.codex/config.toml)",
            McpClientKind.Cursor => "Grok Build (.cursor/rules/dodalu.mdc + ~/.cursor/mcp.json)",
            McpClientKind.Copilot => "Copilot / VS Code (.github/copilot-instructions.md + Code User mcp.json)",
            McpClientKind.Claude => "Claude Desktop (CLAUDE.md + claude_desktop_config.json)",
            _ => kind.ToString()
        };
    }

    private static string DisplayName(McpClientKind kind)
    {
        return kind switch
        {
            McpClientKind.Codex => "Codex",
            McpClientKind.Cursor => "Grok Build",
            McpClientKind.Copilot => "Copilot / VS Code",
            McpClientKind.Claude => "Claude Desktop",
            _ => kind.ToString()
        };
    }

    private static void ConfigureIconButton(Button button, string iconPath, string tooltip, double iconSize = 18)
    {
        button.Content = new PathIcon
        {
            Data = Geometry.Parse(iconPath),
            Width = iconSize,
            Height = iconSize
        };
        ToolTip.SetTip(button, tooltip);
    }

    private void ConfigureAgentsButton(Button button, string tooltip, double iconSize = 18)
    {
        // White silhouette PNG is used as an opacity mask so the fill follows the theme
        // (light icon on dark mode, dark icon on light mode).
        var bitmap = new Bitmap(AssetLoader.Open(new Uri("avares://Dodalu/Assets/agent.png")));
        _agentsIcon = new Border
        {
            Width = iconSize,
            Height = iconSize,
            Background = IconForegroundBrush(),
            OpacityMask = new ImageBrush(bitmap)
            {
                Stretch = Stretch.Uniform,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            }
        };
        button.Content = _agentsIcon;
        ToolTip.SetTip(button, tooltip);
    }

    private const string BackIconPath =
        "M20 11 L7.83 11 L13.42 5.41 L12 4 L4 12 L12 20 L13.42 18.59 L7.83 13 L20 13 Z";

    private const string TagIconPath =
        "M21.41 11.58 L12.41 2.58 C12.05 2.22 11.55 2 11 2 H4 C2.9 2 2 2.9 2 4 V11 C2 11.55 2.22 12.05 2.59 12.42 L11.58 21.41 C11.95 21.78 12.45 22 13 22 C13.55 22 14.05 21.78 14.41 21.41 L21.41 14.41 C21.78 14.05 22 13.55 22 13 C22 12.45 21.78 11.95 21.41 11.58 Z M5.5 7 C4.67 7 4 6.33 4 5.5 C4 4.67 4.67 4 5.5 4 C6.33 4 7 4.67 7 5.5 C7 6.33 6.33 7 5.5 7 Z";

    private const string GearIconPath =
        "M19.43 12.98 C19.47 12.66 19.5 12.34 19.5 12 C19.5 11.66 19.47 11.33 19.42 11.02 L21.54 9.37 L19.54 5.91 L17.04 6.92 C16.52 6.52 15.97 6.2 15.34 5.95 L14.96 3.29 L10.96 3.29 L10.58 5.95 C9.96 6.2 9.39 6.53 8.89 6.92 L6.38 5.91 L4.38 9.37 L6.5 11.02 C6.45 11.34 6.42 11.67 6.42 12 C6.42 12.33 6.45 12.66 6.5 12.98 L4.38 14.63 L6.38 18.09 L8.89 17.08 C9.4 17.48 9.96 17.8 10.58 18.05 L10.96 20.71 L14.96 20.71 L15.34 18.05 C15.96 17.8 16.53 17.47 17.04 17.08 L19.54 18.09 L21.54 14.63 Z M12.96 15.5 C11.03 15.5 9.46 13.93 9.46 12 C9.46 10.07 11.03 8.5 12.96 8.5 C14.89 8.5 16.46 10.07 16.46 12 C16.46 13.93 14.89 15.5 12.96 15.5 Z";

    private const string UndoIconPath =
        "M12.5 8 C9.85 8 7.45 9 5.6 10.8 L2 7 V16 H11 L7.38 12.38 C8.77 11.22 10.54 10.5 12.5 10.5 C16.04 10.5 19.05 12.89 20.1 16.2 L22.47 15.4 C21.08 11.33 17.15 8 12.5 8 Z";

    private const string RedoIconPath =
        "M18.4 10.8 C16.55 9 14.15 8 11.5 8 C6.85 8 2.92 11.33 1.53 15.4 L3.9 16.2 C4.95 12.89 7.96 10.5 11.5 10.5 C13.46 10.5 15.23 11.22 16.62 12.38 L13 16 H22 V7 L18.4 10.8 Z";

    private const string SearchIconPath =
        "M15.5 14 L14.71 14 L14.43 13.73 C15.41 12.59 16 11.11 16 9.5 C16 5.91 13.09 3 9.5 3 C5.91 3 3 5.91 3 9.5 C3 13.09 5.91 16 9.5 16 C11.11 16 12.59 15.41 13.73 14.43 L14 14.71 L14 15.5 L19 20.49 L20.49 19 L15.5 14 Z M9.5 14 C7.01 14 5 11.99 5 9.5 C5 7.01 7.01 5 9.5 5 C11.99 5 14 7.01 14 9.5 C14 11.99 11.99 14 9.5 14 Z";

    private const string SearchClearIconPath =
        "M19 6.41 L17.59 5 L12 10.59 L6.41 5 L5 6.41 L10.59 12 L5 17.59 L6.41 19 L12 13.41 L17.59 19 L19 17.59 L13.41 12 Z";

    private const string HelpIconPath =
        "M12 2 C6.48 2 2 6.48 2 12 C2 17.52 6.48 22 12 22 C17.52 22 22 17.52 22 12 C22 6.48 17.52 2 12 2 Z M13 19 L11 19 L11 17 L13 17 L13 19 Z M15.07 11.25 C14.66 11.86 14.08 12.31 13.5 12.66 L13.5 14 L11.5 14 L11.5 12.1 C12.28 11.7 13 11.14 13 10 C13 8.9 12.1 8 11 8 C9.9 8 9 8.9 9 10 L7 10 C7 7.79 8.79 6 11 6 C13.21 6 15 7.79 15 10 C15 10.47 14.87 10.91 14.66 11.29 L15.07 11.25 Z";

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private IBrush AppBackgroundBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#111418" : "#f5f7fa"));
    }

    private IBrush SurfaceBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#1c2128" : "#ffffff"));
    }

    private IBrush DividerBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#343d4a" : "#d8dee8"));
    }

    private IBrush MutedBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#a8b1bf" : "#667085"));
    }

    private IBrush IconForegroundBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#f7f9fc" : "#18202b"));
    }

    private IBrush AccentBrush()
    {
        return new SolidColorBrush(Color.Parse("#f0b429"));
    }
}

internal static class LayoutExtensions
{
    public static T DockTop<T>(this T control) where T : Control
    {
        DockPanel.SetDock(control, Avalonia.Controls.Dock.Top);
        return control;
    }

    public static T DockBottom<T>(this T control) where T : Control
    {
        DockPanel.SetDock(control, Avalonia.Controls.Dock.Bottom);
        return control;
    }

    public static T WithGridColumn<T>(this T control, int column) where T : Control
    {
        Grid.SetColumn(control, column);
        return control;
    }

    public static T WithGridRow<T>(this T control, int row) where T : Control
    {
        Grid.SetRow(control, row);
        return control;
    }

    public static T WithGridPosition<T>(this T control, int row, int column) where T : Control
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        return control;
    }
}
