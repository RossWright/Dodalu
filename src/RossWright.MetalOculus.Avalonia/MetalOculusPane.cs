using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Metadata;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace RossWright.MetalOculus.Avalonia;

public sealed class MetalOculusPane : UserControl
{
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<MetalOculusPane, bool>(
            nameof(IsOpen),
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> HasNativeHostedContentProperty =
        AvaloniaProperty.Register<MetalOculusPane, bool>(nameof(HasNativeHostedContent));

    public static readonly StyledProperty<bool> ShowCloseButtonProperty =
        AvaloniaProperty.Register<MetalOculusPane, bool>(nameof(ShowCloseButton), defaultValue: true);

    public static readonly StyledProperty<bool> IsTitleLinkProperty =
        AvaloniaProperty.Register<MetalOculusPane, bool>(nameof(IsTitleLink));

    private readonly Border _frame;
    private readonly Border _titleBar;
    private readonly ContentControl _leadingTitleContentHost;
    private readonly TextBlock _titleText;
    private readonly Button _titleButton;
    private readonly Button _dockLeftButton;
    private readonly Button _dockRightButton;
    private readonly Button _floatButton;
    private readonly Button _closeButton;
    private readonly ContentControl _contentHost;
    private string _paneId = string.Empty;
    private string _title = string.Empty;
    private MetalOculusPaneContainer? _container;
    private bool _isApplyingContainerOpenState;
    private bool _isOpeningNativeHostedContent;

    static MetalOculusPane()
    {
        IsOpenProperty.Changed.AddClassHandler<MetalOculusPane>((pane, args) => pane.OnIsOpenChanged(args));
        ShowCloseButtonProperty.Changed.AddClassHandler<MetalOculusPane>((pane, _) => pane._container?.ApplyLayout());
        IsTitleLinkProperty.Changed.AddClassHandler<MetalOculusPane>((pane, _) => pane.UpdateTitleLinkChrome());
    }

    public MetalOculusPane()
    {
        _leadingTitleContentHost = new ContentControl
        {
            IsVisible = false,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        _titleText = new TextBlock
        {
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        _titleButton = new Button
        {
            Content = _titleText,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        _titleButton.Click += (_, _) => TitleClicked?.Invoke(this, EventArgs.Empty);
        _dockLeftButton = CreateChromeButton();
        _dockRightButton = CreateChromeButton();
        _floatButton = CreateChromeButton();
        _closeButton = CreateChromeButton();
        _contentHost = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };

        var titleGrid = new Grid
        {
            ColumnSpacing = 6
        };
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        Grid.SetColumn(_leadingTitleContentHost, 0);
        Grid.SetColumn(_titleButton, 1);
        Grid.SetColumn(_dockLeftButton, 2);
        Grid.SetColumn(_dockRightButton, 3);
        Grid.SetColumn(_floatButton, 4);
        Grid.SetColumn(_closeButton, 5);
        titleGrid.Children.Add(_leadingTitleContentHost);
        titleGrid.Children.Add(_titleButton);
        titleGrid.Children.Add(_dockLeftButton);
        titleGrid.Children.Add(_dockRightButton);
        titleGrid.Children.Add(_floatButton);
        titleGrid.Children.Add(_closeButton);

        _titleBar = new Border
        {
            Padding = new Thickness(14, 8),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = titleGrid
        };
        DockPanel.SetDock(_titleBar, Dock.Top);

        var dock = new DockPanel
        {
            LastChildFill = true
        };
        dock.Children.Add(_titleBar);
        dock.Children.Add(_contentHost);

        _frame = new Border
        {
            Child = dock
        };

        Content = _frame;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        ClipToBounds = true;

        UpdateTitleLinkChrome();
        UpdateToolTips();
        AddHandler(
            InputElement.KeyDownEvent,
            OnPaneEscapeKeyDown,
            RoutingStrategies.Bubble);
    }

    private void OnPaneEscapeKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.Handled || !IsOpen)
        {
            return;
        }

        RequestClose(closeFloatingWindow: true);
        e.Handled = true;
    }

    public event EventHandler<MetalOculusPaneCloseRequestedEventArgs>? CloseRequested;

    public event EventHandler? TitleClicked;

    public string PaneId
    {
        get => string.IsNullOrWhiteSpace(_paneId) ? Name ?? string.Empty : _paneId;
        set => _paneId = value ?? string.Empty;
    }

    public int Order { get; set; }

    public DockablePaneState State { get; } = new();

    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public bool HasNativeHostedContent
    {
        get => GetValue(HasNativeHostedContentProperty);
        set => SetValue(HasNativeHostedContentProperty, value);
    }

    public bool ShowCloseButton
    {
        get => GetValue(ShowCloseButtonProperty);
        set => SetValue(ShowCloseButtonProperty, value);
    }

    public bool IsTitleLink
    {
        get => GetValue(IsTitleLinkProperty);
        set => SetValue(IsTitleLinkProperty, value);
    }

    public DockablePanePlacement DefaultPlacement { get; set; } = DockablePanePlacement.Right;

    public double DefaultLeftDockWidth { get; set; } = 380;

    public double DefaultRightDockWidth { get; set; } = 380;

    public double DefaultFloatingWidth { get; set; } = 520;

    public double DefaultFloatingHeight { get; set; } = 760;

    public double MinimumDockWidth { get; set; } = 320;

    public double MinimumFloatingSize { get; set; } = 320;

    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? string.Empty;
            _titleText.Text = _title;
            UpdateToolTips();
        }
    }

    public string TitleText => _titleText.Text ?? string.Empty;

    public object? TitleLeadingContent
    {
        get => _leadingTitleContentHost.Content;
        set
        {
            _leadingTitleContentHost.Content = value;
            _leadingTitleContentHost.IsVisible = value is not null;
        }
    }

    public object? TitleToolTip
    {
        get => ToolTip.GetTip(_titleButton);
        set
        {
            ToolTip.SetTip(_titleButton, value);
            ToolTip.SetTip(_titleText, value);
        }
    }

    [Content]
    public object? PaneContent
    {
        get => _contentHost.Content;
        set => _contentHost.Content = value;
    }

    public double FloatingMinWidth { get; set; } = 360;

    public double FloatingMinHeight { get; set; } = 520;

    public IBrush? FloatingBackground { get; set; }

    public Func<Task>? SaveLayoutAsync { get; set; }

    public Func<bool>? SuppressBoundsCapture { get; set; }

    public Control GeneratedChrome => _frame;

    public bool DockLeftButtonIsVisible => _dockLeftButton.IsVisible;

    public bool DockRightButtonIsVisible => _dockRightButton.IsVisible;

    public bool FloatButtonIsVisible => _floatButton.IsVisible;

    public bool CloseButtonIsVisible => _closeButton.IsVisible;

    public Window? FloatingWindow => _container?.FloatingWindow(this);

    internal Button DockLeftButton => _dockLeftButton;

    internal Button DockRightButton => _dockRightButton;

    internal Button FloatButton => _floatButton;

    internal Button CloseButton => _closeButton;

    internal Control TitleBar => _titleBar;

    internal Cursor? TitleCursor => _titleText.Cursor;

    internal TextDecorationCollection? TitleTextDecorations => _titleText.TextDecorations;

    internal string WindowTitle => string.IsNullOrWhiteSpace(Title) ? PaneId : Title;

    public void SetPaneBrushes(IBrush paneBackground, IBrush titleBarBackground, IBrush dividerBrush)
    {
        ArgumentNullException.ThrowIfNull(paneBackground);
        ArgumentNullException.ThrowIfNull(titleBarBackground);
        ArgumentNullException.ThrowIfNull(dividerBrush);

        _frame.Background = paneBackground;
        _frame.BorderBrush = dividerBrush;
        _titleBar.Background = titleBarBackground;
        _titleBar.BorderBrush = dividerBrush;
    }

    public void Show()
    {
        if (HasNativeHostedContent)
        {
            _ = ShowAsync();
            return;
        }

        IsOpen = true;
        _ = NotifyLayoutChangedAsync();
    }

    public async Task ShowAsync()
    {
        if (HasNativeHostedContent)
        {
            await PrepareForFreshContentAsync();
        }

        IsOpen = true;
        await NotifyLayoutChangedAsync();
    }

    public async Task ShowAsync(object? paneContent)
    {
        if (HasNativeHostedContent)
        {
            await PrepareForFreshContentAsync();
        }

        PaneContent = paneContent;
        IsOpen = true;
        await NotifyLayoutChangedAsync();
    }

    public Task PrepareForFreshContentAsync()
    {
        return EnsureContainer().PrepareFloatingHostForFreshContentAsync(this);
    }

    public void Hide()
    {
        Close();
    }

    public void DockLeft()
    {
        EnsureContainer().DockLeft(this);
        _ = NotifyLayoutChangedAsync();
    }

    public void DockRight()
    {
        EnsureContainer().DockRight(this);
        _ = NotifyLayoutChangedAsync();
    }

    public Window Float()
    {
        var window = EnsureContainer().Float(this);
        _ = NotifyLayoutChangedAsync();
        return window;
    }

    public void Close(bool closeFloatingWindow = true)
    {
        EnsureContainer().Close(this, closeFloatingWindow);
    }

    public DockablePaneState CaptureLayout()
    {
        var container = EnsureContainer();
        container.CaptureDockedWidths();
        container.CaptureFloatingBounds(this);
        return State.Copy();
    }

    public void RestoreLayout(DockablePaneState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        State.Placement = state.Placement;
        State.LeftWidth = DockablePaneState.NormalizeSize(
            state.LeftWidth,
            MinimumDockWidth,
            DefaultLeftDockWidth);
        State.RightWidth = DockablePaneState.NormalizeSize(
            state.RightWidth,
            MinimumDockWidth,
            DefaultRightDockWidth);
        State.FloatingX = NormalizeCoordinate(state.FloatingX);
        State.FloatingY = NormalizeCoordinate(state.FloatingY);
        State.FloatingWidth = DockablePaneState.NormalizeSize(
            state.FloatingWidth,
            MinimumFloatingSize,
            DefaultFloatingWidth);
        State.FloatingHeight = DockablePaneState.NormalizeSize(
            state.FloatingHeight,
            MinimumFloatingSize,
            DefaultFloatingHeight);
        State.MinimumDockWidth = MinimumDockWidth;
        State.FallbackDockWidth = State.Placement == DockablePanePlacement.Left
            ? DefaultLeftDockWidth
            : DefaultRightDockWidth;
        State.MinimumFloatingSize = MinimumFloatingSize;
        State.FallbackFloatingWidth = DefaultFloatingWidth;
        State.FallbackFloatingHeight = DefaultFloatingHeight;
        State.IsOpen = state.IsOpen;
        IsOpen = State.IsOpen;
        _container?.ApplyLayout();
    }

    internal void ApplyCommandState(DockablePaneCommandState state)
    {
        _dockLeftButton.IsVisible = state.DockLeftVisible;
        _dockRightButton.IsVisible = state.DockRightVisible;
        _floatButton.IsVisible = state.FloatVisible;
        _closeButton.IsVisible = state.CloseVisible && ShowCloseButton;
        IsVisible = state.PanelVisible;
    }

    internal void SetDockBorderThickness(Thickness thickness)
    {
        _frame.BorderThickness = thickness;
    }

    internal async Task NotifyLayoutChangedAsync()
    {
        if (SaveLayoutAsync is not null)
        {
            await SaveLayoutAsync();
        }
    }

    internal void RequestClose(bool closeFloatingWindow)
    {
        Close(closeFloatingWindow);
        CloseRequested?.Invoke(this, new MetalOculusPaneCloseRequestedEventArgs(closeFloatingWindow));
    }

    internal void AttachToContainer(MetalOculusPaneContainer container)
    {
        _container = container ?? throw new ArgumentNullException(nameof(container));
    }

    internal void DetachFromContainer(MetalOculusPaneContainer container)
    {
        if (ReferenceEquals(_container, container))
        {
            _container = null;
        }
    }

    internal void ApplyDefaultState()
    {
        State.Placement = DefaultPlacement;
        State.LeftWidth = DefaultLeftDockWidth;
        State.RightWidth = DefaultRightDockWidth;
        State.FloatingWidth = DefaultFloatingWidth;
        State.FloatingHeight = DefaultFloatingHeight;
        State.MinimumDockWidth = MinimumDockWidth;
        State.FallbackDockWidth = DefaultPlacement == DockablePanePlacement.Left
            ? DefaultLeftDockWidth
            : DefaultRightDockWidth;
        State.MinimumFloatingSize = MinimumFloatingSize;
        State.FallbackFloatingWidth = DefaultFloatingWidth;
        State.FallbackFloatingHeight = DefaultFloatingHeight;
        State.IsOpen = IsOpen;
    }

    private static double? NormalizeCoordinate(double? value)
    {
        return value is { } coordinate && double.IsFinite(coordinate)
            ? coordinate
            : null;
    }

    internal void SetIsOpenFromContainer(bool isOpen)
    {
        if (IsOpen == isOpen)
        {
            return;
        }

        _isApplyingContainerOpenState = true;
        try
        {
            SetCurrentValue(IsOpenProperty, isOpen);
        }
        finally
        {
            _isApplyingContainerOpenState = false;
        }
    }

    private void OnIsOpenChanged(AvaloniaPropertyChangedEventArgs args)
    {
        var isOpen = args.NewValue is bool value && value;
        State.IsOpen = isOpen;
        if (_isApplyingContainerOpenState || _container is null)
        {
            return;
        }

        if (isOpen)
        {
            if (HasNativeHostedContent)
            {
                _ = OpenNativeHostedContentAsync();
            }
            else
            {
                _container.Show(this);
            }
        }
        else
        {
            _container.Close(this);
        }

        _ = NotifyLayoutChangedAsync();
    }

    private MetalOculusPaneContainer EnsureContainer()
    {
        return _container
            ?? throw new InvalidOperationException($"Pane '{PaneId}' is not registered in a MetalOculusPaneContainer.");
    }

    private async Task OpenNativeHostedContentAsync()
    {
        if (_isOpeningNativeHostedContent)
        {
            return;
        }

        _isOpeningNativeHostedContent = true;
        try
        {
            var container = EnsureContainer();
            await container.PrepareFloatingHostForFreshContentAsync(this);
            if (IsOpen)
            {
                container.Show(this);
            }
        }
        finally
        {
            _isOpeningNativeHostedContent = false;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SetChromeButtonIcon(_dockLeftButton, DockLeftIconPath);
        SetChromeButtonIcon(_dockRightButton, DockRightIconPath);
        SetChromeButtonIcon(_floatButton, PopOutIconPath);
        SetChromeButtonIcon(_closeButton, CloseIconPath);
    }

    private static Button CreateChromeButton()
    {
        return new Button
        {
            Width = 26,
            MinWidth = 26,
            Height = 26,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
    }

    private static void SetChromeButtonIcon(Button button, string iconPath)
    {
        if (button.Content is PathIcon)
        {
            return;
        }

        button.Content = new PathIcon
        {
            Data = Geometry.Parse(iconPath),
            Width = 14,
            Height = 14
        };
    }

    private void UpdateTitleLinkChrome()
    {
        _titleButton.IsHitTestVisible = IsTitleLink;
        _titleButton.Focusable = IsTitleLink;
        KeyboardNavigation.SetIsTabStop(_titleButton, IsTitleLink);
        _titleButton.Cursor = IsTitleLink ? CreateHandCursor() : null;
        _titleText.Cursor = IsTitleLink ? CreateHandCursor() : null;
        _titleText.TextDecorations = IsTitleLink
            ? TextDecorations.Underline
            : null;
    }

    private static Cursor? CreateHandCursor()
    {
        try
        {
            return new Cursor(StandardCursorType.Hand);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private void UpdateToolTips()
    {
        var title = string.IsNullOrWhiteSpace(Title) ? "pane" : Title;
        ToolTip.SetTip(_dockLeftButton, $"Dock {title} left");
        ToolTip.SetTip(_dockRightButton, $"Dock {title} right");
        ToolTip.SetTip(_floatButton, $"Pop out {title}");
        ToolTip.SetTip(_closeButton, $"Close {title}");
    }

    private const string DockLeftIconPath = "M4 5 L20 5 L20 19 L4 19 Z M6 7 L10 7 L10 17 L6 17 Z";
    private const string DockRightIconPath = "M4 5 L20 5 L20 19 L4 19 Z M14 7 L18 7 L18 17 L14 17 Z";
    private const string PopOutIconPath = "M5 6 L12 6 L12 8 L7 8 L7 17 L16 17 L16 12 L18 12 L18 19 L5 19 Z M14 5 L19 5 L19 10 L17 10 L17 8.4 L11.4 14 L10 12.6 L15.6 7 L14 7 Z";
    private const string CloseIconPath = "M6.4 5 L12 10.6 L17.6 5 L19 6.4 L13.4 12 L19 17.6 L17.6 19 L12 13.4 L6.4 19 L5 17.6 L10.6 12 L5 6.4 Z";
}
