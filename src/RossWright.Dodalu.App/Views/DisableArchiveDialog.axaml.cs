using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class DisableArchiveDialog : Window
{
    private readonly Border _dialogRoot;
    private readonly TextBlock _messageText;
    private readonly RadioButton _moveCardsOption;
    private readonly RadioButton _deleteCardsOption;
    private readonly ComboBox _targetColumnBox;

    public DisableArchiveDialog()
        : this(0, [])
    {
    }

    private DisableArchiveDialog(int archivedCount, IReadOnlyList<StageDefinition> columns)
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _messageText = this.FindControl<TextBlock>("MessageText")!;
        _moveCardsOption = this.FindControl<RadioButton>("MoveCardsOption")!;
        _deleteCardsOption = this.FindControl<RadioButton>("DeleteCardsOption")!;
        _targetColumnBox = this.FindControl<ComboBox>("TargetColumnBox")!;

        var countLabel = archivedCount == 1 ? "1 archived card" : $"{archivedCount} archived cards";
        _messageText.Text =
            $"Turning off Use Card Archive requires deciding what to do with {countLabel}.";

        _targetColumnBox.ItemsSource = columns;
        _targetColumnBox.SelectedIndex = columns.Count > 0 ? 0 : -1;
        _targetColumnBox.ItemTemplate = new FuncDataTemplate<StageDefinition>((stage, _) =>
        {
            return new Border
            {
                Background = BoardColorPalette.BrushOrFallback(stage.BackgroundColor, "#2b3340"),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 6),
                Child = new TextBlock
                {
                    Text = BoardColorPalette.DisplayStageTitle(stage.Title),
                    Foreground = new SolidColorBrush(Colors.White),
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }, supportsRecycling: true);

        void SyncEnabled()
        {
            _targetColumnBox.IsEnabled = _moveCardsOption.IsChecked == true;
        }

        _moveCardsOption.IsCheckedChanged += (_, _) => SyncEnabled();
        _deleteCardsOption.IsCheckedChanged += (_, _) => SyncEnabled();
        SyncEnabled();

        this.FindControl<Button>("ConfirmButton")!.Click += (_, _) => TryConfirm();
        this.FindControl<Button>("CancelButton")!.Click += (_, _) => Close(null);
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void TryConfirm()
    {
        if (_deleteCardsOption.IsChecked == true)
        {
            Close(new DisableArchiveResult(DisableArchiveDisposition.DeleteForever, TargetStageId: null));
            return;
        }

        if (_targetColumnBox.SelectedItem is not StageDefinition target)
        {
            return;
        }

        Close(new DisableArchiveResult(DisableArchiveDisposition.MoveToColumn, target.Id));
    }

    private void ApplyTheme()
    {
        var surface = new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));
        Background = surface;
        _dialogRoot.Background = surface;
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    public static async Task<DisableArchiveResult?> ShowAsync(
        Window owner,
        int archivedCount,
        IReadOnlyList<StageDefinition> columns,
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null)
    {
        var dialog = new DisableArchiveDialog(archivedCount, columns);
        return await DialogPlacementHelper.ShowAsync<DisableArchiveResult?>(dialog, owner, placement, launcher);
    }
}

public enum DisableArchiveDisposition
{
    MoveToColumn,
    DeleteForever
}

public sealed record DisableArchiveResult(DisableArchiveDisposition Disposition, string? TargetStageId);
