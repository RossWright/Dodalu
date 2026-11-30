using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RossWright.Dodalu.App.Views;

public sealed partial class BoardNameDialog : UserControl
{
    private readonly Border _dialogRoot;
    private readonly TextBox _nameBox;
    private readonly Button _createButton;
    private readonly Button _cancelButton;
    private LightDismissPopupSession<string?>? _session;

    public BoardNameDialog()
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _nameBox = this.FindControl<TextBox>("NameBox")!;
        _createButton = this.FindControl<Button>("CreateButton")!;
        _cancelButton = this.FindControl<Button>("CancelButton")!;

        _createButton.Click += (_, _) => TryComplete();
        _cancelButton.Click += (_, _) => _session?.Complete(null);
        _nameBox.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                args.Handled = true;
                TryComplete();
            }
        };

        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void TryComplete()
    {
        var name = _nameBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            _nameBox.Focus();
            return;
        }

        _session?.Complete(name);
    }

    private void ApplyTheme()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        _dialogRoot.Background = new SolidColorBrush(Color.Parse(dark ? "#222832" : "#ffffff"));
        _dialogRoot.BorderBrush = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#d8dee8"));
    }

    public static async Task<string?> ShowAsync(Window owner, Control? launcher)
    {
        var dialog = new BoardNameDialog();
        var session = LightDismissPopupHelper.ShowNearAsync<string?>(
            owner,
            launcher,
            dialog,
            dismissResult: null,
            minWidth: 360,
            minHeight: 160);
        dialog._session = session;
        Dispatcher.UIThread.Post(
            () =>
            {
                dialog._nameBox.Focus();
                dialog._nameBox.SelectAll();
            },
            DispatcherPriority.Input);
        return await session.Task;
    }
}
