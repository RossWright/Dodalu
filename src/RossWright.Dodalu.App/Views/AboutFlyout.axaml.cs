using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.App.Services.Shell;
using RossWright.Dodalu.App.Services.Updates;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public enum AboutFlyoutMode
{
    /// <summary>Theme, template library, updates — Boards gear side panel.</summary>
    AppSettings,

    /// <summary>Machine-level MCP client registration — Boards robot button.</summary>
    MachineAgents
}

public sealed partial class AboutFlyout : UserControl
{
    private const string ProductWebsiteUrl = "https://www.dodalu.com";

    private static readonly IBrush StatusGreen = new SolidColorBrush(Color.Parse("#3dd68c"));
    private static readonly IBrush StatusYellow = new SolidColorBrush(Color.Parse("#f5c518"));
    private static readonly IBrush StatusRed = new SolidColorBrush(Color.Parse("#f07178"));
    private static readonly IBrush TableDivider = new SolidColorBrush(Color.Parse("#566173"));

    private readonly AppOptionsService _appOptions;
    private readonly IAppUpdateService _updates;
    private readonly McpRegistrationService _mcpRegistration;
    private readonly Func<Task>? _checkUpdatesInteractive;
    private readonly Func<string, Task>? _themeChangedAsync;
    private readonly Border _rootBorder;
    private readonly Border _mcpClientsBorder;
    private readonly ComboBox _themeModeBox;
    private readonly StackPanel _mcpClientsPanel;
    private readonly StackPanel _customThemesHost;
    private readonly ScrollViewer _settingsScroll;
    private readonly TextBlock _versionText;
    private readonly StackPanel _updateCheckChrome;
    private readonly TextBlock _lastCheckText;
    private readonly TextBlock _updateStatusText;
    private readonly Button _websiteButton;
    private readonly Button _checkUpdatesButton;
    private readonly ComboBox _whenUpdateBox;
    private readonly TextBlock _whenUpdateHint;
    private readonly BoardTemplateStore _templates = new();
    private readonly Dictionary<McpClientKind, ClientRowControls> _clientRows = new();
    private bool _snapPromptOffered;
    private readonly bool _embedded;
    private bool _suppressThemePersist;
    private bool _suppressWhenUpdatePersist;
    private string _themeMode = ProjectThemeModes.System;
    private int _themeApplyGeneration;

    public AboutFlyout()
        : this(
            new AppOptionsService(new RecentFolderService(), new NullRecentProjectsShellList()),
            new VelopackUpdateService(
                new AppOptionsService(new RecentFolderService(), new NullRecentProjectsShellList())),
            new McpRegistrationService([]))
    {
    }

