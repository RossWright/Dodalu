using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using RossWright.Dodalu.App.Services;

namespace RossWright.Dodalu.App.Views;

public sealed partial class AgentClientPickerDialog : Window
{
    private readonly Dictionary<McpClientKind, CheckBox> _boxes = new();
    private readonly StackPanel _clientsPanel;
    private readonly TextBlock _titleText;
    private readonly TextBlock _messageText;

    public AgentClientPickerDialog()
    {
        InitializeComponent();
        _clientsPanel = this.FindControl<StackPanel>("ClientsPanel")!;
        _titleText = this.FindControl<TextBlock>("TitleText")!;
        _messageText = this.FindControl<TextBlock>("MessageText")!;
        var close = this.FindControl<Button>("CloseButton")!;
        close.Content = new PathIcon
        {
            Data = Geometry.Parse(
                "M19 6.41 L17.59 5 L12 10.59 L6.41 5 L5 6.41 L10.59 12 L5 17.59 L6.41 19 L12 13.41 L17.59 19 L19 17.59 L13.41 12 Z"),
            Width = 12,
            Height = 12
        };
        ToolTip.SetTip(close, "Dismiss");
        close.Click += (_, _) =>
            Close(new AgentClientPickerResult(AgentClientPickerOutcome.Dismissed, []));
        this.FindControl<Button>("InstallButton")!.Click += (_, _) =>
            Close(new AgentClientPickerResult(AgentClientPickerOutcome.Install, GetSelected()));
    }

    private AgentClientPickerDialog(
        string title,
        string message,
        IReadOnlyList<AgentClientOption> options)
        : this()
    {
        Title = title;
        _titleText.Text = title;
        SetMessageWithAgentsHint(message);

        foreach (var option in options)
        {
            var box = new CheckBox
            {
                Content = option.Label,
                IsChecked = option.IsSelected,
                IsEnabled = option.IsEnabled
            };
            _boxes[option.Kind] = box;
            _clientsPanel.Children.Add(box);
        }
    }

    private void SetMessageWithAgentsHint(string message)
    {
        var body = message.Trim();
        var inlines = _messageText.Inlines!;
        inlines.Clear();
        inlines.Add(new Run($"{body} You can change this later by clicking "));
        inlines.Add(new InlineUIContainer
        {
            Child = CreateAgentsIcon(16),
            BaselineAlignment = BaselineAlignment.Center
        });
        inlines.Add(new Run(" in the toolbar."));
    }

    private Control CreateAgentsIcon(double size) =>
        AgentsIconFactory.Create(size, ActualThemeVariant);

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private List<McpClientKind> GetSelected()
    {
        return _boxes
            .Where(pair => pair.Value.IsChecked == true)
            .Select(pair => pair.Key)
            .ToList();
    }

    public static async Task<AgentClientPickerResult> ShowAsync(
        Window owner,
        string title,
        string message,
        IReadOnlyList<AgentClientOption> options)
    {
        var dialog = new AgentClientPickerDialog(title, message, options);
        return await dialog.ShowDialog<AgentClientPickerResult?>(owner)
            ?? new AgentClientPickerResult(AgentClientPickerOutcome.Dismissed, []);
    }
}

public enum AgentClientPickerOutcome
{
    Install,
    Dismissed
}

public sealed record AgentClientPickerResult(
    AgentClientPickerOutcome Outcome,
    IReadOnlyList<McpClientKind> Selected);

public sealed record AgentClientOption(
    McpClientKind Kind,
    string Label,
    bool IsSelected,
    bool IsEnabled = true);
