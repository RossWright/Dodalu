using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class AgentSetupConfirmDialog : Window
{
    private readonly Border _dialogRoot;
    private readonly StackPanel _sectionsPanel;
    private readonly Button _confirmButton;
    private readonly Button _cancelButton;
    private readonly List<TextBlock> _headers = [];
    private readonly List<TextBlock> _bodyText = [];
    private readonly List<SelectableTextBlock> _paths = [];
    private readonly List<Border> _codeBlocks = [];

    public AgentSetupConfirmDialog()
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _sectionsPanel = this.FindControl<StackPanel>("SectionsPanel")!;
        _confirmButton = this.FindControl<Button>("ConfirmButton")!;
        _cancelButton = this.FindControl<Button>("CancelButton")!;
        _confirmButton.Click += (_, _) => Close(true);
        _cancelButton.Click += (_, _) => Close(false);
        ActualThemeVariantChanged += (_, _) => ApplyThemeBrushes();
        ApplyThemeBrushes();
    }

    private AgentSetupConfirmDialog(
        string title,
        string intro,
        IReadOnlyList<AgentSetupConfirmSection> sections)
        : this()
    {
        Title = title;
        BuildContent(intro, sections);
        ApplyThemeBrushes();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void BuildContent(string intro, IReadOnlyList<AgentSetupConfirmSection> sections)
    {
        _sectionsPanel.Children.Clear();
        _headers.Clear();
        _bodyText.Clear();
        _paths.Clear();
        _codeBlocks.Clear();

        if (!string.IsNullOrWhiteSpace(intro))
        {
            var introBlock = new TextBlock
            {
                Text = intro,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _bodyText.Add(introBlock);
            _sectionsPanel.Children.Add(introBlock);
        }

        foreach (var section in sections)
        {
            _sectionsPanel.Children.Add(BuildSection(section));
        }
    }

    private Control BuildSection(AgentSetupConfirmSection section)
    {
        var body = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(16, 0, 0, 0)
        };

        if (!string.IsNullOrWhiteSpace(section.Description))
        {
            var description = new TextBlock
            {
                Text = section.Description,
                TextWrapping = TextWrapping.Wrap
            };
            _bodyText.Add(description);
            body.Children.Add(description);
        }

        foreach (var file in section.ResolvedFiles)
        {
            body.Children.Add(BuildFileBlock(file));
        }

        if (!string.IsNullOrWhiteSpace(section.Footer))
        {
            var footer = new TextBlock
            {
                Text = section.Footer,
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.9
            };
            _bodyText.Add(footer);
            body.Children.Add(footer);
        }

        var header = new TextBlock
        {
            Text = section.Title,
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 0, 0, 8)
        };
        _headers.Add(header);

        return new StackPanel
        {
            Children = { header, body }
        };
    }

    private Control BuildFileBlock(AgentSetupConfirmFile file)
    {
        var stack = new StackPanel { Spacing = 6 };

        if (!string.IsNullOrWhiteSpace(file.Note))
        {
            var note = new TextBlock
            {
                Text = file.Note,
                TextWrapping = TextWrapping.Wrap
            };
            _bodyText.Add(note);
            stack.Children.Add(note);
        }

        var fileLabel = new TextBlock
        {
            Text = "File",
            FontWeight = FontWeight.SemiBold,
            FontSize = 12,
            Opacity = 0.9
        };
        var filePath = new SelectableTextBlock
        {
            Text = file.Path,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace"),
            FontSize = 12
        };
        _bodyText.Add(fileLabel);
        _paths.Add(filePath);
        stack.Children.Add(fileLabel);
        stack.Children.Add(filePath);

        if (!string.IsNullOrWhiteSpace(file.Code))
        {
            var codeText = new SelectableTextBlock
            {
                Text = file.Code.TrimEnd() + "\n",
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace"),
                FontSize = 12,
                LineHeight = 18
            };
            var codeHost = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10),
                Child = codeText
            };
            _codeBlocks.Add(codeHost);
            stack.Children.Add(codeHost);
        }

        return stack;
    }

    private void ApplyThemeBrushes()
    {
        var surface = SurfaceBrush();
        Background = surface;
        _dialogRoot.Background = surface;

        var muted = MutedBrush();
        var primary = PrimaryBrush();
        var codeBg = CodeBackgroundBrush();
        var codeFg = CodeForegroundBrush();

        foreach (var header in _headers)
        {
            header.Foreground = primary;
        }

        foreach (var text in _bodyText)
        {
            text.Foreground = muted;
        }

        foreach (var path in _paths)
        {
            path.Foreground = muted;
        }

        foreach (var codeHost in _codeBlocks)
        {
            codeHost.Background = codeBg;
            if (codeHost.Child is SelectableTextBlock code)
            {
                code.Foreground = codeFg;
            }
        }
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private IBrush SurfaceBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));

    private IBrush PrimaryBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#f7f9fc" : "#18202b"));

    private IBrush MutedBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#b8c0cc" : "#3d4754"));

    private IBrush CodeBackgroundBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#151a21" : "#f0f3f7"));

    private IBrush CodeForegroundBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#e6edf5" : "#1f2937"));

    public static async Task<bool> ShowAsync(
        Window owner,
        string title,
        string intro,
        IReadOnlyList<AgentSetupConfirmSection> sections,
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null,
        PixelRect? launcherScreenBounds = null)
    {
        var dialog = new AgentSetupConfirmDialog(title, intro, sections);
        return await DialogPlacementHelper.ShowAsync<bool>(
            dialog,
            owner,
            placement,
            launcher,
            launcherScreenBounds);
    }
}

public sealed record AgentSetupConfirmFile(
    string Path,
    string? Code = null,
    string? Note = null);

public sealed record AgentSetupConfirmSection(
    string Title,
    string? Description = null,
    IReadOnlyList<AgentSetupConfirmFile>? Files = null,
    string? Footer = null)
{
    public IReadOnlyList<AgentSetupConfirmFile> ResolvedFiles { get; } = Files ?? [];
}