    public AboutFlyout(
        AppOptionsService appOptions,
        IAppUpdateService updates,
        McpRegistrationService mcpRegistration,
        Func<Task>? checkUpdatesInteractive = null,
        Func<string, Task>? themeChangedAsync = null,
        AboutFlyoutMode mode = AboutFlyoutMode.AppSettings,
        bool embedded = false)
    {
        _appOptions = appOptions;
        _updates = updates;
        _mcpRegistration = mcpRegistration;
        _checkUpdatesInteractive = checkUpdatesInteractive;
        _themeChangedAsync = themeChangedAsync;
        _embedded = embedded;

        InitializeComponent();
        _rootBorder = this.FindControl<Border>("RootBorder")!;
        _mcpClientsBorder = this.FindControl<Border>("McpClientsBorder")!;
        _themeModeBox = this.FindControl<ComboBox>("ThemeModeBox")!;
        _mcpClientsPanel = this.FindControl<StackPanel>("McpClientsPanel")!;
        _customThemesHost = this.FindControl<StackPanel>("CustomThemesHost")!;
        _settingsScroll = this.FindControl<ScrollViewer>("SettingsScroll")!;
        _versionText = this.FindControl<TextBlock>("VersionText")!;
        _updateCheckChrome = this.FindControl<StackPanel>("UpdateCheckChrome")!;
        _lastCheckText = this.FindControl<TextBlock>("LastCheckText")!;
        _updateStatusText = this.FindControl<TextBlock>("UpdateStatusText")!;
        _websiteButton = this.FindControl<Button>("WebsiteButton")!;
        _checkUpdatesButton = this.FindControl<Button>("CheckUpdatesButton")!;
        _whenUpdateBox = this.FindControl<ComboBox>("WhenUpdateBox")!;
        _whenUpdateHint = this.FindControl<TextBlock>("WhenUpdateHint")!;
        ApplyUpdateCheckChromeVisibility();

        var titleText = this.FindControl<TextBlock>("TitleText")!;
        var agentsRoot = this.FindControl<Border>("AgentsRoot")!;
        var machineAgents = mode == AboutFlyoutMode.MachineAgents;
        titleText.Text = machineAgents ? "Agents" : "Settings";
        titleText.IsVisible = !_embedded;
        _settingsScroll.IsVisible = !machineAgents;
        agentsRoot.IsVisible = machineAgents;
        if (!_embedded && machineAgents)
        {
            // Popup chrome for machine Agents (Boards robot).
            _rootBorder.Padding = new Thickness(20);
            _rootBorder.CornerRadius = new CornerRadius(10);
            _rootBorder.BorderThickness = new Thickness(1);
            MinWidth = 400;
            MaxWidth = 480;
            titleText.IsVisible = true;
            titleText.Margin = new Thickness(0, 0, 0, 4);
            agentsRoot.Padding = new Thickness(0);
        }

        _websiteButton.Click += (_, _) => OpenProductWebsite();
        _checkUpdatesButton.Click += async (_, _) => await CheckUpdatesAsync();
        _whenUpdateBox.SelectionChanged += async (_, _) => await WhenUpdatePreferenceChangedAsync();
        this.FindControl<Button>("TestMcpServerButton")!.Click += async (_, _) => await TestMcpAsync();
        this.FindControl<Button>("RefreshMcpStatusButton")!.Click += async (_, _) => await RefreshMcpStatusAsync();
        this.FindControl<Button>("SnapPlugsButton")!.Click += async (_, _) => await OfferSnapPlugsAsync(automatic: false);
        _themeModeBox.SelectionChanged += async (_, _) => await ThemeSelectionChangedAsync();

        ActualThemeVariantChanged += (_, _) =>
        {
            ApplyThemeBrushes();
            RefreshSystemThemeOptionLabel();
        };
        ApplyThemeBrushes();
        if (!machineAgents)
        {
            BuildThemeOptions();
            BuildWhenUpdateOptions();
            _ = RefreshAsync();
            _ = RefreshCustomThemesAsync();
        }

        if (machineAgents)
        {
            BuildClientTable();
            Loaded += async (_, _) => await OfferSnapPlugsAsync(automatic: true);
            _ = RefreshMcpStatusAsync();
        }
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void ApplyThemeBrushes()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        if (_embedded)
        {
            _rootBorder.Background = Brushes.Transparent;
            _rootBorder.BorderBrush = Brushes.Transparent;
        }
        else
        {
            _rootBorder.Background = new SolidColorBrush(Color.Parse(dark ? "#222832" : "#ffffff"));
            _rootBorder.BorderBrush = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#d8dee8"));
        }

        _mcpClientsBorder.BorderBrush = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#d8dee8"));
        _websiteButton.Foreground = new SolidColorBrush(Color.Parse(dark ? "#7eb6ff" : "#1a5fb4"));
    }

    private async Task RefreshCustomThemesAsync()
    {
        IReadOnlyList<BoardTemplateInfo> templates;
        try
        {
            templates = await _templates.ListAsync();
        }
        catch
        {
            templates = [];
        }

        _customThemesHost.Children.Clear();
        var custom = templates
            .Where(t => !t.IsBuiltIn)
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (custom.Count == 0)
        {
            _customThemesHost.Children.Add(new TextBlock
            {
                Text = "No custom themes saved.",
                Opacity = 0.75
            });
            return;
        }

        foreach (var item in custom)
        {
            _customThemesHost.Children.Add(CreateCustomThemeRow(item));
        }
    }

