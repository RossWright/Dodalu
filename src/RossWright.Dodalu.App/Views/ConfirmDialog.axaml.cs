using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Views;

public sealed record ConfirmDialogResult(bool Confirmed, bool OptionChecked);

public sealed record ConfirmRefresh(
    bool Done,
    string Message,
    string? CopyText,
    string? LinkText = null,
    string? LinkUrl = null,
    string? CommandIntro = null);

public sealed partial class ConfirmDialog : Window
{
    private const string CopyIconData =
        "M16 1 H4 C2.9 1 2 1.9 2 3 V14 H4 V3 H16 V1 Z M19 5 H8 C6.9 5 6 5.9 6 7 V20 C6 21.1 6.9 22 8 22 H19 C20.1 22 21 21.1 21 20 V7 C21 5.9 20.1 5 19 5 Z M19 20 H8 V7 H19 V20 Z";

    private readonly Border _dialogRoot;
    private readonly TextBlock _messageText;
    private readonly TextBlock _commandIntroText;
    private readonly HyperlinkButton _linkButton;
    private readonly StackPanel _copyCommands;
    private readonly ScrollViewer _bodyScroll;
    private readonly Border _titleBar;
    private readonly TextBlock _titleText;
    private readonly Button _titleCloseButton;
    private string? _linkUrl;
    private Func<Task<bool>>? _stayUntilDone;
    private readonly List<Border> _copyRows = [];
    private readonly List<TextBlock> _copyCommandTexts = [];
    private readonly List<Button> _copyCommandButtons = [];
    private readonly List<global::Avalonia.Controls.Shapes.Path> _copyCommandIcons = [];
    private readonly StackPanel _optionPanel;
    private readonly CheckBox _optionCheckBox;
    private readonly TextBlock _optionDetailText;
    private readonly Button _confirmButton;
    private readonly Button _cancelButton;

    public ConfirmDialog()
    {
        InitializeComponent();

        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _messageText = this.FindControl<TextBlock>("MessageText")!;
        _commandIntroText = this.FindControl<TextBlock>("CommandIntroText")!;
        _linkButton = this.FindControl<HyperlinkButton>("LinkButton")!;
        _copyCommands = this.FindControl<StackPanel>("CopyCommands")!;
        _bodyScroll = this.FindControl<ScrollViewer>("BodyScroll")!;
        _titleBar = this.FindControl<Border>("TitleBar")!;
        _titleText = this.FindControl<TextBlock>("TitleText")!;
        _titleCloseButton = this.FindControl<Button>("TitleCloseButton")!;
        _optionPanel = this.FindControl<StackPanel>("OptionPanel")!;
        _optionCheckBox = this.FindControl<CheckBox>("OptionCheckBox")!;
        _optionDetailText = this.FindControl<TextBlock>("OptionDetailText")!;
        _confirmButton = this.FindControl<Button>("ConfirmButton")!;
        _cancelButton = this.FindControl<Button>("CancelButton")!;

        _confirmButton.Click += async (_, _) => await ConfirmClickedAsync();
        _cancelButton.Click += (_, _) => Close(BuildResult(confirmed: false));
        _titleCloseButton.Click += (_, _) => Close(BuildResult(confirmed: false));
        _titleBar.PointerPressed += OnTitleBarPointerPressed;
        _linkButton.Click += (_, _) => OpenLink();
        Opened += (_, _) => FitToScreen();
        ActualThemeVariantChanged += (_, _) => ApplyThemeBrushes();
        ApplyThemeBrushes();
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == _titleCloseButton || _titleCloseButton.IsVisualAncestorOf(e.Source as Visual))
        {
            return;
        }

