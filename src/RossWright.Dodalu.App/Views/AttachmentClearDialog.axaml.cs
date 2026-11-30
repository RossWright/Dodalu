using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Views;

public enum AttachmentClearChoice
{
    Cancel,
    Dissociate,
    DeleteFile
}

public sealed partial class AttachmentClearDialog : Window
{
    private readonly Border _dialogRoot;
    private readonly TextBlock _messageText;

    public AttachmentClearDialog()
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _messageText = this.FindControl<TextBlock>("MessageText")!;
        var cancel = this.FindControl<Button>("CancelButton")!;
        var dissociate = this.FindControl<Button>("DissociateButton")!;
        var delete = this.FindControl<Button>("DeleteButton")!;
        cancel.Click += (_, _) => Close(AttachmentClearChoice.Cancel);
        dissociate.Click += (_, _) => Close(AttachmentClearChoice.Dissociate);
        delete.Click += (_, _) => Close(AttachmentClearChoice.DeleteFile);
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    private AttachmentClearDialog(string fileLabel, bool fromPaste)
        : this()
    {
        var pasteNote = fromPaste
            ? " This file was pasted into the project (for example a screenshot)."
            : "";
        _messageText.Text =
            $"Remove attachment “{fileLabel}” from this card?{pasteNote}\n\n"
            + "Delete file removes the copy from disk. Remove link keeps the file and only clears it from the card.";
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

    public static async Task<AttachmentClearChoice> ShowAsync(
        Window owner,
        string fileLabel,
        bool fromPaste,
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null)
    {
        var dialog = new AttachmentClearDialog(fileLabel, fromPaste);
        var result = await DialogPlacementHelper.ShowAsync<AttachmentClearChoice?>(
            dialog,
            owner,
            placement,
            launcher);
        return result ?? AttachmentClearChoice.Cancel;
    }
}
