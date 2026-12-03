using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using RossWright.Dodalu.App.Services;

namespace RossWright.Dodalu.App.Views;

public sealed partial class AgentsFlyout : UserControl
{
    private static readonly IBrush StatusGreen = new SolidColorBrush(Color.Parse("#3dd68c"));
    private static readonly IBrush StatusYellow = new SolidColorBrush(Color.Parse("#f5c518"));
    private static readonly IBrush StatusRed = new SolidColorBrush(Color.Parse("#f07178"));
    private static readonly IBrush TableDivider = new SolidColorBrush(Color.Parse("#566173"));

    private readonly string _projectRoot;
    private readonly DodaluProjectService _projects;
    private readonly McpRegistrationService _mcpRegistration;
    private readonly AgentGuidanceService _agentGuidance;
    private readonly Border _rootBorder;
    private readonly StackPanel _mcpClientsPanel;
    private readonly Dictionary<McpClientKind, ClientRowControls> _clientRows = new();
    private Action? _dismissHost;
    private bool _snapPromptOffered;

    public AgentsFlyout()
        : this(
            projectRoot: ".",
            projects: new DodaluProjectService(),
            mcpRegistration: new McpRegistrationService([]),
            agentGuidance: new AgentGuidanceService())
    {
    }

    public AgentsFlyout(
        string projectRoot,
        DodaluProjectService projects,
        McpRegistrationService mcpRegistration,
        AgentGuidanceService agentGuidance)
    {
        _projectRoot = projectRoot;
        _projects = projects;
        _mcpRegistration = mcpRegistration;
        _agentGuidance = agentGuidance;

        InitializeComponent();
        _rootBorder = this.FindControl<Border>("RootBorder")!;
        _mcpClientsPanel = this.FindControl<StackPanel>("McpClientsPanel")!;

        this.FindControl<Button>("TestMcpServerButton")!.Click += async (_, _) => await TestMcpAsync();
        this.FindControl<Button>("RefreshMcpStatusButton")!.Click += async (_, _) => await RefreshMcpStatusAsync();
        this.FindControl<Button>("SnapPlugsButton")!.Click += async (_, _) => await OfferSnapPlugsAsync(automatic: false);

        ActualThemeVariantChanged += (_, _) => ApplyThemeBrushes();
        ApplyThemeBrushes();
        BuildClientTable();
        Loaded += async (_, _) => await OfferSnapPlugsAsync(automatic: true);
        _ = RefreshMcpStatusAsync();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void ApplyThemeBrushes()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        _rootBorder.Background = new SolidColorBrush(Color.Parse(dark ? "#222832" : "#ffffff"));
        _rootBorder.BorderBrush = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#d8dee8"));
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
        // Auto-sized status/action; name takes remaining space and trims — no fixed
        // column widths that force a ~640px minimum and horizontal scrolling.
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
        HashSet<McpClientKind> enabled;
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
            var project = await _projects.LoadProjectAsync(_projectRoot);
            enabled = McpClientKindNames.ParseMany(project.AgentClients.EnabledClients).ToHashSet();
        }
        catch (Exception ex)
        {
            await ShowOwnedMessageAsync("Could not refresh agent status", ex.Message);
            return;
        }

        foreach (var status in statuses)
        {
            if (!_clientRows.TryGetValue(status.Kind, out var row))
            {
                continue;
            }

            var projectEnabled = enabled.Contains(status.Kind);
            var guidancePresent = projectEnabled
                && await _agentGuidance.IsClientGuidancePresentAsync(_projectRoot, status.Kind);
            ApplyClientRow(row, ClassifyClientStatus(status, projectEnabled, guidancePresent));
        }

        UpdateSnapPlugsButton(SnapAgentAccessPrompt.CurrentPrompt());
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
            remove.Click += async (_, _) => await RemoveClientFromProjectAsync(row.Kind, remove);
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

