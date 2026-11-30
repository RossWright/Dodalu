using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class ColumnEditDialog : UserControl
{
    private const int PersistDebounceMs = 280;

    private readonly Border _dialogRoot;
    private readonly TextBox _titleBox;
    private readonly ComboBox _widthBox;
    private readonly ColorSwatchPicker _colorPicker;
    private readonly Button _deleteButton;
    private readonly Func<ColumnLiveEditPatch, Task>? _persistAsync;
    private readonly Action<string>? _previewColor;
    private readonly SemaphoreSlim _persistGate = new(1, 1);
    private LightDismissPopupSession<bool>? _session;
    private CancellationTokenSource? _persistCts;
    private bool _suppressPersist;
    private string? _lastPersistedSignature;

    public ColumnEditDialog()
        : this(
            title: null,
            color: null,
            width: StageDefinition.MinWidth,
            allowDelete: false,
            persistAsync: null,
            previewColor: null)
    {
    }

    private ColumnEditDialog(
        string? title,
        string? color,
        int width,
        bool allowDelete,
        Func<ColumnLiveEditPatch, Task>? persistAsync,
        Action<string>? previewColor)
    {
        _persistAsync = persistAsync;
        _previewColor = previewColor;
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _titleBox = this.FindControl<TextBox>("TitleBox")!;
        _widthBox = this.FindControl<ComboBox>("WidthBox")!;
        _colorPicker = this.FindControl<ColorSwatchPicker>("ColorPicker")!;
        _deleteButton = this.FindControl<Button>("DeleteButton")!;
        ConfigureTrashButton(_deleteButton, "Delete stage");

        _suppressPersist = true;
        _titleBox.Text = title ?? "";
        PopulateWidthOptions(width);
        if (!string.IsNullOrWhiteSpace(color))
        {
            _colorPicker.SelectedColor = color;
        }

        _deleteButton.IsVisible = allowDelete;
        _lastPersistedSignature = BuildSignature();
        _suppressPersist = false;

        _deleteButton.Click += (_, _) => _session?.Complete(true);
        _titleBox.TextChanged += (_, _) => SchedulePersist();
        _widthBox.SelectionChanged += (_, _) => SchedulePersist(immediate: true);
        _colorPicker.LiveColorPreview = hex => _previewColor?.Invoke(hex);
        _colorPicker.SelectedColorChanged += (_, _) => SchedulePersist(immediate: true);
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void PopulateWidthOptions(int selectedWidth)
    {
        var normalized = DodaluBoardRules.NormalizeStageWidth(selectedWidth);
        _widthBox.Items.Clear();
        for (var width = StageDefinition.MinWidth; width <= StageDefinition.MaxWidth; width++)
        {
            _widthBox.Items.Add(new WidthOption(width, width == 1 ? "1 card wide" : $"{width} cards wide"));
        }

        _widthBox.SelectedIndex = normalized - StageDefinition.MinWidth;
    }

    private int SelectedWidth()
    {
        return _widthBox.SelectedItem is WidthOption option
            ? option.Width
            : StageDefinition.MinWidth;
    }

    private void FocusTitleBox()
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                _titleBox.Focus();
                _titleBox.SelectAll();
            },
            DispatcherPriority.Input);
    }

    private void ApplyTheme()
    {
        var surface = new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));
        var border = new SolidColorBrush(Color.Parse(IsDark ? "#566173" : "#d8dee8"));
        _dialogRoot.Background = surface;
        _dialogRoot.BorderBrush = border;
        if (_deleteButton.Content is PathIcon icon)
        {
            icon.Foreground = PrimaryBrush();
        }
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private IBrush PrimaryBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#f7f9fc" : "#18202b"));

    private void ConfigureTrashButton(Button button, string tooltip)
    {
        button.Content = new PathIcon
        {
            Data = Geometry.Parse(TrashIconPath),
            Width = 16,
            Height = 16,
            Foreground = PrimaryBrush(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(button, tooltip);
    }

    private void SchedulePersist(bool immediate = false)
    {
        if (_suppressPersist || _persistAsync is null)
        {
            return;
        }

        _persistCts?.Cancel();
        _persistCts?.Dispose();
        _persistCts = new CancellationTokenSource();
        var token = _persistCts.Token;
        _ = PersistDebouncedAsync(immediate, token);
    }

    private async Task PersistDebouncedAsync(bool immediate, CancellationToken token)
    {
        try
        {
            if (!immediate)
            {
                await Task.Delay(PersistDebounceMs, token);
            }

            await PersistAsync();
        }
        catch (OperationCanceledException)
        {
            // Newer edit superseded this persist.
        }
    }

    private async Task PersistAsync()
    {
        if (_persistAsync is null)
        {
            return;
        }

        await _persistGate.WaitAsync();
        try
        {
            var title = _titleBox.Text?.Trim() ?? "";
            var color = _colorPicker.SelectedColor;
            var width = SelectedWidth();
            var signature = BuildSignature(title, color, width);
            if (string.Equals(signature, _lastPersistedSignature, StringComparison.Ordinal))
            {
                return;
            }

            await _persistAsync(new ColumnLiveEditPatch(title, color, width));
            _lastPersistedSignature = signature;
        }
        finally
        {
            _persistGate.Release();
        }
    }

    private async Task FlushPersistAsync()
    {
        _persistCts?.Cancel();
        _persistCts?.Dispose();
        _persistCts = null;
        await PersistAsync();
    }

    private string BuildSignature() =>
        BuildSignature(_titleBox.Text?.Trim() ?? "", _colorPicker.SelectedColor, SelectedWidth());

    private static string BuildSignature(string title, string color, int width) =>
        $"{title}\u001e{color}\u001e{width}";

    /// <summary>
    /// Opens a live-edit popup. Returns <c>true</c> when Delete was chosen; otherwise dismissed.
    /// </summary>
    public static async Task<bool> ShowLiveAsync(
        Window owner,
        string? title,
        string? color,
        int width,
        Control? launcher,
        Func<ColumnLiveEditPatch, Task> persistAsync,
        Action<string>? previewColor = null,
        bool allowDelete = true)
    {
        var dialog = new ColumnEditDialog(
            title,
            color,
            width,
            allowDelete,
            persistAsync,
            previewColor);
        var session = LightDismissPopupHelper.ShowNearAsync(
            owner,
            launcher,
            dialog,
            dismissResult: false,
            minWidth: 380,
            minHeight: 420);
        dialog._session = session;
        dialog.FocusTitleBox();
        var deleted = await session.Task;
        if (!deleted)
        {
            await dialog.FlushPersistAsync();
        }

        return deleted;
    }

    private const string TrashIconPath =
        "M6 19 C6 20.1 6.9 21 8 21 H16 C17.1 21 18 20.1 18 19 V7 H6 V19 Z M19 4 H15.5 L14.5 3 H9.5 L8.5 4 H5 V6 H19 V4 Z";

    private sealed record WidthOption(int Width, string Label)
    {
        public override string ToString() => Label;
    }
}

public sealed record ColumnLiveEditPatch(string Title, string BackgroundColor, int Width);
