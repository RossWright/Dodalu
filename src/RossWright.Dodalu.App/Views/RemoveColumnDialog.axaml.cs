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

public sealed partial class RemoveColumnDialog : Window
{
    private readonly Border _dialogRoot;
    private readonly TextBlock _messageText;
    private readonly RadioButton _moveCardsOption;
    private readonly RadioButton _archiveCardsOption;
    private readonly ComboBox _targetColumnBox;
    private readonly IReadOnlyList<StageDefinition> _targets;
    private readonly bool _useCardArchive;

    public RemoveColumnDialog()
        : this("Stage", [], useCardArchive: true)
    {
    }

    private RemoveColumnDialog(
        string itemTitle,
        IReadOnlyList<StageDefinition> targets,
        bool useCardArchive,
        string? windowTitle = null,
        string? message = null,
        string? moveOptionContent = null,
        string? confirmContent = null)
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _messageText = this.FindControl<TextBlock>("MessageText")!;
        _moveCardsOption = this.FindControl<RadioButton>("MoveCardsOption")!;
        _archiveCardsOption = this.FindControl<RadioButton>("ArchiveCardsOption")!;
        _targetColumnBox = this.FindControl<ComboBox>("TargetColumnBox")!;
        _targets = targets;
        _useCardArchive = useCardArchive;

        Title = windowTitle ?? "Remove stage";
        this.FindControl<Button>("ConfirmButton")!.Content = confirmContent ?? "Remove";
        _archiveCardsOption.Content = useCardArchive ? "Archive Cards" : "Delete Cards";
        _moveCardsOption.Content = moveOptionContent ?? "Move Cards to Another Stage";
        _messageText.Text = message
            ?? $"“{BoardColorPalette.DisplayStageTitle(itemTitle)}” contains cards. Choose what to do with them before removing the stage.";

        _targetColumnBox.ItemsSource = targets;
        _targetColumnBox.SelectedIndex = targets.Count > 0 ? 0 : -1;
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
        _archiveCardsOption.IsCheckedChanged += (_, _) => SyncEnabled();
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
        if (_archiveCardsOption.IsChecked == true)
        {
            Close(new RemoveColumnResult(
                _useCardArchive
                    ? RemoveColumnDisposition.ArchiveCards
                    : RemoveColumnDisposition.DeleteCards,
                TargetStageId: null));
            return;
        }

        if (_targetColumnBox.SelectedItem is not StageDefinition target)
        {
            return;
        }

        Close(new RemoveColumnResult(RemoveColumnDisposition.MoveCards, target.Id));
    }

    private void ApplyTheme()
    {
        var surface = new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));
        Background = surface;
        _dialogRoot.Background = surface;
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    public static async Task<RemoveColumnResult?> ShowAsync(
        Window owner,
        string itemTitle,
        IReadOnlyList<StageDefinition> otherColumns,
        bool useCardArchive = true,
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null,
        string? windowTitle = null,
        string? message = null,
        string? moveOptionContent = null,
        string? confirmContent = null)
    {
        var dialog = new RemoveColumnDialog(
            itemTitle,
            otherColumns,
            useCardArchive,
            windowTitle,
            message,
            moveOptionContent,
            confirmContent);
        return await DialogPlacementHelper.ShowAsync<RemoveColumnResult?>(dialog, owner, placement, launcher);
    }
}

public enum RemoveColumnDisposition
{
    MoveCards,
    ArchiveCards,
    DeleteCards
}

public sealed record RemoveColumnResult(RemoveColumnDisposition Disposition, string? TargetStageId);