    private Control CreateCustomThemeRow(BoardTemplateInfo item)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        row.Children.Add(new TextBlock
        {
            Text = item.Name,
            FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });

        var remove = new Button
        {
            Content = "Remove",
            MinWidth = 72,
            Padding = new Thickness(10, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(remove, "Remove this theme from this computer");
        remove.Click += async (_, _) =>
        {
            var owner = TopLevel.GetTopLevel(this) as Window
                ?? this.FindAncestorOfType<Window>();
            if (owner is null)
            {
                return;
            }

            var confirmed = await ConfirmDialog.ShowAsync(
                owner,
                "Remove theme?",
                $"Remove “{item.Name}” from this computer? This cannot be undone.",
                "Remove",
                "Cancel",
                DialogPlacementMode.NearLauncher,
                remove);
            if (!confirmed)
            {
                return;
            }

            try
            {
                await _templates.DeleteAsync(item.Id);
                await RefreshCustomThemesAsync();
            }
            catch (Exception ex)
            {
                await ConfirmDialog.ShowMessageAsync(owner, "Could not remove theme", ex.Message, "OK");
            }
        };
        Grid.SetColumn(remove, 1);
        row.Children.Add(remove);

        var dark = ActualThemeVariant == ThemeVariant.Dark;
        return new Border
        {
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#d8dee8")),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8),
            Child = row
        };
    }

    private void BuildThemeOptions()
    {
        _suppressThemePersist = true;
        _themeModeBox.Items.Clear();
        foreach (var mode in ProjectThemeModes.All)
        {
            _themeModeBox.Items.Add(new ThemeOption(mode, ThemeModeLabel(mode)));
        }

        _themeMode = ProjectThemeModes.Normalize(_appOptions.Current.ThemeMode);
        SelectThemeMode(_themeMode);
        _suppressThemePersist = false;
    }

    private void RefreshSystemThemeOptionLabel()
    {
        var label = ProjectThemeModes.SystemDisplayName(IsOsDarkTheme());
        for (var i = 0; i < _themeModeBox.Items.Count; i++)
        {
            if (_themeModeBox.Items[i] is not ThemeOption option
                || !string.Equals(option.Value, ProjectThemeModes.System, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(option.Label, label, StringComparison.Ordinal))
            {
                return;
            }

            _suppressThemePersist = true;
            _themeModeBox.Items[i] = new ThemeOption(ProjectThemeModes.System, label);
            SelectThemeMode(_themeMode);
            _suppressThemePersist = false;
            return;
        }
    }

    private void SelectThemeMode(string? themeMode)
    {
        var normalized = ProjectThemeModes.Normalize(themeMode);
        _themeMode = normalized;
        for (var i = 0; i < _themeModeBox.Items.Count; i++)
        {
            if (_themeModeBox.Items[i] is ThemeOption option
                && string.Equals(option.Value, normalized, StringComparison.OrdinalIgnoreCase))
            {
                _themeModeBox.SelectedIndex = i;
                return;
            }
        }

        if (_themeModeBox.Items.Count > 0)
        {
            _themeModeBox.SelectedIndex = 0;
            _themeMode = ProjectThemeModes.System;
        }
    }

    private string ThemeModeLabel(string mode) =>
        ProjectThemeModes.Normalize(mode) == ProjectThemeModes.System
            ? ProjectThemeModes.SystemDisplayName(IsOsDarkTheme())
            : ProjectThemeModes.DisplayName(mode);

    private static bool IsOsDarkTheme()
    {
        try
        {
            return Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant
                == PlatformThemeVariant.Dark;
        }
        catch
        {
            return Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        }
    }

    private async Task ThemeSelectionChangedAsync()
    {
        if (_suppressThemePersist || _themeChangedAsync is null)
        {
            return;
        }

        if (_themeModeBox.SelectedItem is not ThemeOption option)
        {
            return;
        }

        var next = ProjectThemeModes.Normalize(option.Value);
        if (string.Equals(next, _themeMode, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var generation = ++_themeApplyGeneration;
        _themeMode = next;
        await _themeChangedAsync(next);
        if (generation != _themeApplyGeneration)
        {
            return;
        }

        // Keep the ComboBox on the chosen mode even if OS-resolved appearance is dark.
        _suppressThemePersist = true;
        SelectThemeMode(_themeMode);
        _suppressThemePersist = false;
    }

    private async Task RefreshAsync()
    {
        var generation = _themeApplyGeneration;
        await _appOptions.EnsureLoadedAsync();

        var version = _updates.CurrentVersion;
        _versionText.Text = $"Version {version} ({_updates.InstallKindLabel})";

        ApplyUpdateCheckChromeVisibility();
        if (_updates.UpdateChecksAllowed)
        {
            var lastCheck = _updates.LastCheckUtc ?? _appOptions.Current.LastUpdateCheckUtc;
            _lastCheckText.Text = lastCheck is null
                ? "Last update check: never"
                : $"Last update check: {lastCheck.Value.ToLocalTime():g}";

            var status = _updates.LastCheckStatus;
            var hasStatus = !string.IsNullOrWhiteSpace(status);
            _updateStatusText.IsVisible = hasStatus;
            _updateStatusText.Text = hasStatus ? status : "";

            _checkUpdatesButton.IsEnabled = true;
            SelectWhenUpdateMode(_appOptions.Current.WhenUpdateAvailable);
        }

        // Do not stomp a theme the user already picked while this refresh was in flight.
        if (generation == _themeApplyGeneration)
        {
            _suppressThemePersist = true;
            _themeMode = ProjectThemeModes.Normalize(_appOptions.Current.ThemeMode);
            SelectThemeMode(_themeMode);
            RefreshSystemThemeOptionLabel();
            _suppressThemePersist = false;
        }
    }

    private void BuildClientTable()
    {
        _mcpClientsPanel.Children.Clear();
        _clientRows.Clear();

        foreach (var adapter in _mcpRegistration.Adapters)
        {
            var statusDot = new Ellipse
            {
                Width = 10,
                Height = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Fill = StatusRed
            };
            var statusText = new TextBlock
            {
                Text = "Not Detected",
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.NoWrap
            };
            var statusCell = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { statusDot, statusText }
            };

            var actionHost = new ContentControl
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 84
            };

            var kind = adapter.Kind;
            var row = CreateClientDataRow(adapter.DisplayName, statusCell, actionHost);
            _clientRows[kind] = new ClientRowControls(statusDot, statusText, actionHost, kind);
            _mcpClientsPanel.Children.Add(row);
        }

        RestyleClientTableBorders();

        if (_clientRows.Count == 0)
        {
            _mcpClientsPanel.Children.Add(new TextBlock
            {
                Text = "No agent client adapters are registered in this build.",
                Margin = new Thickness(12),
                Opacity = 0.8
            });
        }
    }

    private static Border CreateClientDataRow(string name, Control statusCell, Control actionHost)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
            ColumnSpacing = 12,
            MinWidth = 0,
            Children =
            {
                new TextBlock
                {
                    Text = name,
                    Margin = new Thickness(12, 10, 0, 10),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.NoWrap,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                new Border
                {
                    Margin = new Thickness(0, 10),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = statusCell
                }.WithGridColumn(1),
                new Border
                {
                    Margin = new Thickness(0, 8, 12, 8),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = actionHost
                }.WithGridColumn(2)
            }
        };

        return new Border
        {
            BorderBrush = TableDivider,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = grid
        };
    }

    private void RestyleClientTableBorders()
    {
        var rows = _mcpClientsPanel.Children.OfType<Border>().ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            rows[i].BorderThickness = i == rows.Count - 1
                ? new Thickness(0)
                : new Thickness(0, 0, 0, 1);
        }
    }

