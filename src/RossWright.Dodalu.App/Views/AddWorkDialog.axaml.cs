using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed record AddWorkDialogResult(string Date, string? Time, decimal Spent, decimal Remaining);

/// <summary>Outcome of Add/Edit work soft-modal (click-away or Enter saves when valid).</summary>
public sealed record AddWorkDialogClose(AddWorkDialogResult? Saved, bool Deleted)
{
    public static AddWorkDialogClose Cancelled { get; } = new(null, Deleted: false);
    public static AddWorkDialogClose DeleteRequested { get; } = new(null, Deleted: true);
    public static AddWorkDialogClose Save(AddWorkDialogResult result) => new(result, Deleted: false);
}

public sealed partial class AddWorkDialog : UserControl
{
    private const string TrashIconPath =
        "M6 19 C6 20.1 6.9 21 8 21 H16 C17.1 21 18 20.1 18 19 V7 H6 V19 Z M19 4 H15.5 L14.5 3 H9.5 L8.5 4 H5 V6 H19 V4 Z";

    private readonly Border _dialogRoot;
    private readonly TextBlock _titleText;
    private readonly Button _deleteButton;
    private readonly TextBox _dateBox;
    private readonly TextBox _timeBox;
    private readonly TextBox _spentBox;
    private readonly TextBox _remainingBox;
    private readonly decimal _previousRemaining;
    private LightDismissPopupSession<AddWorkDialogClose>? _session;

    public AddWorkDialog()
        : this(previousRemaining: 0, existing: null, isEdit: false)
    {
    }

    private AddWorkDialog(decimal previousRemaining, WorkEntry? existing, bool isEdit)
    {
        _previousRemaining = previousRemaining;
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _titleText = this.FindControl<TextBlock>("TitleText")!;
        _deleteButton = this.FindControl<Button>("DeleteButton")!;
        _dateBox = this.FindControl<TextBox>("DateBox")!;
        _timeBox = this.FindControl<TextBox>("TimeBox")!;
        _spentBox = this.FindControl<TextBox>("SpentBox")!;
        _remainingBox = this.FindControl<TextBox>("RemainingBox")!;

        _titleText.Text = isEdit ? "Edit work" : "Add work";
        _deleteButton.IsVisible = isEdit;
        if (isEdit)
        {
            _deleteButton.Content = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(TrashIconPath),
                Width = 14,
                Height = 14,
                Stretch = Stretch.Uniform,
                Fill = Brushes.Gray
            };
            _deleteButton.Click += (_, _) => _session?.Complete(AddWorkDialogClose.DeleteRequested);
        }

        if (existing is not null)
        {
            _dateBox.Text = existing.Date;
            _timeBox.Text = existing.Time ?? "";
            _spentBox.Text = EffortFormat.FormatDisplay(existing.Spent);
            _remainingBox.Text = EffortFormat.FormatDisplay(existing.Remaining);
        }
        else
        {
            var now = DateTime.Now;
            _dateBox.Text = CardWorkRules.FormatDate(DateOnly.FromDateTime(now));
            _timeBox.Text = CardWorkRules.FormatTime(TimeOnly.FromDateTime(now));
            _spentBox.Text = "";
            _remainingBox.Text = "";
        }

        _spentBox.KeyDown += OnFieldKeyDown;
        _remainingBox.KeyDown += OnFieldKeyDown;
        _dateBox.KeyDown += OnFieldKeyDown;
        _timeBox.KeyDown += OnFieldKeyDown;
        _spentBox.LostFocus += (_, _) => TryAutofillRemaining();
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void TryAutofillRemaining()
    {
        if (!string.IsNullOrWhiteSpace(_remainingBox.Text))
        {
            return;
        }

        if (!EffortFormat.TryParse(_spentBox.Text, out var spent))
        {
            return;
        }

        var remaining = CardWorkRules.AutofillRemaining(_previousRemaining, spent);
        _remainingBox.Text = EffortFormat.FormatDisplay(remaining);
    }

    private void OnFieldKeyDown(object? sender, KeyEventArgs args)
    {
        if (args.Key == Key.Tab && ReferenceEquals(sender, _spentBox))
        {
            TryAutofillRemaining();
            return;
        }

        if (args.Key != Key.Enter)
        {
            return;
        }

        args.Handled = true;
        var result = TryBuildResult();
        if (result is not null)
        {
            _session?.Complete(AddWorkDialogClose.Save(result));
        }
    }

    private AddWorkDialogResult? TryBuildResult()
    {
        TryAutofillRemaining();

        var dateText = _dateBox.Text?.Trim() ?? "";
        if (!CardWorkRules.TryParseDate(dateText, out var date))
        {
            return null;
        }

        string? time = null;
        var timeText = _timeBox.Text?.Trim();
        if (!string.IsNullOrWhiteSpace(timeText))
        {
            if (!CardWorkRules.TryParseTime(timeText, out var parsedTime))
            {
                return null;
            }

            time = CardWorkRules.FormatTime(parsedTime);
        }

        if (!EffortFormat.TryParse(_spentBox.Text, out var spent))
        {
            return null;
        }

        decimal remaining;
        if (string.IsNullOrWhiteSpace(_remainingBox.Text))
        {
            remaining = CardWorkRules.AutofillRemaining(_previousRemaining, spent);
        }
        else if (!EffortFormat.TryParse(_remainingBox.Text, out remaining))
        {
            return null;
        }

        return new AddWorkDialogResult(
            CardWorkRules.FormatDate(date),
            time,
            spent,
            remaining);
    }

    private AddWorkDialogClose ResolveDismiss()
    {
        var result = TryBuildResult();
        return result is null ? AddWorkDialogClose.Cancelled : AddWorkDialogClose.Save(result);
    }

    private void ApplyTheme()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        _dialogRoot.Background = new SolidColorBrush(Color.Parse(dark ? "#222832" : "#ffffff"));
        _dialogRoot.BorderBrush = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#d8dee8"));
        if (_deleteButton.Content is Avalonia.Controls.Shapes.Path path)
        {
            path.Fill = new SolidColorBrush(Color.Parse(dark ? "#a8b1bf" : "#667085"));
        }
    }

    private void FocusSpentBox()
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                _spentBox.Focus();
                _spentBox.SelectAll();
            },
            DispatcherPriority.Input);
    }

    public static async Task<AddWorkDialogClose> ShowAsync(
        Window owner,
        Control? launcher,
        decimal previousRemaining,
        WorkEntry? existing = null)
    {
        var dialog = new AddWorkDialog(previousRemaining, existing, isEdit: existing is not null);
        var session = LightDismissPopupHelper.ShowNearAsync(
            owner,
            launcher,
            dialog,
            resolveDismissResult: dialog.ResolveDismiss,
            minWidth: 300,
            minHeight: 160);
        dialog._session = session;
        dialog.FocusSpentBox();
        return await session.Task;
    }
}
