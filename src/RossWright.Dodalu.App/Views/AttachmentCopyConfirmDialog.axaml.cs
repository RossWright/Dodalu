using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Views;

public sealed record AttachmentCopyConfirmResult(bool Confirmed);

public sealed partial class AttachmentCopyConfirmDialog : Window
{
    private readonly Border _dialogRoot;
    private readonly TextBlock _messageText;
    private readonly StackPanel _filesHost;
    private AttachmentCopyConfirmResult _result = new(false);

    public AttachmentCopyConfirmDialog()
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _messageText = this.FindControl<TextBlock>("MessageText")!;
        _filesHost = this.FindControl<StackPanel>("FilesHost")!;
        var cancel = this.FindControl<Button>("CancelButton")!;
        var save = this.FindControl<Button>("SaveButton")!;
        cancel.Click += (_, _) =>
        {
            _result = new AttachmentCopyConfirmResult(false);
            Close(_result);
        };
        save.Click += (_, _) =>
        {
            _result = new AttachmentCopyConfirmResult(true);
            Close(_result);
        };
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    private AttachmentCopyConfirmDialog(
        string projectRoot,
        IReadOnlyList<AttachmentCopySizing.Entry> entries)
        : this()
    {
        var total = entries.Sum(e => e.Bytes);
        var totalLabel = AttachmentCopySizing.FormatMegabytes(total);
        var projectLabel = ProjectPathDisplay.Format(projectRoot);
        var thisThese = entries.Count == 1 ? "this" : "these";
        var fileFiles = entries.Count == 1 ? "file" : "files";
        _messageText.Text =
            $"Save a {totalLabel} copy of {thisThese} {fileFiles} to {projectLabel}?";

        foreach (var entry in entries)
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Margin = new Thickness(0, 0, 0, 4)
            };
            row.Children.Add(new TextBlock
            {
                Text = entry.DisplayName,
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });
            var size = new TextBlock
            {
                Text = AttachmentCopySizing.FormatMegabytes(entry.Bytes),
                Opacity = 0.75,
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Grid.SetColumn(size, 1);
            row.Children.Add(size);
            _filesHost.Children.Add(row);
        }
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

    public static async Task<AttachmentCopyConfirmResult> ShowAsync(
        Window owner,
        string projectRoot,
        IReadOnlyList<AttachmentCopySizing.Entry> entries,
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null)
    {
        if (entries.Count == 0)
        {
            return new AttachmentCopyConfirmResult(true);
        }

        var dialog = new AttachmentCopyConfirmDialog(projectRoot, entries);
        var result = await DialogPlacementHelper.ShowAsync<AttachmentCopyConfirmResult?>(
            dialog,
            owner,
            placement,
            launcher);
        return result ?? new AttachmentCopyConfirmResult(false);
    }
}