    private async Task RefreshMcpStatusAsync()
    {
        IReadOnlyList<McpClientStatus> statuses;
        try
        {
            try
            {
                await _mcpRegistration.RepairStaleRegistrationsAsync();
            }
            catch
            {
                // Status refresh still useful if repair fails.
            }

            statuses = await _mcpRegistration.GetStatusAllAsync();
        }
        catch (Exception ex)
        {
            await ShowOwnedMessageAsync("Could not refresh MCP status", ex.Message);
            return;
        }

        foreach (var status in statuses)
        {
            if (!_clientRows.TryGetValue(status.Kind, out var row))
            {
                continue;
            }

            ApplyClientRow(row, ClassifyClientStatus(status));
        }

        UpdateSnapPlugsButton(SnapAgentAccessPrompt.CurrentPrompt());
    }

    private static ClientUiStatus ClassifyClientStatus(McpClientStatus status)
    {
        if (!status.IsDetected)
        {
            return ClientUiStatus.NotDetected;
        }

        if (status.IsInstalled && !status.IsStale)
        {
            return ClientUiStatus.Ready;
        }

        return ClientUiStatus.NotSetup;
    }

    private void ApplyClientRow(ClientRowControls row, ClientUiStatus uiStatus)
    {
        row.StatusDot.Fill = uiStatus switch
        {
            ClientUiStatus.Ready => StatusGreen,
            ClientUiStatus.NotSetup => StatusYellow,
            _ => StatusRed
        };
        row.StatusText.Text = uiStatus switch
        {
            ClientUiStatus.Ready => "Ready",
            ClientUiStatus.NotSetup => "Not Setup",
            _ => "Not Detected"
        };

        if (uiStatus == ClientUiStatus.Ready)
        {
            var remove = CreateActionButton("Remove");
            remove.Click += async (_, _) => await RemoveClientRegistrationAsync(row.Kind, remove);
            row.ActionHost.Content = remove;
            return;
        }

        if (uiStatus == ClientUiStatus.NotSetup)
        {
            var setup = CreateActionButton("Setup");
            setup.Click += async (_, _) => await SetupClientAsync(row.Kind, setup);
            row.ActionHost.Content = setup;
            return;
        }

        row.ActionHost.Content = null;
    }

