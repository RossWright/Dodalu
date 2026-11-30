using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using RossWright.MetalChain;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class BoardAppearanceDialog : Window
{
    private readonly string _projectRoot;
    private readonly IMediator _mediator;
    private readonly BoardWallpaperService _wallpapers;
    private readonly BoardAppearance _originalAppearance;
    private readonly Action<BoardAppearance, string?>? _preview;
    private readonly ColorSwatchPicker _backgroundColorPicker;
    private readonly Slider _columnOpacitySlider;
    private readonly TextBlock _columnOpacityValueText;
    private readonly ComboBox _wallpaperModeBox;
    private string? _wallpaperFile;
    private string? _pendingWallpaperSourcePath;
    private bool _clearWallpaperOnSave;
    private bool _committed;

    public BoardAppearanceDialog()
        : this(
            projectRoot: ".",
            mediator: null!,
            wallpapers: new BoardWallpaperService(),
            appearance: new BoardAppearance(),
            preview: null)
    {
    }

    public BoardAppearanceDialog(
        string projectRoot,
        IMediator mediator,
        BoardWallpaperService wallpapers,
        BoardAppearance appearance,
        Action<BoardAppearance, string?>? preview)
    {
        _projectRoot = projectRoot;
        _mediator = mediator;
        _wallpapers = wallpapers;
        _originalAppearance = CloneAppearance(appearance);
        _preview = preview;

        InitializeComponent();
        _backgroundColorPicker = this.FindControl<ColorSwatchPicker>("BackgroundColorPicker")!;
        _columnOpacitySlider = this.FindControl<Slider>("ColumnOpacitySlider")!;
        _columnOpacityValueText = this.FindControl<TextBlock>("ColumnOpacityValueText")!;
        _wallpaperModeBox = this.FindControl<ComboBox>("WallpaperModeBox")!;

        foreach (var mode in WallpaperModes.All)
        {
            _wallpaperModeBox.Items.Add(mode);
        }

        if (!string.IsNullOrWhiteSpace(appearance.BackgroundColor))
        {
            _backgroundColorPicker.SelectedColor = appearance.BackgroundColor;
        }

        _wallpaperFile = appearance.WallpaperFile;
        _wallpaperModeBox.SelectedItem = WallpaperModes.Normalize(appearance.WallpaperMode);
        _columnOpacitySlider.Value = Math.Round(
            BoardAppearance.NormalizeColumnOpacity(appearance.ColumnOpacity) * 100.0);
        UpdateColumnOpacityLabel();

        _backgroundColorPicker.LiveColorPreview = hex => PublishPreview(hex);
        _backgroundColorPicker.SelectedColorChanged += (_, _) => PublishPreview();
        _columnOpacitySlider.PropertyChanged += (_, args) =>
        {
            if (args.Property == RangeBase.ValueProperty)
            {
                UpdateColumnOpacityLabel();
                PublishPreview();
            }
        };
        _wallpaperModeBox.SelectionChanged += (_, _) => PublishPreview();
        this.FindControl<Button>("PickWallpaperButton")!.Click += async (_, _) => await PickWallpaperAsync();
        this.FindControl<Button>("ClearWallpaperButton")!.Click += (_, _) => ClearWallpaperPreview();
        this.FindControl<Button>("CancelButton")!.Click += (_, _) => CancelAndClose();
        this.FindControl<Button>("SaveButton")!.Click += async (_, _) => await SaveAsync();
        Closing += OnClosing;
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void UpdateColumnOpacityLabel()
    {
        _columnOpacityValueText.Text = $"{(int)Math.Round(_columnOpacitySlider.Value)}%";
    }

    private double SelectedColumnOpacity =>
        BoardAppearance.NormalizeColumnOpacity(_columnOpacitySlider.Value / 100.0);

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_committed)
        {
            RevertPreview();
        }
    }

    private void CancelAndClose()
    {
        RevertPreview();
        _committed = true;
        Close(false);
    }

    private void RevertPreview()
    {
        _preview?.Invoke(CloneAppearance(_originalAppearance), null);
    }

    private void PublishPreview(string? backgroundColorOverride = null)
    {
        _preview?.Invoke(BuildDraftAppearance(backgroundColorOverride), _pendingWallpaperSourcePath);
    }

    private BoardAppearance BuildDraftAppearance(string? backgroundColorOverride = null)
    {
        return new BoardAppearance
        {
            BackgroundColor = backgroundColorOverride ?? _backgroundColorPicker.SelectedColor,
            SelectionColor = _originalAppearance.SelectionColor,
            SelectionForegroundColor = _originalAppearance.SelectionForegroundColor,
            ChangeSelectedCardColors = _originalAppearance.ChangeSelectedCardColors,
            CardBackgroundColor = _originalAppearance.CardBackgroundColor,
            CardForegroundColor = _originalAppearance.CardForegroundColor,
            BucketColor = _originalAppearance.BucketColor,
            BucketForegroundColor = _originalAppearance.BucketForegroundColor,
            BucketCardColor = _originalAppearance.BucketCardColor,
            BucketCardForegroundColor = _originalAppearance.BucketCardForegroundColor,
            WallpaperFile = _clearWallpaperOnSave || _pendingWallpaperSourcePath is not null
                ? null
                : _wallpaperFile,
            WallpaperMode = _wallpaperModeBox.SelectedItem as string ?? WallpaperModes.Fit,
            ColumnOpacity = SelectedColumnOpacity
        };
    }

    private async Task PickWallpaperAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose board wallpaper",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Images")
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp"]
                }
            ]
        });

        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _pendingWallpaperSourcePath = path;
        _clearWallpaperOnSave = false;
        _wallpaperFile = null;
        PublishPreview();
    }

    private void ClearWallpaperPreview()
    {
        _pendingWallpaperSourcePath = null;
        _clearWallpaperOnSave = true;
        _wallpaperFile = null;
        PublishPreview();
    }

    private async Task SaveAsync()
    {
        try
        {
            var projectId = (await new DodaluBoardStore().LoadStateAsync(_projectRoot)).ProjectId;
            string? wallpaperFile = _wallpaperFile;
            if (_clearWallpaperOnSave)
            {
                _wallpapers.ClearWallpaper(_projectRoot, projectId, _originalAppearance.WallpaperFile);
                wallpaperFile = null;
            }
            else if (!string.IsNullOrWhiteSpace(_pendingWallpaperSourcePath))
            {
                wallpaperFile = await _wallpapers.CopyWallpaperAsync(
                    _projectRoot,
                    projectId,
                    _pendingWallpaperSourcePath);
            }

            var appearance = new BoardAppearance
            {
                BackgroundColor = _backgroundColorPicker.SelectedColor,
                SelectionColor = _originalAppearance.SelectionColor,
                SelectionForegroundColor = _originalAppearance.SelectionForegroundColor,
                ChangeSelectedCardColors = _originalAppearance.ChangeSelectedCardColors,
                CardBackgroundColor = _originalAppearance.CardBackgroundColor,
                CardForegroundColor = _originalAppearance.CardForegroundColor,
                BucketColor = _originalAppearance.BucketColor,
                BucketForegroundColor = _originalAppearance.BucketForegroundColor,
                BucketCardColor = _originalAppearance.BucketCardColor,
                BucketCardForegroundColor = _originalAppearance.BucketCardForegroundColor,
                WallpaperFile = wallpaperFile,
                WallpaperMode = _wallpaperModeBox.SelectedItem as string ?? WallpaperModes.Fit,
                ColumnOpacity = SelectedColumnOpacity
            };

            await _mediator.Send(new UpdateBoardAppearanceRequest(_projectRoot, appearance));
            _preview?.Invoke(appearance, null);
            _committed = true;
            Close(true);
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(this, "Could not save appearance", ex.Message, "OK");
        }
    }

    private static BoardAppearance CloneAppearance(BoardAppearance appearance) =>
        appearance.Clone();

    public static async Task<bool> ShowAsync(
        Window owner,
        string projectRoot,
        IMediator mediator,
        BoardWallpaperService wallpapers,
        BoardAppearance appearance,
        DialogPlacementMode placement = DialogPlacementMode.NearLauncher,
        Control? launcher = null,
        Action<BoardAppearance, string?>? preview = null)
    {
        var dialog = new BoardAppearanceDialog(projectRoot, mediator, wallpapers, appearance, preview);
        return await DialogPlacementHelper.ShowAsync<bool>(dialog, owner, placement, launcher);
    }
}
