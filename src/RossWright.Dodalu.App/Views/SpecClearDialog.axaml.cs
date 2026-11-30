using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Views;

public enum SpecClearChoice
{
    Cancel,
    Dissociate,
    DeleteFile
}

public sealed partial class SpecClearDialog : Window
{
    private readonly Border _dialogRoot;
    private readonly TextBlock _messageText;

    public SpecClearDialog()
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _messageText = this.FindControl<TextBlock>("MessageText")!;
        var cancel = this.FindControl<Button>("CancelButton")!;
        var dissociate = this.FindControl<Button>("DissociateButton")!;
        var delete = this.FindControl<Button>("DeleteButton")!;
        cancel.Click += (_, _) => Close(SpecClearChoice.Cancel);
        dissociate.Click += (_, _) => Close(SpecClearChoice.Dissociate);
        delete.Click += (_, _) => Close(SpecClearChoice.DeleteFile);
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    private SpecClearDialog(string documentLabel)
        : this()
    {
        _messageText.Text =
            $"Remove the spec document “{documentLabel}” from this card?\n\n"
            + "Delete file removes the Markdown from disk. Remove link keeps the file and only clears the card’s Spec field.";
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void ApplyTheme()
    {
        var surface = new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));
        Background = surface;
        _dialogRoot.Background = surface;
        _messageText.Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#b8c0cc" : "#3d4754"));
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    public static async Task<SpecClearChoice> ShowAsync(
        Window owner,
        string documentLabel,
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null)
    {
        var dialog = new SpecClearDialog(documentLabel);
        var result = await DialogPlacementHelper.ShowAsync<SpecClearChoice?>(
            dialog,
            owner,
            placement,
            launcher);
        return result ?? SpecClearChoice.Cancel;
    }
}