    private static Button CreateActionButton(string label) =>
        new()
        {
            Content = label,
            MinWidth = 84,
            Padding = new Thickness(10, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };

    private async Task SetupClientAsync(McpClientKind kind, Button actionButton)
    {
        var adapter = _mcpRegistration.Adapters.FirstOrDefault(item => item.Kind == kind);
        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return;
        }

        var launcherBounds = DialogPlacementHelper.CaptureLauncherBounds(actionButton);
        if (adapter is null)
        {
            await ShowOwnedMessageAsync(
                "Could not set up AI client",
                $"No adapter is registered for {kind}.",
                launcherBounds);
            return;
        }

        if (!McpRegistrationService.TryResolveMcpExecutablePath(out var command, out var resolveError))
        {
            await ShowOwnedMessageAsync(
                "Could not set up AI client",
                resolveError ?? "RossWright.Dodalu.Mcp was not found beside the desktop app.",
                launcherBounds);
            return;
        }

        if (!await SnapAgentAccessPrompt.EnsureClientReadyAsync(owner, kind, launcherBounds))
        {
            return;
        }

        CloseHostingPopup();
        var confirmed = await AgentSetupConfirmDialog.ShowAsync(
            owner,
            $"Set up {adapter.DisplayName}?",
            $"Dodalu will register the MCP server in {adapter.DisplayName}.",
            [
                new AgentSetupConfirmSection(
                    Title: "User-level MCP registration",
                    Description: "Upsert the Dodalu MCP server entry. Other servers in the file are left alone.",
                    Files:
                    [
                        new AgentSetupConfirmFile(
                            Path: adapter.ConfigPath,
                            Code: adapter.BuildInstallSnippet(command!))
                    ])
            ],
            launcherScreenBounds: launcherBounds);
        if (!confirmed)
        {
            return;
        }

        try
        {
            await _mcpRegistration.InstallOrUpdateAsync([kind]);
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(
                owner,
                "Could not set up AI client",
                ex.Message,
                "OK",
                launcherScreenBounds: launcherBounds);
        }
    }