    private static Button CreateActionButton(string label)
    {
        return new Button
        {
            Content = label,
            MinWidth = 84,
            Padding = new Thickness(10, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
    }

    private static ClientUiStatus ClassifyClientStatus(
        McpClientStatus status,
        bool projectEnabled,
        bool guidancePresent)
    {
        if (!status.IsDetected)
        {
            return ClientUiStatus.NotDetected;
        }

        if (status.IsInstalled
            && !status.IsStale
            && projectEnabled
            && guidancePresent)
        {
            return ClientUiStatus.Ready;
        }

        return ClientUiStatus.NotSetup;
    }

    private async Task RemoveClientFromProjectAsync(McpClientKind kind, Button actionButton)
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
            $"Remove {adapter.DisplayName} from this project?",
            $"Dodalu will remove {adapter.DisplayName} guidance from this project. "
            + $"MCP registration in {adapter.DisplayName} is left alone.",
            "Remove",
            "Cancel",
            launcherScreenBounds: launcherBounds);
        if (!confirmed)
        {
            return;
        }

        try
        {
            var project = await _projects.LoadProjectAsync(_projectRoot);
            var enabled = McpClientKindNames.ParseMany(project.AgentClients.EnabledClients).ToList();
            var remaining = enabled.Where(item => item != kind).ToList();
            await _agentGuidance.RemoveClientGuidanceAsync(_projectRoot, kind, remaining);
            await _agentGuidance.SaveEnabledClientsAsync(_projects, _projectRoot, remaining);
            await RefreshMcpStatusAsync();
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(
                owner,
                "Could not remove agent client",
                ex.Message,
                "OK",
                launcherScreenBounds: launcherBounds);
        }
    }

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
                "Could not set up agent client",
                $"No adapter is registered for {kind}.",
                launcherBounds);
            return;
        }

        if (!McpRegistrationService.TryResolveMcpExecutablePath(out var command, out var resolveError))
        {
            await ShowOwnedMessageAsync(
                "Could not set up agent client",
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
            $"Dodalu will make these changes for {adapter.DisplayName}.",
            await BuildSetupConfirmationSectionsAsync(adapter, command!),
            launcherScreenBounds: launcherBounds);
        if (!confirmed)
        {
            return;
        }

        try
        {
            await _mcpRegistration.InstallOrUpdateAsync([kind]);

            var project = await _projects.LoadProjectAsync(_projectRoot);
            var enabled = McpClientKindNames.ParseMany(project.AgentClients.EnabledClients).ToList();
            if (!enabled.Contains(kind))
            {
                enabled.Add(kind);
            }

            await _agentGuidance.ApplyGuidanceAsync(_projectRoot, enabled);
            await _agentGuidance.SaveEnabledClientsAsync(_projects, _projectRoot, enabled);
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(
                owner,
                "Could not set up agent client",
                ex.Message,
                "OK",
                launcherScreenBounds: launcherBounds);
        }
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
        _dismissHost?.Invoke();

        if (TopLevel.GetTopLevel(this) is { Parent: Popup popup })
        {
            popup.Close();
            return;
        }

        this.FindAncestorOfType<Popup>()?.Close();
    }

    public void AttachDismiss(Action dismiss) => _dismissHost = dismiss;

    private async Task<IReadOnlyList<AgentSetupConfirmSection>> BuildSetupConfirmationSectionsAsync(
        IMcpClientAdapter adapter,
        string command)
    {
        var projectRoot = System.IO.Path.GetFullPath(_projectRoot);
        var agentsPath = System.IO.Path.Combine(projectRoot, "AGENTS.md");
        var project = await _projects.LoadProjectAsync(projectRoot);
        var agentPrefsPath = new ProjectShellSessionService().GetPath(projectRoot, project.ProjectId);
        var guidancePath = AgentGuidanceService.ResolveGuidancePath(projectRoot, adapter.Kind);

        var guidanceFiles = new List<AgentSetupConfirmFile>
        {
            new(
                Path: agentsPath,
                Code: _agentGuidance.BuildGuidanceFilePreview(McpClientKind.Codex),
                Note: "Upsert this marked block. Existing content outside the markers is kept.")
        };

        if (guidancePath is not null
            && !string.Equals(System.IO.Path.GetFileName(guidancePath), "AGENTS.md", StringComparison.OrdinalIgnoreCase))
        {
            guidanceFiles.Add(new AgentSetupConfirmFile(
                Path: guidancePath,
                Code: _agentGuidance.BuildGuidanceFilePreview(adapter.Kind),
                Note: "Create or update the client-specific guidance file."));
        }

        return
        [
            new AgentSetupConfirmSection(
                Title: "1. User-level MCP registration",
                Description: "Upsert the Dodalu MCP server entry. Other servers in the file are left alone.",
                Files:
                [
                    new AgentSetupConfirmFile(
                        Path: adapter.ConfigPath,
                        Code: adapter.BuildInstallSnippet(command))
                ]),
            new AgentSetupConfirmSection(
                Title: "2. Project agent guidance",
                Description: "Add Dodalu MCP guidance so agents know how to use the board tools in this repo.",
                Files: guidanceFiles),
            new AgentSetupConfirmSection(
                Title: "3. Local agent prefs",
                Description: $"Enable {adapter.DisplayName} in this board's machine-local agent-client list (AppData shell session).",
                Files: [new AgentSetupConfirmFile(Path: agentPrefsPath)])
        ];
    }

    private enum ClientUiStatus
    {
        NotDetected,
        NotSetup,
        Ready
    }

    private sealed record ClientRowControls(
        Ellipse StatusDot,
        TextBlock StatusText,
        ContentControl ActionHost,
        McpClientKind Kind);
}