        if (e.GetCurrentPoint(_titleBar).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private const string CloseIconPath =
        "M19 6.41 L17.59 5 L12 10.59 L6.41 5 L5 6.41 L10.59 12 L5 17.59 L6.41 19 L12 13.41 L17.59 19 L19 17.59 L13.41 12 Z";

    private void UsePlainTitleBar()
    {
        WindowDecorations = global::Avalonia.Controls.WindowDecorations.None;
        CanMinimize = false;
        CanMaximize = false;
        _titleBar.IsVisible = true;
        _titleText.Text = Title;
        _titleText.FontSize = 18;
        _titleText.FontWeight = FontWeight.SemiBold;
        _dialogRoot.BorderThickness = new Thickness(1);
        _dialogRoot.CornerRadius = new CornerRadius(10);
        _titleCloseButton.Width = 28;
        _titleCloseButton.Height = 28;
        _titleCloseButton.MinWidth = 28;
        _titleCloseButton.Padding = new Thickness(0);
        _titleCloseButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        _titleCloseButton.VerticalContentAlignment = VerticalAlignment.Center;
        _titleCloseButton.CornerRadius = new CornerRadius(8);
        _titleCloseButton.BorderThickness = new Thickness(1);
        _titleCloseButton.Content = new PathIcon
        {
            Data = Geometry.Parse(CloseIconPath),
            Width = 12,
            Height = 12
        };
    }

    private void FitToScreen()
    {
        var screen = Screens?.ScreenFromWindow(this) ?? Screens?.Primary;
        if (screen is null || screen.Scaling <= 0)
        {
            return;
        }

        var available = screen.WorkingArea.Height / screen.Scaling - 32;
        if (available < MinHeight)
        {
            return;
        }

        MaxHeight = available;
        var title = _titleBar.IsVisible ? 32 + 16 : 0;
        var chrome = 48 + 72 + title;
        _bodyScroll.MaxHeight = Math.Max(80, available - chrome);
    }

    private ConfirmDialog(
        string title,
        string message,
        string confirmText,
        string? cancelText,
        string? optionText,
        bool optionChecked,
        string? optionDetail,
        string? copyText,
        string? linkText = null,
        string? linkUrl = null,
        string? commandIntro = null,
        bool plainTitleBar = false)
        : this()
    {
        Title = title;
        ApplyBody(message, copyText, linkText, linkUrl, commandIntro);
        if (plainTitleBar)
        {
            UsePlainTitleBar();
        }
        _confirmButton.Content = confirmText;
        if (string.IsNullOrWhiteSpace(cancelText))
        {
            _cancelButton.IsVisible = false;
        }
        else
        {
            _cancelButton.Content = cancelText;
        }

        if (!string.IsNullOrWhiteSpace(optionText))
        {
            _optionCheckBox.Content = optionText;
            _optionCheckBox.IsChecked = optionChecked;
            _optionPanel.IsVisible = true;
            if (!string.IsNullOrWhiteSpace(optionDetail))
            {
                _optionDetailText.Text = optionDetail;
                _optionDetailText.IsVisible = true;
            }
        }

        ApplyThemeBrushes();
    }

    private void ApplyBody(
        string message,
        string? copyText,
        string? linkText,
        string? linkUrl,
        string? commandIntro = null)
    {
        var commands = ShellCommandLines.Split(message, copyText);
        _messageText.Text = commands.Message;
        _messageText.IsVisible = commands.Message.Length > 0;
        PopulateCopyCommands(commands.Commands);
        var showLink = !string.IsNullOrWhiteSpace(linkText) && !string.IsNullOrWhiteSpace(linkUrl);
        _linkUrl = showLink ? linkUrl!.Trim() : null;
        _linkButton.Content = showLink ? linkText!.Trim() : null;
        _linkButton.IsVisible = showLink;
        var intro = commandIntro?.Trim();
        _commandIntroText.Text = intro;
        _commandIntroText.IsVisible = !string.IsNullOrWhiteSpace(intro);
    }

    private async Task ConfirmClickedAsync()
    {
        if (_stayUntilDone is null)
        {
            Close(BuildResult(confirmed: true));
            return;
        }

        _confirmButton.IsEnabled = false;
        try
        {
            var finished = await _stayUntilDone();
            if (finished)
            {
                Close(BuildResult(confirmed: true));
                return;
            }
        }
        catch (Exception ex)
        {
            ApplyBody(ex.Message, copyText: null, linkText: null, linkUrl: null, commandIntro: null);
            ApplyThemeBrushes();
        }

        _confirmButton.IsEnabled = true;
    }

    private void OpenLink()
    {
        if (string.IsNullOrWhiteSpace(_linkUrl))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(_linkUrl) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // The dialog stays open. The address is the download section of dodalu.com.
        }
    }