    private async Task RemoveClientRegistrationAsync(McpClientKind kind, Button actionButton)
    {
        var adapter = _mcpRegistration.Adapters.FirstOrDefault(item => item.Kind == kind);
        var owner = ResolveOwnerWindow();
        if (owner is null || adapter is null)
        {
            return;
        }

        var launcherBounds = DialogPlacementHelper.CaptureLauncherBounds(actionButton);
        var confirmed = await ConfirmDialog.ShowAsync(
            owner,
            $"Remove Dodalu MCP from {adapter.DisplayName}?",
            $"Dodalu will remove its MCP server entry from {adapter.DisplayName}. "
            + "Project guidance files are left alone.",
            "Remove",
            "Cancel",
            launcherScreenBounds: launcherBounds);
        if (!confirmed)
        {
            return;
        }

        try
        {
            await adapter.UninstallAsync();
            await RefreshMcpStatusAsync();
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(
                owner,
                "Could not remove MCP registration",
                ex.Message,
                "OK",
                launcherScreenBounds: launcherBounds);
        }
    }

    private async Task TestMcpAsync()
    {
        var probe = await McpRegistrationService.ProbeServerAsync();
        if (probe.IsOnline)
        {
            await ShowOwnedMessageAsync(
                "MCP test passed",
                $"Dodalu MCP responded to initialize and ping.\n\nVersion: {probe.Version ?? "Unknown"}\n{probe.ExecutablePath}");
            return;
        }

        await ShowOwnedMessageAsync("MCP test failed", probe.Detail);
    }

    private void UpdateSnapPlugsButton(SnapAgentPrompt? prompt)
    {
        var button = this.FindControl<Button>("SnapPlugsButton");
        if (button is not null)
        {
            button.IsVisible = prompt is not null;
        }
    }

    private async Task OfferSnapPlugsAsync(bool automatic)
    {
        SnapAgentPrompt? prompt;
        try
        {
            prompt = SnapAgentAccessPrompt.CurrentPrompt();
        }
        catch (Exception)
        {
            return;
        }

        UpdateSnapPlugsButton(prompt);
        if (prompt is null || (automatic && _snapPromptOffered))
        {
            return;
        }

        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return;
        }

