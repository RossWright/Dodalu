using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class SaveBoardTemplateDialog : UserControl
{
    private readonly Border _dialogRoot;
    private readonly TextBox _nameBox;
    private readonly CheckBox _structureCheck;
    private readonly CheckBox _starterCardsCheck;
    private readonly CheckBox _lookCheck;
    private readonly Button _saveButton;
    private readonly Button _cancelButton;
    private LightDismissPopupSession<BoardTemplateSaveOptions?>? _session;

    public SaveBoardTemplateDialog()
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _nameBox = this.FindControl<TextBox>("NameBox")!;
        _structureCheck = this.FindControl<CheckBox>("StructureCheck")!;
        _starterCardsCheck = this.FindControl<CheckBox>("StarterCardsCheck")!;
        _lookCheck = this.FindControl<CheckBox>("LookCheck")!;
        _saveButton = this.FindControl<Button>("SaveButton")!;
        _cancelButton = this.FindControl<Button>("CancelButton")!;

        _structureCheck.IsCheckedChanged += (_, _) => SyncStarterEnabled();
        _saveButton.Click += (_, _) => TryComplete();
        _cancelButton.Click += (_, _) => _session?.Complete(null);
        SyncStarterEnabled();
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void SyncStarterEnabled()
    {
        var structure = _structureCheck.IsChecked == true;
        _starterCardsCheck.IsEnabled = structure;
        if (!structure)
        {
            _starterCardsCheck.IsChecked = false;
        }
    }

    private void TryComplete()
    {
        var name = _nameBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name))
        {
            _nameBox.Focus();
            return;
        }

        var structure = _structureCheck.IsChecked == true;
        var look = _lookCheck.IsChecked == true;
        if (!structure && !look)
        {
            return;
        }

        _session?.Complete(new BoardTemplateSaveOptions
        {
            Name = name,
            IncludeStructure = structure,
            IncludeStarterCards = structure && _starterCardsCheck.IsChecked == true,
            IncludeLook = look
        });
    }

    private void ApplyTheme()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        _dialogRoot.Background = new SolidColorBrush(Color.Parse(dark ? "#222832" : "#ffffff"));
        _dialogRoot.BorderBrush = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#d8dee8"));
    }

    public static async Task<BoardTemplateSaveOptions?> ShowAsync(
        Window owner,
        Control? launcher,
        string? suggestedName = null)
    {
        var dialog = new SaveBoardTemplateDialog();
        if (!string.IsNullOrWhiteSpace(suggestedName))
        {
            dialog._nameBox.Text = suggestedName.Trim();
        }

        var session = LightDismissPopupHelper.ShowNearAsync<BoardTemplateSaveOptions?>(
            owner,
            launcher,
            dialog,
            dismissResult: null,
            minWidth: 400,
            minHeight: 220);
        dialog._session = session;
        dialog._nameBox.Focus();
        return await session.Task;
    }
}
