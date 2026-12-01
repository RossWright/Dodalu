using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Views;

public sealed record ConfirmDialogResult(bool Confirmed, bool OptionChecked);

public sealed partial class ConfirmDialog : Window
{
    private readonly Border _dialogRoot;
    private readonly TextBlock _messageText;
    private readonly Border _copyPanel;
    private readonly TextBlock _copyCommandText;
    private readonly Button _copyCommandButton;
    private readonly global::Avalonia.Controls.Shapes.Path _copyCommandIcon;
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
        _copyPanel = this.FindControl<Border>("CopyPanel")!;
        _copyCommandText = this.FindControl<TextBlock>("CopyCommandText")!;
        _copyCommandButton = this.FindControl<Button>("CopyCommandButton")!;
        _copyCommandIcon = this.FindControl<global::Avalonia.Controls.Shapes.Path>("CopyCommandIcon")!;
        _optionPanel = this.FindControl<StackPanel>("OptionPanel")!;
        _optionCheckBox = this.FindControl<CheckBox>("OptionCheckBox")!;
        _optionDetailText = this.FindControl<TextBlock>("OptionDetailText")!;
        _confirmButton = this.FindControl<Button>("ConfirmButton")!;
        _cancelButton = this.FindControl<Button>("CancelButton")!;

        _confirmButton.Click += (_, _) => Close(BuildResult(confirmed: true));
        _cancelButton.Click += (_, _) => Close(BuildResult(confirmed: false));
        _copyCommandButton.Click += async (_, _) => await CopyCommandAsync();
        ActualThemeVariantChanged += (_, _) => ApplyThemeBrushes();
        ApplyThemeBrushes();
    }

    private ConfirmDialog(
        string title,
        string message,
        string confirmText,
        string? cancelText,
        string? optionText,
        bool optionChecked,
        string? optionDetail,
        string? copyText)
        : this()
    {
        Title = title;
        _messageText.Text = message;
        if (!string.IsNullOrWhiteSpace(copyText))
        {
            _copyCommandText.Text = copyText.Trim();
            _copyPanel.IsVisible = true;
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
        _copyPanel.Background = CopyPanelBrush();
        _copyCommandText.Foreground = MutedBrush();
        _copyCommandIcon.Fill = MutedBrush();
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

    private IBrush CopyPanelBrush()
    {
        return new SolidColorBrush(Color.Parse(IsDark ? "#1a2028" : "#f3f5f7"));
    }

    private async Task CopyCommandAsync()
    {
        var text = _copyCommandText.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        IClipboard? clipboard = Clipboard;
        if (clipboard is null)
        {
            return;
        }

        await clipboard.SetTextAsync(text);
        ToolTip.SetTip(_copyCommandButton, "Copied");
    }

    public static async Task ShowMessageAsync(
        Window owner,
        string title,
        string message,
        string confirmText = "OK",
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null,
        PixelRect? launcherScreenBounds = null,
        string? copyText = null)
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
            copyText);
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
        string? copyText = null)
    {
        var dialog = new ConfirmDialog(
            title,
            message,
            confirmText,
            cancelText,
            optionText,
            optionChecked,
            optionDetail,
            copyText);
        var result = await DialogPlacementHelper.ShowAsync<ConfirmDialogResult?>(
            dialog,
            owner,
            placement,
            launcher,
            launcherScreenBounds);
        return result ?? new ConfirmDialogResult(Confirmed: false, OptionChecked: false);
    }
}