    private void PopulateCopyCommands(IReadOnlyList<string> commands)
    {
        _copyCommands.Children.Clear();
        _copyRows.Clear();
        _copyCommandTexts.Clear();
        _copyCommandButtons.Clear();
        _copyCommandIcons.Clear();
        _copyCommands.IsVisible = commands.Count > 0;

        foreach (var command in commands)
        {
            var commandText = new TextBlock
            {
                Text = command,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace")
            };
            var icon = new global::Avalonia.Controls.Shapes.Path
            {
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                Data = Geometry.Parse(CopyIconData)
            };
            var button = new Button
            {
                Width = 28,
                Height = 28,
                MinWidth = 28,
                Padding = new Thickness(0),
                Margin = new Thickness(8, 0, 0, 0),
                Content = icon
            };
            ToolTip.SetTip(button, "Copy command");
            button.Click += async (_, _) => await CopyCommandAsync(button, command);

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children = { commandText, button }
            };
            Grid.SetColumn(button, 1);

            var panel = new Border
            {
                Padding = new Thickness(10, 8),
                CornerRadius = new CornerRadius(8),
                Child = row
            };
            _copyCommands.Children.Add(panel);
            _copyRows.Add(panel);
            _copyCommandTexts.Add(commandText);
            _copyCommandButtons.Add(button);
            _copyCommandIcons.Add(icon);
        }
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private ConfirmDialogResult BuildResult(bool confirmed)
    {
        return new ConfirmDialogResult(confirmed, _optionCheckBox.IsChecked == true);
    }

    private void ApplyThemeBrushes()
    {
        var surface = SurfaceBrush();
        Background = surface;
        _dialogRoot.Background = surface;
        _messageText.Foreground = MutedBrush();
        _commandIntroText.Foreground = MutedBrush();
        _titleText.Foreground = _titleBar.IsVisible ? PrimaryBrush() : MutedBrush();
        _titleCloseButton.Foreground = PrimaryBrush();
        _titleCloseButton.Background = SurfaceBrush();
        _titleCloseButton.BorderBrush = DividerBrush();
        if (_titleCloseButton.Content is PathIcon closeIcon)
        {
            closeIcon.Foreground = PrimaryBrush();
        }

        _dialogRoot.BorderBrush = _titleBar.IsVisible
            ? DodaluBrand.AccentYellowBrush
            : new SolidColorBrush(Color.Parse(IsDark ? "#566173" : "#d8dee8"));
        _linkButton.Foreground = LinkBrush();
        var copyBackground = CopyPanelBrush();
        var copyForeground = MutedBrush();
        for (var i = 0; i < _copyRows.Count; i++)
        {
            _copyRows[i].Background = copyBackground;
            _copyCommandTexts[i].Foreground = copyForeground;
            _copyCommandIcons[i].Fill = copyForeground;
        }

        _optionCheckBox.Foreground = MutedBrush();
        _optionDetailText.Foreground = DetailBrush();
    }

