using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RossWright;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class WelcomeView : UserControl
{
    private const double TileSize = 360;
    private static readonly object ActionsTileTag = new();
    private static readonly Uri TileAssetUri = new("avares://Dodalu/Assets/bg_tile.png");
    private static readonly Uri HappyRobotUri = new("avares://Dodalu/Assets/happy_robot.png");

    private readonly Border _topChromeBar;
    private readonly TextBlock _welcomeTitleText;
    private readonly WrapPanel _boardsPanel;
    private readonly Button _sortButton;
    private readonly ToggleButton _helpButton;
    private bool _helpOpen;
    private readonly Button _agentsButton;
    private readonly ToggleButton _aboutButton;
    private bool _settingsOpen;
    private readonly Border _appSettingsDock;
    private readonly Border _appSettingsDockHeader;
    private readonly ContentControl _appSettingsHost;
    private readonly Image _robotImage;

    private const string GearIconPath =
        "M19.43 12.98 C19.47 12.66 19.5 12.34 19.5 12 C19.5 11.66 19.47 11.33 19.42 11.02 L21.54 9.37 L19.54 5.91 L17.04 6.92 C16.52 6.52 15.97 6.2 15.34 5.95 L14.96 3.29 L10.96 3.29 L10.58 5.95 C9.96 6.2 9.39 6.53 8.89 6.92 L6.38 5.91 L4.38 9.37 L6.5 11.02 C6.45 11.34 6.42 11.67 6.42 12 C6.42 12.33 6.45 12.66 6.5 12.98 L4.38 14.63 L6.38 18.09 L8.89 17.08 C9.4 17.48 9.96 17.8 10.58 18.05 L10.96 20.71 L14.96 20.71 L15.34 18.05 C15.96 17.8 16.53 17.47 17.04 17.08 L19.54 18.09 L21.54 14.63 Z M12.96 15.5 C11.03 15.5 9.46 13.93 9.46 12 C9.46 10.07 11.03 8.5 12.96 8.5 C14.89 8.5 16.46 10.07 16.46 12 C16.46 13.93 14.89 15.5 12.96 15.5 Z";
    private const string PlusIconPath =
        "M19 13 H13 V19 H11 V13 H5 V11 H11 V5 H13 V11 H19 V13 Z";
    private readonly TiledWallpaperControl _tileBackground;
    private readonly Border _mcpSetupHost;
    private readonly TextBlock _mcpTitleText;
    private readonly TextBlock _mcpMessageText;
    private readonly StackPanel _mcpClientsPanel;
    private readonly Button _mcpInstallButton;
    private readonly Button _mcpCloseButton;
    private readonly Canvas _dragGhostLayer;
    private readonly Border _dragGhostHost;
    private readonly Image _dragGhostImage;
    private readonly Border _boardDropIndicator;
    private readonly Dictionary<McpClientKind, CheckBox> _mcpBoxes = new();
    private IReadOnlyList<BoardTileModel> _boards = [];
    private bool _mcpInstallOnly;
    private BoardSortBy _sortBy = BoardSortBy.AsArranged;
    private bool _sortDescending = true;
    private bool _allowReorder = true;
    private string? _dragPath;
    private Border? _dragTile;
    private Point _dragStart;
    private bool _dragPastThreshold;
    private KeyModifiers _dragModifiers;
    private int? _dropInsertIndex;
    private string? _keyboardFocusBoardPath;

    public WelcomeView()
    {
        InitializeComponent();

        _topChromeBar = this.FindControl<Border>("TopChromeBar")!;
        _welcomeTitleText = this.FindControl<TextBlock>("WelcomeTitleText")!;
        _boardsPanel = this.FindControl<WrapPanel>("BoardsPanel")!;
        _sortButton = this.FindControl<Button>("SortButton")!;
        _helpButton = this.FindControl<ToggleButton>("HelpButton")!;
        _agentsButton = this.FindControl<Button>("AgentsButton")!;
        _aboutButton = this.FindControl<ToggleButton>("AboutButton")!;
        _appSettingsDock = this.FindControl<Border>("AppSettingsDock")!;
        _appSettingsDockHeader = this.FindControl<Border>("AppSettingsDockHeader")!;
        _appSettingsHost = this.FindControl<ContentControl>("AppSettingsHost")!;
        _robotImage = this.FindControl<Image>("RobotImage")!;
        _tileBackground = this.FindControl<TiledWallpaperControl>("TileBackground")!;
        _mcpSetupHost = this.FindControl<Border>("McpSetupHost")!;
        _mcpTitleText = this.FindControl<TextBlock>("McpTitleText")!;
        _mcpMessageText = this.FindControl<TextBlock>("McpMessageText")!;
        _mcpClientsPanel = this.FindControl<StackPanel>("McpClientsPanel")!;
        _mcpInstallButton = this.FindControl<Button>("McpInstallButton")!;
        _mcpCloseButton = this.FindControl<Button>("McpCloseButton")!;
        _dragGhostLayer = this.FindControl<Canvas>("DragGhostLayer")!;
        _dragGhostHost = this.FindControl<Border>("DragGhostHost")!;
        _dragGhostImage = this.FindControl<Image>("DragGhostImage")!;
        _boardDropIndicator = this.FindControl<Border>("BoardDropIndicator")!;

        _sortButton.Click += (_, _) => OpenSortPopup();
        _helpButton.Click += (_, _) => HelpRequested?.Invoke(this, EventArgs.Empty);
        _agentsButton.Click += (_, _) => AgentsRequested?.Invoke(this, _agentsButton);
        _aboutButton.Click += (_, _) => AboutRequested?.Invoke(this, _aboutButton);

        // View-level handlers so ScrollViewer cannot steal the gesture mid-drag.
        AddHandler(PointerMovedEvent, OnBoardTilePointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnBoardTilePointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, OnBoardTilePointerCaptureLost, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnKeyboardNavigate, RoutingStrategies.Tunnel);

        ConfigureAgentsToolbarButton();
        ConfigureCloseButton();
        LoadTileBackground();
        LoadRobot();
        ActualThemeVariantChanged += (_, _) =>
        {
            ApplyTheme();
            ApplyAgentsToolbarButtonTheme();
            RenderBoards();
        };

        ApplyTheme();
    }

    public event EventHandler<Control>? NewBoardRequested;

    public event EventHandler<string>? OpenBoardRequested;

    public event EventHandler<string>? RemoveBoardRequested;

    public event EventHandler<string>? LaunchBoardRequested;

    public event EventHandler<Control>? AboutRequested;

    public event EventHandler<Control>? AgentsRequested;

    public event EventHandler? HelpRequested;

    public void SetHelpOpen(bool open)
    {
        _helpOpen = open;
        if (_helpButton.IsChecked != open)
        {
            _helpButton.IsChecked = open;
        }

        ApplyAboutButtonChrome();
    }

    public void SetSettingsOpen(bool open)
    {
        _settingsOpen = open;
        if (_aboutButton.IsChecked != open)
        {
            _aboutButton.IsChecked = open;
        }

        ApplyAboutButtonChrome();
    }

    public bool IsSettingsOpen => _appSettingsDock.IsVisible;

    public void ShowSettingsContent(Control content)
    {
        _appSettingsHost.Content = content;
        _appSettingsDock.IsVisible = true;
        SetSettingsOpen(true);
    }

    public void HideSettingsContent()
    {
        _appSettingsHost.Content = null;
        _appSettingsDock.IsVisible = false;
        SetSettingsOpen(false);
    }

    public event EventHandler? McpSetupDismissed;

    public event EventHandler<IReadOnlyList<McpClientKind>>? McpSetupInstallRequested;

    public event EventHandler<BoardSortPrefsChangedEventArgs>? BoardSortPrefsChanged;

    public event EventHandler<IReadOnlyList<string>>? BoardsReordered;

    public void SetBoards(IEnumerable<BoardTileModel> boards)
    {
        _boards = boards.ToList();
        RenderBoards();
    }

    public void SetBoardSortPrefs(bool autoSort, BoardSortBy sortBy, bool descending)
    {
        _sortBy = BoardSortModes.FromSettings(autoSort, BoardSortModes.ToStorage(sortBy));
        _sortDescending = descending;
        // Drag is always allowed: a drop while auto-sorted pins the result as As Arranged.
        _allowReorder = true;
        ApplySortButtonChrome();
    }

    public void ShowMcpSetup(
        string title,
        string message,
        IReadOnlyList<AgentClientOption> options)
    {
        _mcpInstallOnly = false;
        _mcpTitleText.Text = title;
        SetMcpMessageWithAgentsHint(message);
        _mcpClientsPanel.Children.Clear();
        _mcpBoxes.Clear();
        _mcpClientsPanel.IsVisible = true;
        _mcpInstallButton.Content = "Install";
        _mcpInstallButton.IsVisible = true;

        foreach (var option in options)
        {
            var box = new CheckBox
            {
                Content = option.Label,
                IsChecked = option.IsSelected,
                IsEnabled = option.IsEnabled
            };
            _mcpBoxes[option.Kind] = box;
            _mcpClientsPanel.Children.Add(box);
        }

        _mcpSetupHost.IsVisible = true;
    }

    public void ShowMcpSetupNotice(string title, string message)
    {
        _mcpInstallOnly = true;
        _mcpTitleText.Text = title;
        _mcpMessageText.Text = message;
        _mcpMessageText.Inlines?.Clear();
        _mcpClientsPanel.Children.Clear();
        _mcpBoxes.Clear();
        _mcpClientsPanel.IsVisible = false;
        _mcpInstallButton.Content = "OK";
        _mcpInstallButton.IsVisible = true;
        _mcpSetupHost.IsVisible = true;
    }

    public void HideMcpSetup()
    {
        _mcpSetupHost.IsVisible = false;
        _mcpClientsPanel.Children.Clear();
        _mcpBoxes.Clear();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void LoadTileBackground()
    {
        try
        {
            _tileBackground.SetBitmap(new Bitmap(AssetLoader.Open(TileAssetUri)));
        }
        catch
        {
            _tileBackground.SetBitmap(null);
        }
    }

    private void LoadRobot()
    {
        try
        {
            _robotImage.Source = new Bitmap(AssetLoader.Open(HappyRobotUri));
        }
        catch
        {
            _robotImage.IsVisible = false;
        }
    }

    private void ConfigureCloseButton()
    {
        _mcpCloseButton.Content = new PathIcon
        {
            Data = Geometry.Parse(
                "M19 6.41 L17.59 5 L12 10.59 L6.41 5 L5 6.41 L10.59 12 L5 17.59 L6.41 19 L12 13.41 L17.59 19 L19 17.59 L13.41 12 Z"),
            Width = 12,
            Height = 12
        };
        ToolTip.SetTip(_mcpCloseButton, "Dismiss until next launch");
        _mcpCloseButton.Click += (_, _) =>
        {
            HideMcpSetup();
            McpSetupDismissed?.Invoke(this, EventArgs.Empty);
        };
        _mcpInstallButton.Click += (_, _) =>
        {
            if (_mcpInstallOnly)
            {
                HideMcpSetup();
                McpSetupDismissed?.Invoke(this, EventArgs.Empty);
                return;
            }

            McpSetupInstallRequested?.Invoke(this, GetSelectedMcpClients());
        };
    }

    private void ApplyTheme()
    {
        _topChromeBar.Background = SurfaceBrush();
        _topChromeBar.BorderBrush = DividerBrush();
        _welcomeTitleText.Foreground = PrimaryBrush();
        _mcpTitleText.Foreground = PrimaryBrush();
        _mcpMessageText.Foreground = MutedBrush();

        _mcpSetupHost.Background = SurfaceBrush();
        _mcpSetupHost.BorderBrush = DodaluBrand.AccentYellowBrush;
        _mcpSetupHost.BorderThickness = new Thickness(1);
        if (_mcpCloseButton.Content is PathIcon icon)
        {
            icon.Foreground = PrimaryBrush();
        }

        ApplyActionButtonChrome(_mcpInstallButton);
        ApplyActionButtonChrome(_mcpCloseButton, compact: true);
        ApplySortButtonChrome();
        ApplyAboutButtonChrome();
        _appSettingsDock.Background = SurfaceBrush();
        _appSettingsDock.BorderBrush = DividerBrush();
        _appSettingsDockHeader.Background = SurfaceBrush();
        _appSettingsDockHeader.BorderBrush = DividerBrush();
    }

    private void ApplySortButtonChrome()
    {
        var dark = IsDark;
        _sortButton.Content = new TextBlock
        {
            Text = "⇅",
            FontSize = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = PrimaryBrush()
        };
        ToolTip.SetTip(
            _sortButton,
            _sortBy == BoardSortBy.AsArranged
                ? "Sort: As Arranged (drag tiles to reorder)"
                : $"Sort: {BoardSortModes.DisplayName(_sortBy)} ({(_sortDescending ? "↓" : "↑")})");
        _sortButton.Background = new SolidColorBrush(Color.Parse(dark ? "#2a3340" : "#ffffff"));
        _sortButton.BorderBrush = DividerBrush();
        _sortButton.BorderThickness = new Thickness(1);
        _sortButton.CornerRadius = new CornerRadius(20);
    }

    private void ApplyActionButtonChrome(Button button, bool compact = false)
    {
        button.Background = SurfaceBrush();
        button.Foreground = PrimaryBrush();
        button.BorderBrush = DividerBrush();
        button.BorderThickness = new Thickness(1);
        button.CornerRadius = new CornerRadius(compact ? 8 : 10);
    }

    private void ApplyAboutButtonChrome()
    {
        var dark = IsDark;
        ApplyRoundChromeButton(
            _helpButton,
            HelpIconPath,
            "Help for Boards (F1)",
            dark,
            active: _helpOpen);
        ApplyRoundChromeButton(
            _aboutButton,
            GearIconPath,
            _settingsOpen ? "Close settings" : "Settings",
            dark,
            active: _settingsOpen);
        // Agents keeps the agent.png opacity-mask content; only restyle chrome.
        _agentsButton.Background = new SolidColorBrush(Color.Parse(dark ? "#2a3340" : "#ffffff"));
        _agentsButton.BorderBrush = DividerBrush();
        _agentsButton.BorderThickness = new Thickness(1);
        _agentsButton.CornerRadius = new CornerRadius(20);
        ApplyAgentsToolbarButtonTheme();
    }

    private void ApplyRoundChromeButton(
        Button button,
        string iconPath,
        string tooltip,
        bool dark,
        bool active = false)
    {
        button.Content = new PathIcon
        {
            Data = Geometry.Parse(iconPath),
            Width = 18,
            Height = 18,
            Foreground = active
                ? new SolidColorBrush(Color.Parse("#18202b"))
                : PrimaryBrush()
        };
        button.Background = active
            ? DodaluBrand.AccentYellowBrush
            : new SolidColorBrush(Color.Parse(dark ? "#2a3340" : "#ffffff"));
        button.BorderBrush = active ? DodaluBrand.AccentYellowBrush : DividerBrush();
        button.BorderThickness = new Thickness(1);
        button.CornerRadius = new CornerRadius(20);
        ToolTip.SetTip(button, tooltip);
    }

    private const string HelpIconPath =
        "M12 2 C6.48 2 2 6.48 2 12 C2 17.52 6.48 22 12 22 C17.52 22 22 17.52 22 12 C22 6.48 17.52 2 12 2 Z M13 19 L11 19 L11 17 L13 17 L13 19 Z M15.07 11.25 C14.66 11.86 14.08 12.31 13.5 12.66 L13.5 14 L11.5 14 L11.5 12.1 C12.28 11.7 13 11.14 13 10 C13 8.9 12.1 8 11 8 C9.9 8 9 8.9 9 10 L7 10 C7 7.79 8.79 6 11 6 C13.21 6 15 7.79 15 10 C15 10.47 14.87 10.91 14.66 11.29 L15.07 11.25 Z";

    private void SetMcpMessageWithAgentsHint(string message)
    {
        var body = message.Trim();
        var inlines = _mcpMessageText.Inlines!;
        inlines.Clear();
        inlines.Add(new Run($"{body} You can change this later by clicking "));
        inlines.Add(new InlineUIContainer
        {
            Child = CreateAgentsIcon(16),
            BaselineAlignment = BaselineAlignment.Center
        });
        inlines.Add(new Run(" (Agents) in the toolbar."));
    }

    private Control CreateAgentsIcon(double size) =>
        AgentsIconFactory.Create(size, ActualThemeVariant);

    private Border? _agentsToolbarIcon;

    private void ConfigureAgentsToolbarButton()
    {
        var bitmap = new Bitmap(AssetLoader.Open(new Uri("avares://Dodalu/Assets/agent.png")));
        _agentsToolbarIcon = new Border
        {
            Width = 18,
            Height = 18,
            Background = IconForegroundBrush(),
            OpacityMask = new ImageBrush(bitmap)
            {
                Stretch = Stretch.Uniform,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            }
        };
        _agentsButton.Content = _agentsToolbarIcon;
        ToolTip.SetTip(_agentsButton, "Agents");
    }

    private void ApplyAgentsToolbarButtonTheme()
    {
        if (_agentsToolbarIcon is not null)
        {
            _agentsToolbarIcon.Background = IconForegroundBrush();
        }
    }

    private IBrush IconForegroundBrush()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        return new SolidColorBrush(Color.Parse(dark ? "#e8edf5" : "#1c2a2e"));
    }

    private List<McpClientKind> GetSelectedMcpClients()
    {
        return _mcpBoxes
            .Where(pair => pair.Value.IsChecked == true)
            .Select(pair => pair.Key)
            .ToList();
    }

    private void OnKeyboardNavigate(object? sender, KeyEventArgs e)
    {
        if (TryMoveFocusedTile(e))
        {
            return;
        }

        KeyboardFocusNavigation.TryHandleArrowKey(this, e);
    }

    private bool TryMoveFocusedTile(KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl || !KeyboardFocusNavigation.IsArrowKey(e.Key))
        {
            return false;
        }

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is not Border tile
            || tile.Tag is not string path
            || FindBoardTile(path) is null)
        {
            return false;
        }

        var delta = e.Key switch
        {
            Key.Left => -1,
            Key.Right => 1,
            Key.Up => -EstimateTileColumns(),
            Key.Down => EstimateTileColumns(),
            _ => 0
        };
        if (delta == 0)
        {
            return false;
        }

        e.Handled = true;
        MoveBoardInCatalog(path, delta);
        return true;
    }

    private int EstimateTileColumns()
    {
        var width = _boardsPanel.Bounds.Width;
        if (width <= 0)
        {
            width = Bounds.Width;
        }

        var cell = TileSize + 18;
        return Math.Max(1, (int)Math.Floor(width / cell));
    }

    private void MoveBoardInCatalog(string path, int delta)
    {
        var order = _boards.Select(board => board.Path).ToList();
        var from = order.FindIndex(item => string.Equals(item, path, StringComparison.OrdinalIgnoreCase));
        if (from < 0)
        {
            return;
        }

        var to = Math.Clamp(from + delta, 0, order.Count - 1);
        if (to == from)
        {
            return;
        }

        order.RemoveAt(from);
        order.Insert(to, path);
        _keyboardFocusBoardPath = path;
        CommitBoardOrder(order);
    }

    private void CommitBoardOrder(IReadOnlyList<string> order)
    {
        if (BoardSortModes.IsAutoSort(_sortBy))
        {
            _sortBy = BoardSortBy.AsArranged;
            BoardSortPrefsChanged?.Invoke(
                this,
                new BoardSortPrefsChangedEventArgs(
                    AutoSort: false,
                    SortBy: BoardSortBy.AsArranged,
                    Descending: _sortDescending,
                    LockArrangement: order));
            ApplySortButtonChrome();
            return;
        }

        BoardsReordered?.Invoke(this, order);
    }

    public void FocusDefaultTarget()
    {
        // Do not focus the first tile on arrival. That runs after layout (often
        // a few seconds) and can steal pointer capture from a click that is
        // trying to open a board.
        if (_keyboardFocusBoardPath is not { } path)
        {
            return;
        }

        Dispatcher.UIThread.Post(
            () =>
            {
                if (FindBoardTile(path) is not { } existing)
                {
                    return;
                }

                existing.Focus();
                existing.BringIntoView();
            },
            DispatcherPriority.Loaded);
    }

    private Border? FindBoardTile(string path) =>
        _boardsPanel.Children.OfType<Border>()
            .FirstOrDefault(tile =>
                tile.Tag is string tilePath
                && string.Equals(tilePath, path, StringComparison.OrdinalIgnoreCase));

    private void RenderBoards()
    {
        _boardsPanel.Children.Clear();
        foreach (var board in _boards)
        {
            _boardsPanel.Children.Add(CreateBoardTile(board));
        }

        _boardsPanel.Children.Add(CreateActionsTile());
        RestoreBoardTileFocus();
    }

    private void RestoreBoardTileFocus()
    {
        if (_keyboardFocusBoardPath is not { } path)
        {
            return;
        }

        Dispatcher.UIThread.Post(
            () => FindBoardTile(path)?.Focus(),
            DispatcherPriority.Input);
    }

    private Control CreateActionsTile()
    {
        var ink = MutedBrush();
        var fill = new SolidColorBrush(Color.FromArgb(80, 128, 128, 128));
        var outline = new Rectangle
        {
            Stroke = ink,
            StrokeThickness = 2,
            StrokeDashArray = [8, 6],
            RadiusX = 14,
            RadiusY = 14,
            Fill = Brushes.Transparent,
            IsHitTestVisible = false
        };

        var plus = new PathIcon
        {
            Data = Geometry.Parse(PlusIconPath),
            Width = 36,
            Height = 36,
            Foreground = ink,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        Control face = plus;
        if (_boards.Count == 0)
        {
            face = new StackPanel
            {
                Spacing = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Children =
                {
                    new TextBlock
                    {
                        Text = "No boards yet",
                        Foreground = MutedBrush(),
                        FontSize = 16,
                        FontWeight = FontWeight.SemiBold,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        IsHitTestVisible = false
                    },
                    plus
                }
            };
        }

        // Real Background so the whole tile hit-tests (Transparent buttons only
        // receive clicks on their content / + icon).
        var host = new Border
        {
            Width = TileSize,
            Height = TileSize,
            Margin = new Thickness(0, 0, 18, 18),
            CornerRadius = new CornerRadius(14),
            Background = fill,
            ClipToBounds = true,
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = true,
            Tag = ActionsTileTag,
            Child = new Grid
            {
                Children =
                {
                    outline,
                    face
                }
            }
        };
        ToolTip.SetTip(host, "Add a board");
        AutomationProperties.SetName(host, "Add a board");

        void ApplyGhostFocus(bool focused)
        {
            outline.Stroke = focused ? DodaluBrand.AccentYellowBrush : ink;
            outline.StrokeThickness = focused ? 2.5 : 2;
            outline.StrokeDashArray = focused ? null : [8, 6];
            plus.Foreground = focused ? DodaluBrand.AccentYellowBrush : ink;
        }

        void Launch() => NewBoardRequested?.Invoke(this, host);

        host.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(host).Properties.IsLeftButtonPressed)
            {
                return;
            }

            args.Handled = true;
            Launch();
        };
        host.GotFocus += (_, _) => ApplyGhostFocus(focused: true);
        host.LostFocus += (_, _) => ApplyGhostFocus(focused: false);
        KeyboardFocusNavigation.MarkTarget(host, Launch);
        return host;
    }

    private Control CreateBoardTile(BoardTileModel board)
    {
        var thumb = new BoardThumbnailControl
        {
            Width = TileSize,
            Height = TileSize,
            Effect = new BlurEffect { Radius = 3.5 }
        };
        thumb.SetBoard(
            board.State,
            board.Wallpaper,
            string.IsNullOrWhiteSpace(board.BackgroundColor)
                ? (IsDark ? BoardAppearance.DefaultBackgroundColorDark : BoardAppearance.DefaultBackgroundColorLight)
                : board.BackgroundColor);

        var shade = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(IsDark ? (byte)0x66 : (byte)0x55, 0, 0, 0)),
            CornerRadius = new CornerRadius(14)
        };

        var title = new TextBlock
        {
            Text = board.Title,
            FontSize = 28,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var pathLink = CreatePathLinkButton(board.Path);
        var showPath = !ProjectPathDisplay.IsAppDataBoard(board.Path);
        pathLink.IsVisible = showPath;
        var metaBrush = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));
        var createdOn = CreateTimestampText("Created", board.CreatedUtc, metaBrush);
        var lastUpdated = CreateTimestampText("Last Updated", board.LastActivityUtc, metaBrush, topMargin: 2);
        var lastAccessed = CreateTimestampText("Last Accessed", board.LastAccessUtc, metaBrush, topMargin: 2);

        var remove = CreateChromeButton(
            "×",
            16,
            "Remove from board list",
            () => RemoveBoardRequested?.Invoke(this, board.Path));
        remove.HorizontalAlignment = HorizontalAlignment.Right;
        remove.VerticalAlignment = VerticalAlignment.Top;
        remove.Margin = new Thickness(0, 10, 10, 0);

        var launch = CreateChromeButton(
            "⧉→",
            13,
            "Open in a new Dodalu window",
            () => LaunchBoardRequested?.Invoke(this, board.Path));
        launch.HorizontalAlignment = HorizontalAlignment.Right;
        launch.VerticalAlignment = VerticalAlignment.Bottom;
        launch.Margin = new Thickness(0, 0, 10, 10);

        var topOverlay = new StackPanel
        {
            Margin = new Thickness(18, 18, 56, 18),
            VerticalAlignment = VerticalAlignment.Top
        };
        topOverlay.Children.Add(title);
        if (showPath)
        {
            topOverlay.Children.Add(pathLink);
        }
        var bottomOverlay = new StackPanel
        {
            Margin = new Thickness(18, 18, 56, 18),
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { createdOn, lastUpdated, lastAccessed }
        };

        var face = new Border
        {
            CornerRadius = new CornerRadius(12),
            ClipToBounds = true,
            Child = new Grid
            {
                Children =
                {
                    thumb,
                    shade,
                    topOverlay,
                    bottomOverlay,
                    remove,
                    launch
                }
            }
        };

        var root = new Border
        {
            Width = TileSize,
            Height = TileSize,
            Margin = new Thickness(0, 0, 18, 18),
            CornerRadius = new CornerRadius(14),
            Background = Brushes.Transparent,
            BorderBrush = TileRestBorderBrush(),
            BorderThickness = new Thickness(2),
            ClipToBounds = false,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = face
        };
        root.Classes.Add("dodalu-board-tile");

        root.Tag = board.Path;
        AutomationProperties.SetName(root, $"Open {board.Title}");
        KeyboardFocusNavigation.MarkTarget(root, () => OpenBoardRequested?.Invoke(this, board.Path));
        root.GotFocus += (_, _) =>
        {
            _keyboardFocusBoardPath = board.Path;
            ApplyBoardTileSelection(root, selected: true);
        };
        root.LostFocus += (_, _) => ApplyBoardTileSelection(root, selected: false);
        root.PointerPressed += (_, args) =>
        {
            if (args.Source is Visual visual
                && (IsUnder(remove, visual)
                    || IsUnder(launch, visual)
                    || IsUnder(pathLink, visual)))
            {
                return;
            }

            var point = args.GetCurrentPoint(root);
            if (point.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
            {
                return;
            }

            // Defer open to release; capture on the view so ScrollViewer cannot steal moves.
            ClearBoardTileDrag(resetOpacity: true);
            _dragPath = board.Path;
            _dragTile = root;
            _dragStart = args.GetPosition(this);
            _dragPastThreshold = false;
            _dragModifiers = args.KeyModifiers;
            args.Pointer.Capture(this);
            args.Handled = true;
        };

        return root;
    }

    private void OnBoardTilePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragPath is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var position = e.GetPosition(this);
        var delta = position - _dragStart;
        if (!_dragPastThreshold && (Math.Abs(delta.X) > 8 || Math.Abs(delta.Y) > 8))
        {
            _dragPastThreshold = true;
            if (_allowReorder && _dragTile is not null)
            {
                // Snapshot at full opacity, then fade the source tile under the ghost.
                ShowDragGhost(_dragTile, position);
                _dragTile.Opacity = 0.35;
                _dragTile.Cursor = new Cursor(StandardCursorType.DragMove);
            }
        }

        if (!_dragPastThreshold)
        {
            return;
        }

        e.Handled = true;
        if (!_allowReorder)
        {
            return;
        }

        MoveDragGhost(position);
        UpdateBoardDropTarget(e.GetPosition(_boardsPanel));
    }

    private void OnBoardTilePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragPath is null)
        {
            return;
        }

        var fromPath = _dragPath;
        var pastThreshold = _dragPastThreshold;
        var canReorder = _allowReorder;
        var insertIndex = _dropInsertIndex;
        var modifiers = _dragModifiers;
        ClearBoardTileDrag(resetOpacity: true);
        if (ReferenceEquals(e.Pointer.Captured, this))
        {
            e.Pointer.Capture(null);
        }

        e.Handled = true;

        if (!pastThreshold)
        {
            var ctrl = modifiers.HasFlag(KeyModifiers.Control)
                || modifiers.HasFlag(KeyModifiers.Meta);
            if (ctrl)
            {
                LaunchBoardRequested?.Invoke(this, fromPath);
            }
            else
            {
                OpenBoardRequested?.Invoke(this, fromPath);
            }

            return;
        }

        if (!canReorder || insertIndex is null)
        {
            return;
        }

        var order = _boards.Select(tile => tile.Path).ToList();
        var from = order.FindIndex(path => string.Equals(path, fromPath, StringComparison.OrdinalIgnoreCase));
        if (from < 0)
        {
            return;
        }

        var to = insertIndex.Value;
        if (to > order.Count)
        {
            to = order.Count;
        }

        order.RemoveAt(from);
        if (to > from)
        {
            to--;
        }

        if (to == from)
        {
            return;
        }

        order.Insert(to, fromPath);
        CommitBoardOrder(order);
    }

    private void OnBoardTilePointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_dragPath is null)
        {
            return;
        }

        ClearBoardTileDrag(resetOpacity: true);
    }

    private void ClearBoardTileDrag(bool resetOpacity)
    {
        if (resetOpacity && _dragTile is not null)
        {
            _dragTile.Opacity = 1;
            _dragTile.Cursor = new Cursor(StandardCursorType.Hand);
        }

        HideDragGhost();
        _dragPath = null;
        _dragTile = null;
        _dragPastThreshold = false;
        _dragModifiers = KeyModifiers.None;
        _dropInsertIndex = null;
    }

    private void ShowDragGhost(Control source, Point position)
    {
        try
        {
            var pixelSize = new PixelSize(
                Math.Max(1, (int)Math.Ceiling(source.Bounds.Width)),
                Math.Max(1, (int)Math.Ceiling(source.Bounds.Height)));
            if (pixelSize.Width <= 1 || pixelSize.Height <= 1)
            {
                return;
            }

            var bitmap = new RenderTargetBitmap(pixelSize);
            bitmap.Render(source);
            if (_dragGhostImage.Source is IDisposable old)
            {
                old.Dispose();
            }

            _dragGhostImage.Source = bitmap;
            _dragGhostHost.Width = source.Bounds.Width;
            _dragGhostHost.Height = source.Bounds.Height;
            _dragGhostHost.IsVisible = true;
            MoveDragGhost(position);
        }
        catch
        {
            HideDragGhost();
        }
    }

    private void MoveDragGhost(Point position)
    {
        if (!_dragGhostHost.IsVisible)
        {
            return;
        }

        Canvas.SetLeft(_dragGhostHost, position.X - 16);
        Canvas.SetTop(_dragGhostHost, position.Y - 16);
    }

    private void HideDragGhost()
    {
        _dragGhostHost.IsVisible = false;
        if (_dragGhostImage.Source is IDisposable old)
        {
            old.Dispose();
        }

        _dragGhostImage.Source = null;
        ClearBoardDropIndicator();
    }

    private void ClearBoardDropIndicator()
    {
        _boardDropIndicator.IsVisible = false;
        _dropInsertIndex = null;
    }

    private void UpdateBoardDropTarget(Point panelPoint)
    {
        if (_dragPath is null)
        {
            ClearBoardDropIndicator();
            return;
        }

        var tiles = _boardsPanel.Children.OfType<Border>()
            .Where(child => child.Tag is string)
            .ToList();
        if (tiles.Count == 0)
        {
            ClearBoardDropIndicator();
            return;
        }

        var fromIndex = tiles.FindIndex(tile =>
            tile.Tag is string path
            && string.Equals(path, _dragPath, StringComparison.OrdinalIgnoreCase));

        var bestInsertIndex = -1;
        var bestDistance = double.MaxValue;
        var bestX = 0.0;
        var bestY = 0.0;
        var bestHeight = TileSize;

        for (var insertIndex = 0; insertIndex <= tiles.Count; insertIndex++)
        {
            // Adjacent sides of the dragged tile are the same no-op slot.
            if (fromIndex >= 0 && (insertIndex == fromIndex || insertIndex == fromIndex + 1))
            {
                continue;
            }

            foreach (var (x, y, height) in EnumerateInsertGapVisuals(tiles, insertIndex))
            {
                var distance = DistanceToVerticalSegment(panelPoint, x, y, height);
                if (distance >= bestDistance)
                {
                    continue;
                }

                bestDistance = distance;
                bestInsertIndex = insertIndex;
                bestX = x;
                bestY = y;
                bestHeight = height;
            }
        }

        if (bestInsertIndex < 0 || bestDistance > TileSize)
        {
            ClearBoardDropIndicator();
            return;
        }

        _dropInsertIndex = bestInsertIndex;
        ShowBoardDropIndicatorAt(new Point(bestX, bestY), bestHeight);
    }

    /// <summary>
    /// Gap visuals for an insert index: before first, after last, or a single
    /// between-neighbors line (wrap may expose end-of-row and start-of-next).
    /// </summary>
    private static IEnumerable<(double X, double Y, double Height)> EnumerateInsertGapVisuals(
        IReadOnlyList<Border> tiles,
        int insertIndex)
    {
        if (insertIndex <= 0)
        {
            var first = tiles[0].Bounds;
            yield return (first.X - 2, first.Y, first.Height);
            yield break;
        }

        if (insertIndex >= tiles.Count)
        {
            var last = tiles[^1].Bounds;
            yield return (last.Right - 1, last.Y, last.Height);
            yield break;
        }

        var before = tiles[insertIndex - 1].Bounds;
        var after = tiles[insertIndex].Bounds;
        var sameRow = Math.Abs(before.Y - after.Y) < 8;
        if (sameRow)
        {
            // One shared "insert between" line in the gutter — not before/after each tile.
            var x = (before.Right + after.X) / 2.0 - 1.5;
            var y = Math.Min(before.Y, after.Y);
            var height = Math.Max(before.Height, after.Height);
            yield return (x, y, height);
            yield break;
        }

        // Wrapped neighbors share one insert index; either edge is valid visually.
        yield return (before.Right - 1, before.Y, before.Height);
        yield return (after.X - 2, after.Y, after.Height);
    }

    private static double DistanceToVerticalSegment(Point point, double x, double y, double height)
    {
        var dx = point.X - x;
        var dy = point.Y < y
            ? y - point.Y
            : point.Y > y + height
                ? point.Y - (y + height)
                : 0;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private void ShowBoardDropIndicatorAt(Point panelPoint, double height)
    {
        try
        {
            var layerPoint = _boardsPanel.TranslatePoint(panelPoint, _dragGhostLayer);
            if (layerPoint is null)
            {
                return;
            }

            Canvas.SetLeft(_boardDropIndicator, layerPoint.Value.X);
            Canvas.SetTop(_boardDropIndicator, layerPoint.Value.Y);
            _boardDropIndicator.Height = Math.Max(40, height);
            _boardDropIndicator.IsVisible = true;
        }
        catch
        {
            _boardDropIndicator.IsVisible = false;
        }
    }

    private void OpenSortPopup()
    {
        var keyPanel = new StackPanel { Spacing = 4, Width = 220 };
        var keyButtons = new Dictionary<BoardSortBy, Button>();
        var directionLabels = new Dictionary<BoardSortBy, TextBlock>();
        foreach (var key in BoardSortModes.All)
        {
            var label = new TextBlock
            {
                Text = BoardSortModes.DisplayName(key),
                VerticalAlignment = VerticalAlignment.Center
            };
            var direction = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                MinWidth = 16,
                TextAlignment = TextAlignment.Right
            };
            var button = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 6),
                Content = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    Children =
                    {
                        label,
                        direction.WithGridColumn(1)
                    }
                }
            };
            keyButtons[key] = button;
            directionLabels[key] = direction;
            keyPanel.Children.Add(button);
        }

        void RefreshKeyChrome()
        {
            foreach (var pair in keyButtons)
            {
                var selected = pair.Key == _sortBy;
                var fg = selected
                    ? new SolidColorBrush(Color.Parse("#18202b"))
                    : PrimaryBrush();
                pair.Value.Background = selected
                    ? DodaluBrand.AccentYellowBrush
                    : SurfaceBrush();
                pair.Value.Foreground = fg;
                pair.Value.BorderBrush = DividerBrush();
                pair.Value.BorderThickness = new Thickness(1);
                if (pair.Value.Content is Grid grid)
                {
                    foreach (var child in grid.Children.OfType<TextBlock>())
                    {
                        child.Foreground = fg;
                    }
                }

                directionLabels[pair.Key].Text =
                    selected && pair.Key != BoardSortBy.AsArranged
                        ? _sortDescending ? "↓" : "↑"
                        : string.Empty;
            }
        }

        void Emit(IReadOnlyList<string>? lockArrangement = null)
        {
            BoardSortPrefsChanged?.Invoke(
                this,
                new BoardSortPrefsChangedEventArgs(
                    BoardSortModes.IsAutoSort(_sortBy),
                    _sortBy,
                    _sortDescending,
                    lockArrangement));
            ApplySortButtonChrome();
            RefreshKeyChrome();
        }

        foreach (var pair in keyButtons)
        {
            pair.Value.Click += (_, _) =>
            {
                if (pair.Key == _sortBy)
                {
                    // As Arranged again: leave the locked order alone.
                    if (pair.Key != BoardSortBy.AsArranged)
                    {
                        _sortDescending = !_sortDescending;
                        Emit();
                    }

                    return;
                }

                if (pair.Key == BoardSortBy.AsArranged)
                {
                    // Lock whatever is currently on screen (e.g. after sorting by creation).
                    var order = _boards.Select(tile => tile.Path).ToList();
                    _sortBy = BoardSortBy.AsArranged;
                    Emit(lockArrangement: order);
                    return;
                }

                _sortBy = pair.Key;
                Emit();
            };
        }

        RefreshKeyChrome();

        var content = new Border
        {
            Background = SurfaceBrush(),
            BorderBrush = DodaluBrand.AccentYellowBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14),
            Child = keyPanel
        };

        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        LightDismissPopupHelper.ShowNear(owner, _sortButton, content, minWidth: 220);
    }

    private Button CreateChromeButton(string content, double fontSize, string tip, Action onClick)
    {
        var button = new Button
        {
            Content = content,
            Width = 34,
            MinWidth = 34,
            Height = 34,
            Padding = new Thickness(0),
            FontSize = fontSize,
            FontWeight = FontWeight.Bold,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(0xAA, 0x18, 0x20, 0x2B)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(17),
            Cursor = new Cursor(StandardCursorType.Hand),
            ZIndex = 5
        };
        ToolTip.SetTip(button, tip);
        button.Click += (_, args) =>
        {
            args.Handled = true;
            onClick();
        };
        return button;
    }

    private Button CreatePathLinkButton(string path)
    {
        var display = ProjectPathDisplay.Format(path);
        var button = new Button
        {
            Content = new TextBlock
            {
                Text = display,
                FontSize = 12,
                TextDecorations = TextDecorations.Underline,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x9E, 0xC8, 0xFF)),
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis
            },
            Padding = new Thickness(0),
            Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        ToolTip.SetTip(button, path);
        button.Click += (_, args) =>
        {
            args.Handled = true;
            FolderReveal.TryOpen(path);
        };
        return button;
    }

    private static TextBlock CreateTimestampText(
        string label,
        DateTimeOffset? utc,
        IBrush foreground,
        double topMargin = 0)
    {
        var block = new TextBlock
        {
            Text = FormatTimestampLine(label, utc),
            FontSize = 12,
            Foreground = foreground,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, topMargin, 0, 0)
        };
        var tip = FormatTimestampTooltip(utc);
        if (tip is not null)
        {
            ToolTip.SetTip(block, tip);
        }

        return block;
    }

    internal static string FormatTimestampLine(string label, DateTimeOffset? utc)
    {
        if (utc is null)
        {
            return $"{label} —";
        }

        // MetalCore expects UTC DateTime (weeks/months, not raw day counts).
        return $"{label} {utc.Value.UtcDateTime.ToRelativeTime()}";
    }

    internal static string? FormatTimestampTooltip(DateTimeOffset? utc)
    {
        if (utc is null)
        {
            return null;
        }

        return utc.Value.ToLocalTime().ToString("MMM. d, yyyy h:mm tt");
    }

    private static bool IsUnder(Visual ancestor, Visual? node)
    {
        for (var current = node; current is not null; current = current.GetVisualParent())
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private IBrush SurfaceBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#1c2128" : "#ffffff"));

    private IBrush DividerBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#343d4a" : "#d8dee8"));

    private IBrush TileRestBorderBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#6b7380" : "#9aa3b2"));

    private void ApplyBoardTileSelection(Border tile, bool selected)
    {
        tile.Background = Brushes.Transparent;
        tile.BorderBrush = selected ? DodaluBrand.AccentYellowBrush : TileRestBorderBrush();
        tile.BorderThickness = new Thickness(2);
        tile.BoxShadow = selected
            ? BoxShadows.Parse($"0 0 0 3 {DodaluBrand.AccentYellow}")
            : default;
    }

    private IBrush MutedBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#a8b1bf" : "#667085"));

    private IBrush PrimaryBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#f7f9fc" : "#18202b"));
}

public sealed record BoardSortPrefsChangedEventArgs(
    bool AutoSort,
    BoardSortBy SortBy,
    bool Descending,
    /// <summary>
    /// When switching to As Arranged, the visible tile order to persist as the
    /// locked catalog arrangement. Null leaves <c>KnownBoards</c> unchanged.
    /// </summary>
    IReadOnlyList<string>? LockArrangement = null);