        _snapPromptOffered = true;
        await SnapAgentAccessPrompt.ShowAsync(
            owner,
            prompt,
            DialogPlacementHelper.CaptureLauncherBounds(this));
    }

    private async Task ShowOwnedMessageAsync(
        string title,
        string message,
        PixelRect? launcherBounds = null)
    {
        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return;
        }

        launcherBounds ??= DialogPlacementHelper.CaptureLauncherBounds(this);
        CloseHostingPopup();
        await ConfirmDialog.ShowMessageAsync(
            owner,
            title,
            message,
            "OK",
            launcherScreenBounds: launcherBounds);
    }

    private Window? ResolveOwnerWindow()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is Window window)
        {
            return window;
        }

        for (var current = topLevel; current is not null;)
        {
            if (current is PopupRoot popupRoot)
            {
                if (popupRoot.ParentTopLevel is Window parentWindow)
                {
                    return parentWindow;
                }

                if (popupRoot.Parent is Popup { PlacementTarget: Control placementTarget })
                {
                    return TopLevel.GetTopLevel(placementTarget) as Window
                           ?? placementTarget.FindAncestorOfType<Window>();
                }

                current = popupRoot.ParentTopLevel;
                continue;
            }

            break;
        }

        return this.FindAncestorOfType<Window>()
               ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                   ?.MainWindow;
    }

    private void CloseHostingPopup()
    {
        if (TopLevel.GetTopLevel(this) is { Parent: Popup popup })
        {
            popup.Close();
            return;
        }

        this.FindAncestorOfType<Popup>()?.Close();
    }

    private async Task CheckUpdatesAsync()
    {
        _checkUpdatesButton.IsEnabled = false;
        try
        {
            if (_checkUpdatesInteractive is not null)
            {
                await _checkUpdatesInteractive();
            }
            else
            {
                var result = await _updates.CheckForUpdateAsync();
                _updateStatusText.Text = result.StatusMessage;
            }
        }
        finally
        {
            await RefreshAsync();
        }
    }

    private void BuildWhenUpdateOptions()
    {
        _suppressWhenUpdatePersist = true;
        var canApply = _updates.InAppSelfUpdateAvailable;
        _whenUpdateBox.Items.Clear();
        foreach (var mode in WhenUpdateAvailableModes.Visible(canApply))
        {
            _whenUpdateBox.Items.Add(new ComboBoxItem
            {
                Content = WhenUpdateAvailableModes.Label(mode, canApply),
                Tag = mode
            });
        }

        _whenUpdateHint.Text = _updates.CanSaveManualInstaller
            ? "This copy cannot install updates itself. You can still check, and save the new installer to a folder you choose. Dodalu will not run it."
            : "This copy cannot install updates itself. You can still check, and we'll point you to dodalu.com when a newer build is out.";
        _whenUpdateHint.IsVisible = !canApply;
        SelectWhenUpdateMode(_appOptions.Current.WhenUpdateAvailable);
        _suppressWhenUpdatePersist = false;
    }

    private void SelectWhenUpdateMode(string? stored)
    {
        var canApply = _updates.InAppSelfUpdateAvailable;
        var mode = WhenUpdateAvailableModes.Effective(
            stored,
            canApply,
            _appOptions.Current.AutoCheckUpdatesOnStart);
        _suppressWhenUpdatePersist = true;
        for (var i = 0; i < _whenUpdateBox.Items.Count; i++)
        {
            if (_whenUpdateBox.Items[i] is ComboBoxItem item
                && item.Tag is string value
                && string.Equals(value, mode, StringComparison.Ordinal))
            {
                _whenUpdateBox.SelectedIndex = i;
                _suppressWhenUpdatePersist = false;
                return;
            }
        }

        if (_whenUpdateBox.Items.Count > 0)
        {
            _whenUpdateBox.SelectedIndex = 1;
        }

        _suppressWhenUpdatePersist = false;
    }

    private async Task WhenUpdatePreferenceChangedAsync()
    {
        if (_suppressWhenUpdatePersist)
        {
            return;
        }

        if (_whenUpdateBox.SelectedItem is not ComboBoxItem { Tag: string mode }
            || !WhenUpdateAvailableModes.IsEnabled(mode, _updates.InAppSelfUpdateAvailable))
        {
            return;
        }

        await _appOptions.EnsureLoadedAsync();
        var settings = _appOptions.Current;
        settings.WhenUpdateAvailable = WhenUpdateAvailableModes.Normalize(mode);
        settings.AutoCheckUpdatesOnStart = !WhenUpdateAvailableModes.IsDontBother(mode);
        await _appOptions.SaveAsync(settings);
    }

    private void ApplyUpdateCheckChromeVisibility()
    {
        _updateCheckChrome.IsVisible = _updates.UpdateChecksAllowed;
    }

    private static void OpenProductWebsite()
    {
        try
        {
            Process.Start(new ProcessStartInfo(ProductWebsiteUrl) { UseShellExecute = true });
        }
        catch
        {
            // Best effort — website is optional.
        }
    }

    private enum ClientUiStatus
    {
        NotDetected,
        NotSetup,
        Ready
    }

    private sealed record ThemeOption(string Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ClientRowControls(
        Ellipse StatusDot,
        TextBlock StatusText,
        ContentControl ActionHost,
        McpClientKind Kind);
}