    private IBrush DetailBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#8b95a5" : "#5a6572"));
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private IBrush SurfaceBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));
    }

    private IBrush MutedBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#b8c0cc" : "#3d4754"));
    }

    private IBrush PrimaryBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#f7f9fc" : "#18202b"));
    }

    private IBrush DividerBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#343d4a" : "#d8dee8"));
    }

    private IBrush CopyPanelBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#1a2028" : "#f3f5f7"));
    }

    private IBrush LinkBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#7eb6ff" : "#1a5fb4"));
    }

    private async Task CopyCommandAsync(Button button, string command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return;
        }

        IClipboard? clipboard = Clipboard;
        if (clipboard is null)
        {
            return;
        }

        await clipboard.SetTextAsync(command);
        foreach (var other in _copyCommandButtons)
        {
            ToolTip.SetTip(other, "Copy command");
        }

        ToolTip.SetTip(button, "Copied");
    }

    public static async Task ShowMessageAsync(
        Window owner,
        string title,
        string message,
        string confirmText = "OK",
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null,
        PixelRect? launcherScreenBounds = null,
        string? copyText = null,
        string? linkText = null,
        string? linkUrl = null,
        string? commandIntro = null,
        bool plainTitleBar = false)
    {
        await ShowDetailedAsync(
            owner,
            title,
            message,
            confirmText,
            cancelText: null,
            optionText: null,
            optionChecked: false,
            optionDetail: null,
            placement,
            launcher,
            launcherScreenBounds,
            copyText,
            linkText,
            linkUrl,
            commandIntro,
            plainTitleBar);
    }

    public static async Task<bool> ShowUntilDoneAsync(
        Window owner,
        string title,
        string message,
        string doneText,
        string? copyText,
        Func<Task<ConfirmRefresh>> refresh,
        PixelRect? launcherScreenBounds = null,
        string? linkText = null,
        string? linkUrl = null,
        string? commandIntro = null,
        bool plainTitleBar = false,
        string? dismissText = null)
    {
        var dialog = new ConfirmDialog(
            title,
            message,
            doneText,
            cancelText: dismissText,
            optionText: null,
            optionChecked: false,
            optionDetail: null,
            copyText,
            linkText,
            linkUrl,
            commandIntro,
            plainTitleBar);
        dialog._stayUntilDone = async () =>
        {
            var next = await refresh();
            if (next.Done)
            {
                return true;
            }

            dialog.ApplyBody(next.Message, next.CopyText, next.LinkText, next.LinkUrl, next.CommandIntro);
            dialog.ApplyThemeBrushes();
            dialog.FitToScreen();
            return false;
        };
        var result = await DialogPlacementHelper.ShowAsync<ConfirmDialogResult?>(
            dialog,
            owner,
            DialogPlacementMode.NearLauncher,
            launcher: null,
            launcherScreenBounds);
        return result?.Confirmed == true;
    }

    public static async Task<bool> ShowAsync(
        Window owner,
        string title,
        string message,
        string confirmText,
        string? cancelText,
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null,
        PixelRect? launcherScreenBounds = null)
    {
        var result = await ShowDetailedAsync(
            owner,
            title,
            message,
            confirmText,
            cancelText,
            optionText: null,
            optionChecked: false,
            optionDetail: null,
            placement,
            launcher,
            launcherScreenBounds);
        return result.Confirmed;
    }

    public static async Task<ConfirmDialogResult> ShowWithOptionAsync(
        Window owner,
        string title,
        string message,
        string confirmText,
        string? cancelText,
        string optionText,
        bool optionChecked = false,
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null,
        PixelRect? launcherScreenBounds = null,
        string? optionDetail = null)
    {
        return await ShowDetailedAsync(
            owner,
            title,
            message,
            confirmText,
            cancelText,
            optionText,
            optionChecked,
            optionDetail,
            placement,
            launcher,
            launcherScreenBounds);
    }

    private static async Task<ConfirmDialogResult> ShowDetailedAsync(
        Window owner,
        string title,
        string message,
        string confirmText,
        string? cancelText,
        string? optionText,
        bool optionChecked,
        string? optionDetail,
        DialogPlacementMode placement,
        Control? launcher,
        PixelRect? launcherScreenBounds,
        string? copyText = null,
        string? linkText = null,
        string? linkUrl = null,
        string? commandIntro = null,
        bool plainTitleBar = false)
    {
        var dialog = new ConfirmDialog(
            title,
            message,
            confirmText,
            cancelText,
            optionText,
            optionChecked,
            optionDetail,
            copyText,
            linkText,
            linkUrl,
            commandIntro,
            plainTitleBar);
        var result = await DialogPlacementHelper.ShowAsync<ConfirmDialogResult?>(
            dialog,
            owner,
            placement,
            launcher,
            launcherScreenBounds);
        return result ?? new ConfirmDialogResult(Confirmed: false, OptionChecked: false);
    }
}
