using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class LoadLookPresetDialog : UserControl
{
    private readonly Border _dialogRoot;
    private readonly Border _lookPreviewChrome;
    private readonly Border _lookPreviewHost;
    private readonly ListBox _lookList;
    private readonly Button _applyButton;
    private readonly Button _cancelButton;
    private readonly BoardTemplateStore _templates = new();
    private readonly BoardWallpaperService _wallpapers = new();
    private readonly Dictionary<string, DodaluLook> _lookCache = new(StringComparer.OrdinalIgnoreCase);
    private LightDismissPopupSession<BoardTemplateInfo?>? _session;
    private Bitmap? _lookPreviewWallpaper;
    private int _lookPreviewGeneration;
    private bool _closed;

    public LoadLookPresetDialog()
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _lookPreviewChrome = this.FindControl<Border>("LookPreviewChrome")!;
        _lookPreviewHost = this.FindControl<Border>("LookPreviewHost")!;
        _lookList = this.FindControl<ListBox>("LookList")!;
        _applyButton = this.FindControl<Button>("ApplyButton")!;
        _cancelButton = this.FindControl<Button>("CancelButton")!;

        _applyButton.Click += OnApplyClick;
        _cancelButton.Click += OnCancelClick;
        _lookList.DoubleTapped += OnLookListDoubleTapped;
        _lookList.SelectionChanged += OnLookListSelectionChanged;
        ActualThemeVariantChanged += (_, _) =>
        {
            ApplyTheme();
            _ = RefreshLookPreviewAsync();
        };
        ApplyTheme();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void OnApplyClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        TryComplete();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        Complete(null);
    }

    private void OnLookListDoubleTapped(object? sender, TappedEventArgs e)
    {
        e.Handled = true;
        TryComplete();
    }

    private void OnLookListSelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        _ = RefreshLookPreviewAsync();

    private void TryComplete()
    {
        var selected = ResolveSelectedTemplate();
        if (selected is null)
        {
            _lookList.Focus();
            return;
        }

        Complete(selected);
    }

    private BoardTemplateInfo? ResolveSelectedTemplate()
    {
        return _lookList.SelectedItem switch
        {
            TemplateItem item => item.Info,
            ListBoxItem { Content: TemplateItem wrapped } => wrapped.Info,
            _ => null
        };
    }

    private void Complete(BoardTemplateInfo? result)
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        DisposeLookPreviewWallpaper();
        _session?.Complete(result);
    }

    public static async Task<BoardTemplateInfo?> ShowAsync(
        Window owner,
        Control? launcher)
    {
        var store = new BoardTemplateStore();
        store.EnsureBuiltInDefaultAsync();
        var looks = (await store.ListAsync())
            .Where(t => t.HasLook)
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var dialog = new LoadLookPresetDialog();
        foreach (var info in looks)
        {
            dialog._lookList.Items.Add(new TemplateItem(info));
        }

        if (dialog._lookList.Items.Count > 0)
        {
            dialog._lookList.SelectedIndex = 0;
        }
        else
        {
            dialog._applyButton.IsEnabled = false;
            dialog._lookPreviewHost.Child = new TextBlock
            {
                Text = "No look templates saved yet.\nUse Save as template… on the Appearance tab.",
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.75,
                Margin = new Avalonia.Thickness(8)
            };
        }

        // Compact fixed-size dialog (≈3:2). Center it so a bottom Appearance
        // launcher cannot stretch the popup up the full window height.
        var session = LightDismissPopupHelper.ShowNearAsync<BoardTemplateInfo?>(
            owner,
            launcher: null,
            dialog,
            dismissResult: null,
            minWidth: 560,
            minHeight: 380);
        dialog._session = session;
        dialog._lookList.Focus();
        _ = dialog.RefreshLookPreviewAsync();
        try
        {
            return await session.Task;
        }
        finally
        {
            dialog.DisposeLookPreviewWallpaper();
        }
    }

    private async Task RefreshLookPreviewAsync()
    {
        if (_closed)
        {
            return;
        }

        var generation = ++_lookPreviewGeneration;
        var selected = ResolveSelectedTemplate();
        DodaluLook look;
        string? templateDir = null;
        try
        {
            if (selected is null)
            {
                look = DodaluLook.CreateDefault("preview");
            }
            else
            {
                look = await LoadLookAsync(selected) ?? DodaluLook.CreateDefault("preview");
                templateDir = selected.DirectoryPath;
            }
        }
        catch
        {
            look = DodaluLook.CreateDefault("preview");
        }

        if (_closed || generation != _lookPreviewGeneration)
        {
            return;
        }

        RenderLookPreview(look, templateDir);
    }

    private void RenderLookPreview(DodaluLook look, string? templateDirectory)
    {
        DisposeLookPreviewWallpaper();
        var root = LookThemePreview.Build(
            look,
            templateDirectory,
            systemIsDark: ActualThemeVariant == ThemeVariant.Dark,
            _wallpapers,
            out var wallpaper);
        _lookPreviewWallpaper = wallpaper;
        _lookPreviewHost.Child = root;
        _lookPreviewHost.Background = null;
    }

    private async Task<DodaluLook?> LoadLookAsync(BoardTemplateInfo info)
    {
        if (_lookCache.TryGetValue(info.Id, out var cached))
        {
            return cached;
        }

        var loaded = await _templates.LoadAsync(info.Id);
        if (loaded.Look is not null)
        {
            _lookCache[info.Id] = loaded.Look;
        }

        return loaded.Look;
    }

    private void DisposeLookPreviewWallpaper()
    {
        if (_lookPreviewWallpaper is null)
        {
            return;
        }

        _lookPreviewWallpaper.Dispose();
        _lookPreviewWallpaper = null;
    }

    private void ApplyTheme()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var surface = new SolidColorBrush(Color.Parse(dark ? "#222832" : "#ffffff"));
        var chrome = new SolidColorBrush(Color.Parse(dark ? "#1b212b" : "#f5f7fa"));
        var divider = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#d8dee8"));
        _dialogRoot.Background = surface;
        _dialogRoot.BorderBrush = divider;
        _lookPreviewChrome.BorderBrush = divider;
        _lookPreviewChrome.Background = chrome;
    }

    private sealed class TemplateItem(BoardTemplateInfo info)
    {
        public BoardTemplateInfo Info { get; } = info;
        public override string ToString() => Info.Name;
    }
}
