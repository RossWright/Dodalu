using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.VisualTree;
using RossWright.MetalChain;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class BoardEditFlyout : UserControl
{
    private const int PersistDebounceMs = 280;
    private const double ThumbWidth = 78;
    private const double ThumbHeight = 52;
    private static readonly Uri DefaultTileAssetUri = new("avares://Dodalu/Assets/bg_tile.png");

    private readonly string _projectRoot;
    private readonly string? _projectId;
    private readonly IMediator _mediator;
    private readonly BoardWallpaperService _wallpapers;
    private readonly WallpaperHistoryService _wallpaperHistory;
    private readonly Func<BoardAppearance, string?, Task> _previewAsync;
    private readonly Func<string, Task> _themeChangedAsync;
    private readonly Func<BoardFeatures, Task<bool>> _featuresChangedAsync;
    private readonly Func<Task>? _preferencesChangedAsync;
    private readonly Func<Task>? _appearanceCommittedAsync;
    private readonly Func<bool, Task>? _useSharedLookChangedAsync;
    private readonly Func<Task>? _moveToFolderAsync;
    private readonly Func<Control, Task>? _saveAsTemplateAsync;
    private readonly Func<Control, Task>? _loadLookPresetAsync;
    private readonly bool _showSharedLook;
    private readonly bool _showMoveToFolder;
    private readonly Border _rootBorder;
    private readonly TextBox _specDocumentsDirectoryBox;
    private readonly NumericUpDown _summaryDisplayLengthBox;
    private readonly StackPanel _colorSectionsHost;
    private readonly List<ColorField> _colorFields = [];
    private readonly Slider _columnOpacitySlider;
    private readonly TextBlock _columnOpacityValueText;
    private readonly UniformGrid _wallpaperThumbGrid;
    private readonly StackPanel _wallpaperModePanel;
    private readonly ComboBox _wallpaperModeBox;
    private readonly ComboBox _themeModeBox;
    private readonly ToggleSwitch _useNumbersSwitch;
    private readonly ToggleSwitch _showTagFiltersSwitch;
    private readonly ToggleSwitch _showBoardTagFilterSwitch;
    private readonly ToggleSwitch _showTagsOnCardsSwitch;
    private readonly ToggleSwitch _showAttachmentCountSwitch;
    private readonly ToggleSwitch _useSpecsSwitch;
    private readonly ToggleSwitch _useCardArchiveSwitch;
    private readonly ToggleSwitch _useColumnHeaderCardOpsSwitch;
    private readonly ToggleSwitch _showStageCardCountsSwitch;
    private readonly ToggleSwitch _showBucketCardCountsSwitch;
    private readonly ToggleSwitch _stageTitleOnOwnRowSwitch;
    private readonly ToggleSwitch _centerStageTitlesSwitch;
    private readonly ToggleSwitch _useEffortSwitch;
    private readonly ToggleSwitch _allowMcpEffortWritesSwitch;
    private readonly ToggleSwitch _hideEmptyEffortBubblesSwitch;
    private readonly ToggleSwitch _showRemainingEffortSwitch;
    private readonly ToggleSwitch _showSpentEffortSwitch;
    private readonly Grid _showProjectPathRow;
    private readonly ToggleSwitch _showProjectPathSwitch;
    private readonly ToggleSwitch _showUndoRedoSwitch;
    private readonly ComboBox _searchChromeBox;
    private readonly ComboBox _archiveChromeBox;
    private readonly ComboBox _coverImagePositionBox;
    private readonly Border _boardChromeGroup;
    private readonly Border _stagesGroup;
    private readonly Border _cardsGroup;
    private readonly Border _effortTrackingGroup;
    private readonly StackPanel _effortTrackingDetails;
    private readonly TextBox _effortSuffixBox;
    private readonly ToggleSwitch _useSharedLookSwitch;
    private ToggleSwitch _changeSelectedCardColorsSwitch = null!;
    private readonly StackPanel _sharedLookPanel;
    private readonly StackPanel _moveToFolderPanel;
    private readonly Button _moveToFolderButton;
    private readonly Button _saveAsTemplateButton;
    private readonly Button _loadLookPresetButton;
    private readonly TabControl _boardEditTabs;
    private readonly TabItem _tagsTab;
    private readonly ContentControl _tagsHost;
    private ManageTagsDialog? _tagsEditor;
    private BoardFeatures _lastAcceptedFeatures = BoardFeatures.CreateDefault();
    private string _effortSuffix = "";
    private readonly SemaphoreSlim _persistGate = new(1, 1);
    private readonly Dictionary<string, Button> _thumbBorders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Button> _actionThumbs = [];
    private CancellationTokenSource? _persistCts;
    private bool _suppressPersist;
    private string? _wallpaperFile;
    private string? _selectedWallpaperKey;
    private string? _lastAppearanceSignature;

    public BoardEditFlyout()
        : this(
            projectRoot: ".",
            projectId: null,
            mediator: null!,
            wallpapers: new BoardWallpaperService(),
            wallpaperHistory: new WallpaperHistoryService(),
            appearance: BoardAppearance.CreateDefault(),
            features: BoardFeatures.CreateDefault(),
            themeMode: ProjectThemeModes.System,
            previewAsync: (_, _) => Task.CompletedTask,
            themeChangedAsync: _ => Task.CompletedTask,
            featuresChangedAsync: _ => Task.FromResult(true),
            preferencesChangedAsync: null,
            useSharedLook: false,
            useSharedLookChangedAsync: null,
            showSharedLook: false,
            moveToFolderAsync: null,
            showMoveToFolder: false,
            effortSuffix: null,
            saveAsTemplateAsync: null,
            loadLookPresetAsync: null,
            tags: null,
            tagUsageById: null,
            persistTagsAsync: null)
    {
    }

    public BoardEditFlyout(
        string projectRoot,
        string? projectId,
        IMediator mediator,
        BoardWallpaperService wallpapers,
        WallpaperHistoryService wallpaperHistory,
        BoardAppearance appearance,
        BoardFeatures features,
        string themeMode,
        Func<BoardAppearance, string?, Task> previewAsync,
        Func<string, Task> themeChangedAsync,
        Func<BoardFeatures, Task<bool>> featuresChangedAsync,
        string? specDocumentsDirectory = null,
        int? summaryDisplayLength = null,
        Func<Task>? preferencesChangedAsync = null,
        bool useSharedLook = false,
        Func<bool, Task>? useSharedLookChangedAsync = null,
        bool showSharedLook = false,
        Func<Task>? moveToFolderAsync = null,
        bool showMoveToFolder = false,
        string? effortSuffix = null,
        Func<Control, Task>? saveAsTemplateAsync = null,
        Func<Control, Task>? loadLookPresetAsync = null,
        IReadOnlyList<TagDefinition>? tags = null,
        IReadOnlyDictionary<string, int>? tagUsageById = null,
        Func<IReadOnlyList<TagDefinition>, Task>? persistTagsAsync = null,
        Func<Task>? appearanceCommittedAsync = null)
    {
        _projectRoot = projectRoot;
        _projectId = projectId;
        _mediator = mediator;
        _wallpapers = wallpapers;
        _wallpaperHistory = wallpaperHistory;
        _previewAsync = previewAsync;
        _themeChangedAsync = themeChangedAsync;
        _featuresChangedAsync = featuresChangedAsync;
        _preferencesChangedAsync = preferencesChangedAsync;
        _appearanceCommittedAsync = appearanceCommittedAsync;
        _useSharedLookChangedAsync = useSharedLookChangedAsync;
        _moveToFolderAsync = moveToFolderAsync;
        _saveAsTemplateAsync = saveAsTemplateAsync;
        _loadLookPresetAsync = loadLookPresetAsync;
        _showSharedLook = showSharedLook;
        _showMoveToFolder = showMoveToFolder;
        _effortSuffix = effortSuffix?.Trim() ?? "";

        InitializeComponent();
        _rootBorder = this.FindControl<Border>("RootBorder")!;
        _boardEditTabs = this.FindControl<TabControl>("BoardEditTabs")!;
        _tagsTab = this.FindControl<TabItem>("TagsTab")!;
        _tagsHost = this.FindControl<ContentControl>("TagsHost")!;
        _colorSectionsHost = this.FindControl<StackPanel>("ColorSectionsHost")!;
        _columnOpacitySlider = this.FindControl<Slider>("ColumnOpacitySlider")!;
        _columnOpacityValueText = this.FindControl<TextBlock>("ColumnOpacityValueText")!;
        _wallpaperThumbGrid = this.FindControl<UniformGrid>("WallpaperThumbGrid")!;
        _wallpaperModePanel = this.FindControl<StackPanel>("WallpaperModePanel")!;
        _wallpaperModeBox = this.FindControl<ComboBox>("WallpaperModeBox")!;
        _themeModeBox = this.FindControl<ComboBox>("ThemeModeBox")!;
        _useNumbersSwitch = this.FindControl<ToggleSwitch>("UseNumbersSwitch")!;
        _showTagFiltersSwitch = this.FindControl<ToggleSwitch>("ShowTagFiltersSwitch")!;
        _showBoardTagFilterSwitch = this.FindControl<ToggleSwitch>("ShowBoardTagFilterSwitch")!;
        _showTagsOnCardsSwitch = this.FindControl<ToggleSwitch>("ShowTagsOnCardsSwitch")!;
        _showAttachmentCountSwitch = this.FindControl<ToggleSwitch>("ShowAttachmentCountSwitch")!;
        _useSpecsSwitch = this.FindControl<ToggleSwitch>("UseSpecsSwitch")!;
        _useCardArchiveSwitch = this.FindControl<ToggleSwitch>("UseCardArchiveSwitch")!;
        _useColumnHeaderCardOpsSwitch = this.FindControl<ToggleSwitch>("UseColumnHeaderCardOpsSwitch")!;
        _showStageCardCountsSwitch = this.FindControl<ToggleSwitch>("ShowStageCardCountsSwitch")!;
        _showBucketCardCountsSwitch = this.FindControl<ToggleSwitch>("ShowBucketCardCountsSwitch")!;
        _stageTitleOnOwnRowSwitch = this.FindControl<ToggleSwitch>("StageTitleOnOwnRowSwitch")!;
        _centerStageTitlesSwitch = this.FindControl<ToggleSwitch>("CenterStageTitlesSwitch")!;
        _useEffortSwitch = this.FindControl<ToggleSwitch>("UseEffortSwitch")!;
        _allowMcpEffortWritesSwitch = this.FindControl<ToggleSwitch>("AllowMcpEffortWritesSwitch")!;
        _hideEmptyEffortBubblesSwitch = this.FindControl<ToggleSwitch>("HideEmptyEffortBubblesSwitch")!;
        _showRemainingEffortSwitch = this.FindControl<ToggleSwitch>("ShowRemainingEffortSwitch")!;
        _showSpentEffortSwitch = this.FindControl<ToggleSwitch>("ShowSpentEffortSwitch")!;
        _showProjectPathRow = this.FindControl<Grid>("ShowProjectPathRow")!;
        _showProjectPathSwitch = this.FindControl<ToggleSwitch>("ShowProjectPathSwitch")!;
        // Quick boards have no folder path to show or hide.
        _showProjectPathRow.IsVisible = !ProjectPathDisplay.IsAppDataBoard(projectRoot);
        _showUndoRedoSwitch = this.FindControl<ToggleSwitch>("ShowUndoRedoSwitch")!;
        _searchChromeBox = this.FindControl<ComboBox>("SearchChromeBox")!;
        _archiveChromeBox = this.FindControl<ComboBox>("ArchiveChromeBox")!;
        _coverImagePositionBox = this.FindControl<ComboBox>("CoverImagePositionBox")!;
        _boardChromeGroup = this.FindControl<Border>("BoardChromeGroup")!;
        _stagesGroup = this.FindControl<Border>("StagesGroup")!;
        _cardsGroup = this.FindControl<Border>("CardsGroup")!;
        _effortTrackingGroup = this.FindControl<Border>("EffortTrackingGroup")!;
        _effortTrackingDetails = this.FindControl<StackPanel>("EffortTrackingDetails")!;
        _specDocumentsDirectoryBox = this.FindControl<TextBox>("SpecDocumentsDirectoryBox")!;
        _summaryDisplayLengthBox = this.FindControl<NumericUpDown>("SummaryDisplayLengthBox")!;
        _effortSuffixBox = this.FindControl<TextBox>("EffortSuffixBox")!;
        _useSharedLookSwitch = this.FindControl<ToggleSwitch>("UseSharedLookSwitch")!;
        _sharedLookPanel = this.FindControl<StackPanel>("SharedLookPanel")!;
        _moveToFolderPanel = this.FindControl<StackPanel>("MoveToFolderPanel")!;
        _moveToFolderButton = this.FindControl<Button>("MoveToFolderButton")!;
        _saveAsTemplateButton = this.FindControl<Button>("SaveAsTemplateButton")!;
        _loadLookPresetButton = this.FindControl<Button>("LoadLookPresetButton")!;

        foreach (var mode in BoardSearchChrome.All)
        {
            _searchChromeBox.Items.Add(new ModeOption(mode, SearchChromeLabel(mode)));
        }

        foreach (var mode in BoardArchiveChrome.All)
        {
            _archiveChromeBox.Items.Add(new ModeOption(mode, ArchiveChromeLabel(mode)));
        }

        foreach (var mode in BoardCoverImagePosition.All)
        {
            _coverImagePositionBox.Items.Add(new ModeOption(mode, CoverImagePositionLabel(mode)));
        }

        _suppressPersist = true;
        _lastAcceptedFeatures = features.Clone();
        ApplyFeaturesToSwitches(_lastAcceptedFeatures);
        RefreshEffortTrackingDetailsVisibility();
        _specDocumentsDirectoryBox.Text = DodaluBoardRules.NormalizeSpecDocumentsDirectory(specDocumentsDirectory);
        _summaryDisplayLengthBox.Value = DodaluBoardRules.NormalizeSummaryDisplayLength(
            summaryDisplayLength ?? DodaluState.DefaultSummaryDisplayLength);
        _effortSuffixBox.Text = _effortSuffix;
        foreach (var mode in WallpaperModes.All)
        {
            _wallpaperModeBox.Items.Add(new ModeOption(mode, Capitalize(mode)));
        }

        foreach (var mode in ProjectThemeModes.All)
        {
            _themeModeBox.Items.Add(new ModeOption(mode, ThemeModeLabel(mode)));
        }

        BuildColorSections(appearance);

        _useSharedLookSwitch.IsChecked = useSharedLook;
        _sharedLookPanel.IsVisible = _showSharedLook;
        _moveToFolderPanel.IsVisible = _showMoveToFolder;
        _wallpaperFile = appearance.WallpaperFile;
        SelectMode(_wallpaperModeBox, WallpaperModes.Normalize(appearance.WallpaperMode));
        SelectMode(_themeModeBox, ProjectThemeModes.Normalize(themeMode));
        _columnOpacitySlider.Value = Math.Round(
            BoardAppearance.NormalizeColumnOpacity(appearance.ColumnOpacity) * 100.0);
        UpdateColumnOpacityLabel();
        _ = InitializeWallpaperPickerAsync(appearance);
        _lastAppearanceSignature = BuildAppearanceSignature(BuildAppearance());
        _suppressPersist = false;

        _columnOpacitySlider.PropertyChanged += (_, args) =>
        {
            if (args.Property != RangeBase.ValueProperty)
            {
                return;
            }

            UpdateColumnOpacityLabel();
            ScheduleAppearancePersist();
        };
        _wallpaperModeBox.SelectionChanged += (_, _) => OnWallpaperModeChanged();
        _themeModeBox.SelectionChanged += async (_, _) =>
        {
            if (_suppressPersist)
            {
                return;
            }

            var mode = SelectedThemeMode();
            await _themeChangedAsync(mode);
        };
        void WireFeatureSwitch(ToggleSwitch box)
        {
            box.IsCheckedChanged += async (_, _) => await OnFeaturesChangedAsync();
        }

        WireFeatureSwitch(_useNumbersSwitch);
        WireFeatureSwitch(_showTagFiltersSwitch);
        WireFeatureSwitch(_showBoardTagFilterSwitch);
        WireFeatureSwitch(_showTagsOnCardsSwitch);
        WireFeatureSwitch(_showAttachmentCountSwitch);
        WireFeatureSwitch(_useSpecsSwitch);
        WireFeatureSwitch(_useCardArchiveSwitch);
        WireFeatureSwitch(_useColumnHeaderCardOpsSwitch);
        WireFeatureSwitch(_showStageCardCountsSwitch);
        WireFeatureSwitch(_showBucketCardCountsSwitch);
        WireFeatureSwitch(_stageTitleOnOwnRowSwitch);
        WireFeatureSwitch(_centerStageTitlesSwitch);
        WireFeatureSwitch(_useEffortSwitch);
        WireFeatureSwitch(_allowMcpEffortWritesSwitch);
        WireFeatureSwitch(_hideEmptyEffortBubblesSwitch);
        WireFeatureSwitch(_showRemainingEffortSwitch);
        WireFeatureSwitch(_showSpentEffortSwitch);
        WireFeatureSwitch(_showProjectPathSwitch);
        WireFeatureSwitch(_showUndoRedoSwitch);
        _searchChromeBox.SelectionChanged += async (_, _) => await OnFeaturesChangedAsync();
        _archiveChromeBox.SelectionChanged += async (_, _) => await OnFeaturesChangedAsync();
        _coverImagePositionBox.SelectionChanged += async (_, _) => await OnFeaturesChangedAsync();
        _useCardArchiveSwitch.IsCheckedChanged += (_, _) => RefreshArchiveChromeEnabled();
        _useEffortSwitch.IsCheckedChanged += (_, _) => RefreshEffortTrackingDetailsVisibility();
        _useSharedLookSwitch.IsCheckedChanged += async (_, _) =>
        {
            if (_suppressPersist || _useSharedLookChangedAsync is null)
            {
                return;
            }

            var desired = _useSharedLookSwitch.IsChecked == true;
            try
            {
                await _useSharedLookChangedAsync(desired);
            }
            catch (Exception ex)
            {
                _suppressPersist = true;
                _useSharedLookSwitch.IsChecked = !desired;
                _suppressPersist = false;
                var owner = ResolveOwnerWindow();
                if (owner is not null)
                {
                    await ConfirmDialog.ShowMessageAsync(
                        owner,
                        desired ? "Could not share UI preferences" : "Could not unshare UI preferences",
                        ex.Message,
                        "OK");
                }
            }
        };
        _moveToFolderButton.Click += async (_, _) =>
        {
            if (_moveToFolderAsync is null)
            {
                return;
            }

            try
            {
                await _moveToFolderAsync();
            }
            catch (Exception ex)
            {
                var owner = ResolveOwnerWindow();
                if (owner is not null)
                {
                    await ConfirmDialog.ShowMessageAsync(owner, "Could not move board", ex.Message, "OK");
                }
            }
        };
        _saveAsTemplateButton.Click += async (_, _) =>
        {
            if (_saveAsTemplateAsync is null)
            {
                return;
            }

            try
            {
                await FlushAsync();
                await _saveAsTemplateAsync(_saveAsTemplateButton);
            }
            catch (Exception ex)
            {
                var owner = ResolveOwnerWindow();
                if (owner is not null)
                {
                    await ConfirmDialog.ShowMessageAsync(owner, "Could not save template", ex.Message, "OK");
                }
            }
        };
        _loadLookPresetButton.Click += async (_, _) =>
        {
            if (_loadLookPresetAsync is null)
            {
                return;
            }

            try
            {
                await FlushAsync();
                await _loadLookPresetAsync(_loadLookPresetButton);
            }
            catch (Exception ex)
            {
                var owner = ResolveOwnerWindow();
                if (owner is not null)
                {
                    await ConfirmDialog.ShowMessageAsync(
                        owner,
                        "Could not load look preset",
                        ex.Message,
                        "OK");
                }
            }
        };
        _specDocumentsDirectoryBox.LostFocus += async (_, _) => await PersistPreferencesAsync();
        _specDocumentsDirectoryBox.KeyDown += async (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                await PersistPreferencesAsync();
                args.Handled = true;
            }
        };
        _effortSuffixBox.LostFocus += async (_, _) => await PersistPreferencesAsync();
        _effortSuffixBox.KeyDown += async (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                await PersistPreferencesAsync();
                args.Handled = true;
            }
        };
        _summaryDisplayLengthBox.ValueChanged += async (_, _) => await PersistPreferencesAsync();
        ActualThemeVariantChanged += (_, _) =>
        {
            OnThemeVariantChanged();
            ApplyThemeBrushes();
            RefreshThumbSelectionChrome();
            RefreshSystemThemeOptionLabel();
        };
        if (Application.Current?.PlatformSettings is { } platformSettings)
        {
            platformSettings.ColorValuesChanged += (_, _) => RefreshSystemThemeOptionLabel();
        }

        if (persistTagsAsync is not null)
        {
            _tagsEditor = ManageTagsDialog.CreateEmbedded(
                tags ?? [],
                tagUsageById,
                persistTagsAsync);
            _tagsHost.Content = _tagsEditor;
        }

        ApplyThemeBrushes();
    }

    public void SelectTagsTab()
    {
        _boardEditTabs.SelectedItem = _tagsTab;
    }

    private async Task OnFeaturesChangedAsync()
    {
        if (_suppressPersist)
        {
            return;
        }

        var desired = BuildFeatures();
        var accepted = await _featuresChangedAsync(desired);
        if (accepted)
        {
            _lastAcceptedFeatures = desired.Clone();
            RefreshEffortTrackingDetailsVisibility();
            return;
        }

        _suppressPersist = true;
        ApplyFeaturesToSwitches(_lastAcceptedFeatures);
        RefreshEffortTrackingDetailsVisibility();
        _suppressPersist = false;
    }

    private void RefreshEffortTrackingDetailsVisibility()
    {
        _effortTrackingDetails.IsVisible = _useEffortSwitch.IsChecked == true;
    }

    private void RefreshArchiveChromeEnabled()
    {
        _archiveChromeBox.IsEnabled = _useCardArchiveSwitch.IsChecked == true;
    }

    private async Task PersistPreferencesAsync()
    {
        if (_suppressPersist)
        {
            return;
        }

        var directory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(_specDocumentsDirectoryBox.Text);
        var length = DodaluBoardRules.NormalizeSummaryDisplayLength(
            (int)(_summaryDisplayLengthBox.Value ?? DodaluState.DefaultSummaryDisplayLength));
        var suffix = _effortSuffixBox.Text?.Trim() ?? "";
        _suppressPersist = true;
        _specDocumentsDirectoryBox.Text = directory;
        _summaryDisplayLengthBox.Value = length;
        _effortSuffixBox.Text = suffix;
        _effortSuffix = suffix;
        _suppressPersist = false;

        await _mediator.Send(new UpdateBoardPreferencesRequest(_projectRoot, directory, length, suffix));
        if (_preferencesChangedAsync is not null)
        {
            await _preferencesChangedAsync();
        }
    }

    private void ApplyFeaturesToSwitches(BoardFeatures features)
    {
        _useNumbersSwitch.IsChecked = features.UsesNumbers;
        _showTagFiltersSwitch.IsChecked = features.ShowsStageTagFilters;
        _showBoardTagFilterSwitch.IsChecked = features.ShowsBoardTagFilter;
        _showTagsOnCardsSwitch.IsChecked = features.ShowsTagsOnCards;
        _showAttachmentCountSwitch.IsChecked = features.ShowsAttachmentCount;
        _useSpecsSwitch.IsChecked = features.UsesSpecs;
        _useCardArchiveSwitch.IsChecked = features.UsesCardArchive;
        _useColumnHeaderCardOpsSwitch.IsChecked = features.UsesColumnHeaderCardOps;
        _showStageCardCountsSwitch.IsChecked = features.ShowsStageCardCounts;
        _showBucketCardCountsSwitch.IsChecked = features.ShowsBucketCardCounts;
        _stageTitleOnOwnRowSwitch.IsChecked = features.PutsStageTitleOnOwnRow;
        _centerStageTitlesSwitch.IsChecked = features.CentersStageTitles;
        _useEffortSwitch.IsChecked = features.UsesEffort;
        _allowMcpEffortWritesSwitch.IsChecked = features.AllowsMcpEffortWrites;
        _hideEmptyEffortBubblesSwitch.IsChecked = features.HidesEmptyEffortBubbles;
        _showRemainingEffortSwitch.IsChecked = features.ShowsRemainingEffort;
        _showSpentEffortSwitch.IsChecked = features.ShowsSpentEffort;
        _showProjectPathSwitch.IsChecked = features.ShowsProjectPath;
        _showUndoRedoSwitch.IsChecked = features.ShowsUndoRedo;
        SelectMode(_searchChromeBox, features.SearchChromeMode);
        SelectMode(_archiveChromeBox, features.ArchiveChromeMode);
        SelectMode(_coverImagePositionBox, features.CoverImagePositionMode);
        RefreshArchiveChromeEnabled();
    }

    private BoardFeatures BuildFeatures()
    {
        return new BoardFeatures
        {
            UseNumbers = _useNumbersSwitch.IsChecked == true,
            ShowTagFilters = _showTagFiltersSwitch.IsChecked == true,
            ShowBoardTagFilter = _showBoardTagFilterSwitch.IsChecked == true,
            ShowTagsOnCards = _showTagsOnCardsSwitch.IsChecked == true,
            ShowAttachmentCount = _showAttachmentCountSwitch.IsChecked == true,
            UseSpecs = _useSpecsSwitch.IsChecked == true,
            UseCardArchive = _useCardArchiveSwitch.IsChecked == true,
            UseColumnHeaderCardOps = _useColumnHeaderCardOpsSwitch.IsChecked == true,
            ShowStageCardCounts = _showStageCardCountsSwitch.IsChecked == true,
            ShowBucketCardCounts = _showBucketCardCountsSwitch.IsChecked == true,
            StageTitleOnOwnRow = _stageTitleOnOwnRowSwitch.IsChecked == true,
            CenterStageTitles = _centerStageTitlesSwitch.IsChecked == true,
            UseEffort = _useEffortSwitch.IsChecked == true,
            AllowMcpEffortWrites = _allowMcpEffortWritesSwitch.IsChecked == true,
            HideEmptyEffortBubbles = _hideEmptyEffortBubblesSwitch.IsChecked == true,
            ShowRemainingEffort = _showRemainingEffortSwitch.IsChecked == true,
            ShowSpentEffort = _showSpentEffortSwitch.IsChecked == true,
            ShowProjectPath = _showProjectPathSwitch.IsChecked == true,
            ShowUndoRedo = _showUndoRedoSwitch.IsChecked == true,
            SearchChrome = SelectedSearchChrome(),
            // Sticky header switch; the board panel never edits it.
            SearchIncludeSpecs = _lastAcceptedFeatures.SearchIncludeSpecs,
            ArchiveChrome = SelectedArchiveChrome(),
            CoverImagePosition = SelectedCoverImagePosition()
        };
    }


    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private async Task InitializeWallpaperPickerAsync(BoardAppearance appearance)
    {
        await EnsureCurrentWallpaperInHistoryAsync(appearance);
        _selectedWallpaperKey = ResolveSelectionKey(appearance);
        RebuildWallpaperThumbs();
        UpdateWallpaperModePanelVisibility();
    }

    private async Task EnsureCurrentWallpaperInHistoryAsync(BoardAppearance appearance)
    {
        if (string.IsNullOrWhiteSpace(appearance.WallpaperFile))
        {
            return;
        }

        var mode = WallpaperModes.Normalize(appearance.WallpaperMode);
        if (IsDefaultWallpaper(appearance.WallpaperFile))
        {
            _wallpaperHistory.SetDefaultMode(mode);
            return;
        }

        var absolute = _wallpapers.ResolveWallpaperAbsolutePath(_projectRoot, _projectId, appearance.WallpaperFile);
        if (absolute is null)
        {
            return;
        }

        try
        {
            await _wallpaperHistory.RememberAsync(absolute, mode);
        }
        catch
        {
            // History is best-effort; board settings still work without it.
        }
    }

    private string? ResolveSelectionKey(BoardAppearance appearance)
    {
        if (string.IsNullOrWhiteSpace(appearance.WallpaperFile))
        {
            return null;
        }

        if (IsDefaultWallpaper(appearance.WallpaperFile))
        {
            return WallpaperHistoryService.DefaultEntryId;
        }

        var absolute = _wallpapers.ResolveWallpaperAbsolutePath(_projectRoot, _projectId, appearance.WallpaperFile);
        if (absolute is null)
        {
            return null;
        }

        return _wallpaperHistory.FindIdForFile(absolute);
    }

    private void RebuildWallpaperThumbs()
    {
        _wallpaperThumbGrid.Children.Clear();
        _thumbBorders.Clear();
        _actionThumbs.Clear();

        var recent = _wallpaperHistory.GetRecent();
        foreach (var entry in recent)
        {
            var path = _wallpaperHistory.ResolveAbsolutePath(entry.Id);
            _wallpaperThumbGrid.Children.Add(
                CreateImageThumb(entry.Id, path, () => _ = SelectHistoryWallpaperAsync(entry.Id)));
        }

        _wallpaperThumbGrid.Children.Add(
            CreateImageThumb(
                WallpaperHistoryService.DefaultEntryId,
                LoadDefaultTileBitmap(),
                () => _ = SelectDefaultWallpaperAsync(),
                tooltip: "Default tile"));

        _wallpaperThumbGrid.Children.Add(
            CreateActionThumb("+", "Add wallpaper", () => _ = PickWallpaperAsync()));

        _wallpaperThumbGrid.Children.Add(
            CreateActionThumb("None", "No wallpaper", () => _ = SelectNoneWallpaperAsync()));

        // Keep a stable 2×4 grid even when fewer than 5 recents exist.
        while (_wallpaperThumbGrid.Children.Count < 8)
        {
            _wallpaperThumbGrid.Children.Add(CreateEmptyThumbSlot());
        }

        RefreshThumbSelectionChrome();
        ApplyActionThumbBrushes();
    }

    private Control CreateEmptyThumbSlot()
    {
        return new Border
        {
            Width = ThumbWidth,
            Height = ThumbHeight,
            Margin = new Thickness(3),
            IsHitTestVisible = false,
            Opacity = 0.2,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = DividerBrush(),
            Background = SubtleFillBrush()
        };
    }

    private Control CreateImageThumb(
        string key,
        string? absolutePath,
        Action onSelect,
        string? tooltip = null)
    {
        Bitmap? bitmap = null;
        if (!string.IsNullOrWhiteSpace(absolutePath) && File.Exists(absolutePath))
        {
            try
            {
                bitmap = new Bitmap(absolutePath);
            }
            catch
            {
                bitmap = null;
            }
        }

        return CreateImageThumb(key, bitmap, onSelect, tooltip);
    }

    private Control CreateImageThumb(
        string key,
        Bitmap? bitmap,
        Action onSelect,
        string? tooltip = null)
    {
        var image = new Image
        {
            Source = bitmap,
            Stretch = Stretch.UniformToFill,
            Width = ThumbWidth,
            Height = ThumbHeight
        };

        var thumb = new Button
        {
            Width = ThumbWidth,
            Height = ThumbHeight,
            Margin = new Thickness(3),
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = DividerBrush(),
            Background = Brushes.Transparent,
            ClipToBounds = true,
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = image,
            Tag = key,
            FocusAdorner = null
        };
        if (!string.IsNullOrWhiteSpace(tooltip))
        {
            ToolTip.SetTip(thumb, tooltip);
        }

        thumb.Click += (_, _) => onSelect();
        _thumbBorders[key] = thumb;
        return thumb;
    }

    private Control CreateActionThumb(string label, string tooltip, Action onSelect)
    {
        var key = string.Equals(label, "None", StringComparison.OrdinalIgnoreCase) ? "" : "__add__";
        var text = new TextBlock
        {
            Text = label,
            FontSize = label == "+" ? 22 : 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = PrimaryBrush(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var thumb = new Button
        {
            Width = ThumbWidth,
            Height = ThumbHeight,
            Margin = new Thickness(3),
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = DividerBrush(),
            Background = SubtleFillBrush(),
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = text,
            Tag = key,
            FocusAdorner = null
        };
        ToolTip.SetTip(thumb, tooltip);
        thumb.Click += (_, _) => onSelect();
        _actionThumbs.Add(thumb);
        if (key.Length == 0)
        {
            _thumbBorders[""] = thumb;
        }

        return thumb;
    }

    private void RefreshThumbSelectionChrome()
    {
        foreach (var (key, thumb) in _thumbBorders)
        {
            var selected = string.Equals(key, _selectedWallpaperKey ?? "", StringComparison.OrdinalIgnoreCase);
            thumb.BorderBrush = selected ? DodaluBrand.AccentYellowBrush : DividerBrush();
            thumb.BorderThickness = new Thickness(selected ? 2 : 1);
        }

        ApplyActionThumbBrushes();
    }

    private void ApplyActionThumbBrushes()
    {
        var ink = PrimaryBrush();
        var fill = SubtleFillBrush();
        var edge = DividerBrush();
        foreach (var thumb in _actionThumbs)
        {
            thumb.Background = fill;
            thumb.BorderBrush = edge;
            if (thumb.Content is TextBlock label)
            {
                label.Foreground = ink;
            }
        }
    }

    private void UpdateWallpaperModePanelVisibility()
    {
        _wallpaperModePanel.IsVisible = !string.IsNullOrWhiteSpace(_wallpaperFile);
    }

    private void OnWallpaperModeChanged()
    {
        if (_suppressPersist)
        {
            return;
        }

        if (!string.IsNullOrEmpty(_selectedWallpaperKey))
        {
            _wallpaperHistory.TouchMode(_selectedWallpaperKey, SelectedWallpaperMode());
        }

        ScheduleAppearancePersist(immediate: true);
    }

    private async Task SelectHistoryWallpaperAsync(string entryId)
    {
        var path = _wallpaperHistory.ResolveAbsolutePath(entryId);
        var owner = ResolveOwnerWindow();
        if (path is null || owner is null)
        {
            return;
        }

        var mode = _wallpaperHistory.GetMode(entryId);
        try
        {
            await _persistGate.WaitAsync();
            try
            {
                _suppressPersist = true;
                SelectMode(_wallpaperModeBox, mode);
                var wallpaperFile = await _wallpapers.CopyWallpaperAsync(_projectRoot, _projectId, path);
                _wallpaperFile = wallpaperFile;
                _selectedWallpaperKey = entryId;
                await _wallpaperHistory.RememberAsync(path, mode);
                _suppressPersist = false;
                UpdateWallpaperModePanelVisibility();
                RefreshThumbSelectionChrome();
                RebuildWallpaperThumbs();
                await PersistAppearanceNowAsync();
            }
            finally
            {
                _suppressPersist = false;
                _persistGate.Release();
            }
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(owner, "Could not set wallpaper", ex.Message, "OK");
        }
    }

    private async Task SelectDefaultWallpaperAsync()
    {
        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return;
        }

        var mode = _wallpaperHistory.GetDefaultMode();
        try
        {
            await _persistGate.WaitAsync();
            try
            {
                _suppressPersist = true;
                SelectMode(_wallpaperModeBox, mode);
                if (string.IsNullOrWhiteSpace(_projectId))
                {
                    throw new InvalidOperationException("Board project id is required to set the default wallpaper.");
                }

                await using var tile = AssetLoader.Open(DefaultTileAssetUri);
                _wallpaperFile = await _wallpapers.ApplyDefaultTileAsync(_projectId, tile);
                _selectedWallpaperKey = WallpaperHistoryService.DefaultEntryId;
                _wallpaperHistory.SetDefaultMode(mode);
                _suppressPersist = false;
                UpdateWallpaperModePanelVisibility();
                RefreshThumbSelectionChrome();
                await PersistAppearanceNowAsync();
            }
            finally
            {
                _suppressPersist = false;
                _persistGate.Release();
            }
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(owner, "Could not set wallpaper", ex.Message, "OK");
        }
    }

    private async Task SelectNoneWallpaperAsync()
    {
        try
        {
            await _persistGate.WaitAsync();
            try
            {
                _wallpapers.ClearWallpaper(_projectRoot, _projectId, _wallpaperFile);
                _wallpaperFile = null;
                _selectedWallpaperKey = null;
                UpdateWallpaperModePanelVisibility();
                RefreshThumbSelectionChrome();
                await PersistAppearanceNowAsync();
            }
            finally
            {
                _persistGate.Release();
            }
        }
        catch (Exception ex)
        {
            var owner = ResolveOwnerWindow();
            if (owner is not null)
            {
                await ConfirmDialog.ShowMessageAsync(owner, "Could not clear wallpaper", ex.Message, "OK");
            }
        }
    }

    private async Task PickWallpaperAsync()
    {
        var storage = ResolveStorageProvider();
        var owner = ResolveOwnerWindow();
        if (storage is null || owner is null)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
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

        var mode = SelectedWallpaperMode();
        try
        {
            await _persistGate.WaitAsync();
            try
            {
                var entry = await _wallpaperHistory.RememberAsync(path, mode);
                var wallpaperFile = await _wallpapers.CopyWallpaperAsync(_projectRoot, _projectId, path);
                _wallpaperFile = wallpaperFile;
                _selectedWallpaperKey = entry.Id;
                UpdateWallpaperModePanelVisibility();
                RebuildWallpaperThumbs();
                await PersistAppearanceNowAsync();
            }
            finally
            {
                _persistGate.Release();
            }
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(owner, "Could not set wallpaper", ex.Message, "OK");
        }
    }

    private async Task PersistAppearanceNowAsync()
    {
        var appearance = BuildAppearance();
        var signature = BuildAppearanceSignature(appearance);
        await _mediator.Send(new UpdateBoardAppearanceRequest(_projectRoot, appearance));
        _lastAppearanceSignature = signature;
        if (_appearanceCommittedAsync is not null)
        {
            await _appearanceCommittedAsync();
        }

        await _previewAsync(appearance, null);
    }

    private void UpdateColumnOpacityLabel()
    {
        _columnOpacityValueText.Text = $"{(int)Math.Round(_columnOpacitySlider.Value)}%";
    }

    private double SelectedColumnOpacity =>
        BoardAppearance.NormalizeColumnOpacity(_columnOpacitySlider.Value / 100.0);

    private void ScheduleAppearancePersist(bool immediate = false)
    {
        if (_suppressPersist)
        {
            return;
        }

        _ = PreviewAsync();
        _persistCts?.Cancel();
        _persistCts?.Dispose();
        _persistCts = new CancellationTokenSource();
        var token = _persistCts.Token;
        _ = PersistAppearanceDebouncedAsync(immediate, token);
    }

    private async Task PersistAppearanceDebouncedAsync(bool immediate, CancellationToken token)
    {
        try
        {
            if (!immediate)
            {
                await Task.Delay(PersistDebounceMs, token);
            }

            await PersistAppearanceAsync();
        }
        catch (OperationCanceledException)
        {
            // Newer edit superseded this persist.
        }
    }

    private async Task PersistAppearanceAsync()
    {
        await _persistGate.WaitAsync();
        try
        {
            var appearance = BuildAppearance();
            var signature = BuildAppearanceSignature(appearance);
            if (string.Equals(signature, _lastAppearanceSignature, StringComparison.Ordinal))
            {
                return;
            }

            await _mediator.Send(new UpdateBoardAppearanceRequest(_projectRoot, appearance));
            _lastAppearanceSignature = signature;
            if (_appearanceCommittedAsync is not null)
            {
                await _appearanceCommittedAsync();
            }

            await _previewAsync(appearance, null);
        }
        catch (Exception ex)
        {
            var owner = ResolveOwnerWindow();
            if (owner is not null)
            {
                await ConfirmDialog.ShowMessageAsync(owner, "Could not save board settings", ex.Message, "OK");
            }
        }
        finally
        {
            _persistGate.Release();
        }
    }

    private async Task PreviewAsync(ColorField? liveField = null, string? liveHex = null)
    {
        await _previewAsync(BuildAppearance(liveField, liveHex), null);
    }

    private BoardAppearance BuildAppearance(ColorField? liveField = null, string? liveHex = null)
    {
        string Value(AppearanceColorId id)
        {
            if (liveField is not null
                && liveField.Id == id
                && !string.IsNullOrWhiteSpace(liveHex))
            {
                return liveHex;
            }

            return StoredColor(Field(id));
        }

        return new BoardAppearance
        {
            BackgroundColor = Value(AppearanceColorId.BoardBackground),
            CardBackgroundColor = Value(AppearanceColorId.CardBackground),
            CardForegroundColor = Value(AppearanceColorId.CardForeground),
            SelectionColor = Value(AppearanceColorId.SelectionBackground),
            SelectionForegroundColor = Value(AppearanceColorId.SelectionForeground),
            ChangeSelectedCardColors = _changeSelectedCardColorsSwitch.IsChecked == true,
            BucketColor = Value(AppearanceColorId.BucketBackground),
            BucketForegroundColor = Value(AppearanceColorId.BucketForeground),
            BucketCardColor = Value(AppearanceColorId.BucketCardBackground),
            BucketCardForegroundColor = Value(AppearanceColorId.BucketCardForeground),
            WallpaperFile = _wallpaperFile,
            WallpaperMode = SelectedWallpaperMode(),
            ColumnOpacity = SelectedColumnOpacity
        };
    }

    private string SelectedWallpaperMode() =>
        _wallpaperModeBox.SelectedItem is ModeOption option
            ? option.Value
            : WallpaperModes.Fit;

    private string SelectedThemeMode() =>
        _themeModeBox.SelectedItem is ModeOption option
            ? ProjectThemeModes.Normalize(option.Value)
            : ProjectThemeModes.System;

    private string SelectedSearchChrome() =>
        _searchChromeBox.SelectedItem is ModeOption option
            ? BoardSearchChrome.Normalize(option.Value)
            : BoardSearchChrome.ToggleSpecs;

    private string SelectedArchiveChrome() =>
        _archiveChromeBox.SelectedItem is ModeOption option
            ? BoardArchiveChrome.Normalize(option.Value)
            : BoardArchiveChrome.Column;

    private string SelectedCoverImagePosition() =>
        _coverImagePositionBox.SelectedItem is ModeOption option
            ? BoardCoverImagePosition.Normalize(option.Value)
            : BoardCoverImagePosition.BetweenTitleAndSummary;

    private static string CoverImagePositionLabel(string mode) =>
        BoardCoverImagePosition.Normalize(mode) switch
        {
            BoardCoverImagePosition.AboveTitle => "Over Title",
            BoardCoverImagePosition.BelowSummary => "Under Summary",
            _ => "Under Title"
        };

    private static string SearchChromeLabel(string mode) =>
        BoardSearchChrome.Normalize(mode) switch
        {
            BoardSearchChrome.Hidden => "Hide Card Search",
            BoardSearchChrome.AlwaysIncludeSpecs => "Show, always include specs",
            BoardSearchChrome.NeverIncludeSpecs => "Show, always exclude specs",
            _ => "Show, with spec toggle"
        };

    private static string ArchiveChromeLabel(string mode) =>
        BoardArchiveChrome.Normalize(mode) switch
        {
            BoardArchiveChrome.Hidden => "Hide archive",
            BoardArchiveChrome.Icon => "Trash icon",
            _ => "Archive column"
        };

    private static string ThemeModeLabel(string mode) =>
        ProjectThemeModes.Normalize(mode) == ProjectThemeModes.System
            ? ProjectThemeModes.SystemDisplayName(IsOsDarkTheme())
            : ProjectThemeModes.DisplayName(mode);

    private static bool IsOsDarkTheme()
    {
        try
        {
            return Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant
                == PlatformThemeVariant.Dark;
        }
        catch
        {
            return Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        }
    }

    private void RefreshSystemThemeOptionLabel()
    {
        var label = ProjectThemeModes.SystemDisplayName(IsOsDarkTheme());
        for (var i = 0; i < _themeModeBox.Items.Count; i++)
        {
            if (_themeModeBox.Items[i] is not ModeOption option
                || !string.Equals(option.Value, ProjectThemeModes.System, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(option.Label, label, StringComparison.Ordinal))
            {
                return;
            }

            var selected = SelectedThemeMode();
            _themeModeBox.Items[i] = new ModeOption(ProjectThemeModes.System, label);
            _suppressPersist = true;
            SelectMode(_themeModeBox, selected);
            _suppressPersist = false;
            return;
        }
    }

    public void AdoptSavedAppearance(BoardAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        _persistCts?.Cancel();
        _persistCts?.Dispose();
        _persistCts = null;
        _suppressPersist = true;
        try
        {
            _wallpaperFile = string.IsNullOrWhiteSpace(appearance.WallpaperFile)
                ? null
                : appearance.WallpaperFile.Trim().Replace('\\', '/');
            _selectedWallpaperKey = ResolveWallpaperKey(_wallpaperFile);
            SelectMode(_wallpaperModeBox, WallpaperModes.Normalize(appearance.WallpaperMode));
            _columnOpacitySlider.Value = Math.Round(
                BoardAppearance.NormalizeColumnOpacity(appearance.ColumnOpacity) * 100.0);
            UpdateColumnOpacityLabel();
            UpdateWallpaperModePanelVisibility();
            SetColorField(AppearanceColorId.BoardBackground, appearance.BackgroundColor);
            SetColorField(AppearanceColorId.CardBackground, appearance.CardBackgroundColor);
            SetColorField(AppearanceColorId.CardForeground, appearance.CardForegroundColor);
            SetColorField(AppearanceColorId.BucketBackground, appearance.BucketColor);
            SetColorField(AppearanceColorId.BucketForeground, appearance.BucketForegroundColor);
            SetColorField(AppearanceColorId.BucketCardBackground, appearance.BucketCardColor);
            SetColorField(AppearanceColorId.BucketCardForeground, appearance.BucketCardForegroundColor);
            _changeSelectedCardColorsSwitch.IsChecked = appearance.ChangeSelectedCardColors;
            UpdateSelectionColorFields();
            SetColorField(AppearanceColorId.SelectionBackground, appearance.SelectionColor);
            SetColorField(AppearanceColorId.SelectionForeground, appearance.SelectionForegroundColor);
            RefreshThumbSelectionChrome();
            RefreshColorSwatches();
            _lastAppearanceSignature = BuildAppearanceSignature(BuildAppearance());
        }
        finally
        {
            _suppressPersist = false;
        }
    }

    private string? ResolveWallpaperKey(string? wallpaperFile)
    {
        if (string.IsNullOrWhiteSpace(wallpaperFile))
        {
            return null;
        }

        if (IsDefaultWallpaper(wallpaperFile))
        {
            return WallpaperHistoryService.DefaultEntryId;
        }

        var absolute = _wallpapers.ResolveWallpaperAbsolutePath(_projectRoot, _projectId, wallpaperFile);
        return string.IsNullOrWhiteSpace(absolute)
            ? null
            : _wallpaperHistory.FindIdForFile(absolute);
    }

    private void SetColorField(AppearanceColorId id, string? stored)
    {
        var field = Field(id);
        if (field.Optional && string.IsNullOrWhiteSpace(stored))
        {
            field.Touched = false;
            field.Picker.ShowThemeDefault();
            return;
        }

        field.Touched = true;
        field.Picker.SelectedColor = stored ?? "";
    }

    public async Task FlushAsync()
    {
        _persistCts?.Cancel();
        _persistCts?.Dispose();
        _persistCts = null;
        await PersistAppearanceAsync();
        if (_tagsEditor is not null)
        {
            await _tagsEditor.FlushPersistAsync();
        }
    }

    private static void SelectMode(ComboBox box, string value)
    {
        foreach (var item in box.Items)
        {
            if (item is ModeOption option
                && string.Equals(option.Value, value, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedItem = item;
                return;
            }
        }

        if (box.Items.Count > 0)
        {
            box.SelectedIndex = 0;
        }
    }

    private static bool IsDefaultWallpaper(string? wallpaperFile) =>
        string.Equals(
            wallpaperFile?.Trim(),
            BoardAppearance.DefaultWallpaperFile,
            StringComparison.OrdinalIgnoreCase);

    private static Bitmap? LoadDefaultTileBitmap()
    {
        try
        {
            return new Bitmap(AssetLoader.Open(DefaultTileAssetUri));
        }
        catch
        {
            return null;
        }
    }

    private static string BuildAppearanceSignature(BoardAppearance appearance) =>
        string.Join(
            '\u001e',
            appearance.BackgroundColor,
            appearance.CardBackgroundColor,
            appearance.CardForegroundColor,
            appearance.SelectionColor,
            appearance.SelectionForegroundColor,
            appearance.ChangeSelectedCardColors ? "1" : "0",
            appearance.BucketColor,
            appearance.BucketForegroundColor,
            appearance.BucketCardColor,
            appearance.BucketCardForegroundColor,
            appearance.WallpaperFile,
            appearance.WallpaperMode,
            appearance.ColumnOpacity.ToString("0.###"));

    private static string Capitalize(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? value
            : char.ToUpperInvariant(value[0]) + value[1..];

    private void BuildColorSections(BoardAppearance appearance)
    {
        AddColorField(
            AppearanceColorId.BoardBackground,
            "Board Background Color",
            stored: appearance.BackgroundColor,
            fallback: () => IsDark
                ? BoardAppearance.DefaultBackgroundColorDark
                : BoardAppearance.DefaultBackgroundColorLight,
            optional: true);
        AddColorField(
            AppearanceColorId.CardBackground,
            "Card Background Color",
            stored: appearance.CardBackgroundColor,
            fallback: DefaultCardBackgroundForTheme,
            optional: true);
        AddColorField(
            AppearanceColorId.CardForeground,
            "Card Foreground Color",
            stored: appearance.CardForegroundColor,
            fallback: DefaultCardForegroundForTheme,
            optional: true);
        AddColorField(
            AppearanceColorId.BucketBackground,
            "Open Bucket Background Color",
            stored: appearance.BucketColor,
            fallback: DefaultBucketColorForTheme,
            optional: true);
        AddColorField(
            AppearanceColorId.BucketForeground,
            "Open Bucket Foreground Color",
            stored: appearance.BucketForegroundColor,
            fallback: DefaultCardForegroundForTheme,
            optional: true);
        AddColorField(
            AppearanceColorId.BucketCardBackground,
            "Bucket Card Background Color",
            stored: appearance.BucketCardColor,
            fallback: DefaultBucketCardColorForTheme,
            optional: true);
        AddColorField(
            AppearanceColorId.BucketCardForeground,
            "Bucket Card Foreground Color",
            stored: appearance.BucketCardForegroundColor,
            fallback: DefaultCardForegroundForTheme,
            optional: true);
        AddChangeSelectedCardsToggle(appearance.ChangeSelectedCardColors);
        AddColorField(
            AppearanceColorId.SelectionBackground,
            SelectionColorTitle(appearance.ChangeSelectedCardColors),
            stored: appearance.SelectionColor,
            fallback: () => BoardAppearance.DefaultSelectionColor,
            optional: true);
        AddColorField(
            AppearanceColorId.SelectionForeground,
            "Selection Foreground Color",
            stored: appearance.SelectionForegroundColor,
            fallback: DefaultSelectionForegroundForTheme,
            optional: true);
        UpdateSelectionColorFields();
    }

    private void AddChangeSelectedCardsToggle(bool enabled)
    {
        _changeSelectedCardColorsSwitch = new ToggleSwitch
        {
            VerticalAlignment = VerticalAlignment.Center,
            OnContent = "",
            OffContent = ""
        };
        ToolTip.SetTip(
            _changeSelectedCardColorsSwitch,
            "When on, selected cards use the selection background and foreground colors. When off, they keep card colors and use a selection border.");
        _changeSelectedCardColorsSwitch.IsChecked = enabled;
        _changeSelectedCardColorsSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_suppressPersist)
            {
                return;
            }

            UpdateSelectionColorFields();
            ScheduleAppearancePersist();
        };

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        row.Children.Add(new TextBlock
        {
            Text = "Change color of selected cards",
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 16, 0)
        });
        Grid.SetColumn(_changeSelectedCardColorsSwitch, 1);
        row.Children.Add(_changeSelectedCardColorsSwitch);
        _colorSectionsHost.Children.Add(row);
    }

    private void UpdateSelectionColorFields()
    {
        var fill = _changeSelectedCardColorsSwitch.IsChecked == true;
        var background = Field(AppearanceColorId.SelectionBackground);
        var foreground = Field(AppearanceColorId.SelectionForeground);
        background.TitleBlock.Text = SelectionColorTitle(fill);
        foreground.Section.IsVisible = fill;
        if (!fill)
        {
            foreground.Section.IsExpanded = false;
        }
    }

    private static string SelectionColorTitle(bool fill) =>
        fill ? "Selection Background Color" : "Selection Border Color";

    private string DefaultSelectionForegroundForTheme() =>
        BoardColorPalette.ContrastingInkHex(
            StoredColor(Field(AppearanceColorId.SelectionBackground)),
            BoardAppearance.DefaultSelectionColor);

    private void AddColorField(
        AppearanceColorId id,
        string title,
        string stored,
        Func<string> fallback,
        bool optional)
    {
        var swatch = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var titleBlock = new TextBlock
        {
            Text = title,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        header.Children.Add(titleBlock);
        Grid.SetColumn(swatch, 1);
        header.Children.Add(swatch);

        var picker = new ColorSwatchPicker { Margin = new Thickness(0, 10, 0, 0) };
        picker.ThemeDefault = fallback;
        var touched = !optional || !string.IsNullOrWhiteSpace(stored);
        picker.SelectedColor = string.IsNullOrWhiteSpace(stored) ? fallback() : stored;
        if (!touched)
        {
            picker.ShowThemeDefault();
        }

        var section = new Expander
        {
            Classes = { "dodalu-color-section" },
            IsExpanded = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Header = header,
            Content = picker
        };

        var field = new ColorField(id, section, titleBlock, swatch, picker, fallback, optional, touched);
        _colorFields.Add(field);
        _colorSectionsHost.Children.Add(section);
        WireColorSection(field);
    }

    private ColorField Field(AppearanceColorId id) =>
        _colorFields.First(field => field.Id == id);

    private static string StoredColor(ColorField field) =>
        field.Optional && !field.Touched ? "" : field.Picker.SelectedColor;

    private void WireColorSection(ColorField field)
    {
        void RefreshSwatch(string? hex = null)
        {
            field.Swatch.Background = BoardColorPalette.BrushOrFallback(
                hex ?? field.Picker.SelectedColor,
                field.Fallback());
            field.Swatch.BorderBrush = DividerBrush();
            field.Swatch.IsVisible = !field.Section.IsExpanded;
        }

        RefreshSwatch();
        field.Section.PropertyChanged += (_, args) =>
        {
            if (args.Property == Expander.IsExpandedProperty)
            {
                RefreshSwatch();
            }
        };
        field.Picker.LiveColorPreview = hex =>
        {
            RefreshSwatch(hex);
            _ = PreviewAsync(field, hex);
        };
        field.Picker.SelectedColorChanged += (_, _) =>
        {
            RefreshSwatch();
            if (_suppressPersist)
            {
                return;
            }

            field.Touched = !field.Picker.UsesThemeDefault;
            ApplyActionThumbBrushes();
            ScheduleAppearancePersist();
        };
    }

    private void OnThemeVariantChanged()
    {
        _suppressPersist = true;
        foreach (var field in _colorFields)
        {
            if (field.Optional && !field.Touched)
            {
                field.Picker.ShowThemeDefault();
            }
        }

        _suppressPersist = false;
    }

    private void RefreshColorSwatches()
    {
        foreach (var field in _colorFields)
        {
            field.Swatch.Background = BoardColorPalette.BrushOrFallback(
                field.Picker.SelectedColor,
                field.Fallback());
            field.Swatch.BorderBrush = DividerBrush();
            field.Swatch.IsVisible = !field.Section.IsExpanded;
        }
    }

    private string DefaultBucketColorForTheme() =>
        IsDark ? BoardAppearance.DefaultBucketColorDark : BoardAppearance.DefaultBucketColorLight;

    private string DefaultBucketCardColorForTheme()
    {
        // Prefer explicit open-bucket color when set; otherwise card face default.
        var open = Field(AppearanceColorId.BucketBackground);
        var stored = StoredColor(open);
        if (!string.IsNullOrWhiteSpace(stored))
        {
            return stored;
        }

        return DefaultCardBackgroundForTheme();
    }

    private string DefaultCardBackgroundForTheme() =>
        IsDark ? BoardAppearance.DefaultCardBackgroundDark : BoardAppearance.DefaultCardBackgroundLight;

    private string DefaultCardForegroundForTheme() =>
        IsDark ? BoardAppearance.DefaultCardForegroundDark : BoardAppearance.DefaultCardForegroundLight;

    private void ApplyThemeBrushes()
    {
        _rootBorder.Background = SurfaceBrush();
        _rootBorder.BorderBrush = DividerBrush();
        _boardChromeGroup.BorderBrush = DividerBrush();
        _stagesGroup.BorderBrush = DividerBrush();
        _cardsGroup.BorderBrush = DividerBrush();
        _effortTrackingGroup.BorderBrush = DividerBrush();
        ApplyActionThumbBrushes();
        RefreshColorSwatches();
    }

    private bool IsDark =>
        ActualThemeVariant == ThemeVariant.Dark
        || Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

    private IBrush SurfaceBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));

    private IBrush PrimaryBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#f7f9fc" : "#18202b"));

    private IBrush DividerBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#566173" : "#d8dee8"));

    private IBrush SubtleFillBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#2a323e" : "#e8edf4"));

    private Window? ResolveOwnerWindow()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is Window window)
        {
            return window;
        }

        for (var current = topLevel; current is not null;)
        {
            if (current is PopupRoot popupRoot)
            {
                if (popupRoot.ParentTopLevel is Window parentWindow)
                {
                    return parentWindow;
                }

                if (popupRoot.Parent is Popup { PlacementTarget: Control placementTarget })
                {
                    return TopLevel.GetTopLevel(placementTarget) as Window
                           ?? placementTarget.FindAncestorOfType<Window>();
                }

                current = popupRoot.ParentTopLevel;
                continue;
            }

            break;
        }

        return this.FindAncestorOfType<Window>()
               ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                   ?.MainWindow;
    }

    private IStorageProvider? ResolveStorageProvider() =>
        TopLevel.GetTopLevel(this)?.StorageProvider
        ?? ResolveOwnerWindow()?.StorageProvider;

    private sealed record ModeOption(string Value, string Label)
    {
        public override string ToString() => Label;
    }

    private enum AppearanceColorId
    {
        BoardBackground,
        CardBackground,
        CardForeground,
        SelectionBackground,
        SelectionForeground,
        BucketBackground,
        BucketForeground,
        BucketCardBackground,
        BucketCardForeground
    }

    private sealed class ColorField(
        AppearanceColorId id,
        Expander section,
        TextBlock titleBlock,
        Border swatch,
        ColorSwatchPicker picker,
        Func<string> fallback,
        bool optional,
        bool touched)
    {
        public AppearanceColorId Id { get; } = id;
        public Expander Section { get; } = section;
        public TextBlock TitleBlock { get; } = titleBlock;
        public Border Swatch { get; } = swatch;
        public ColorSwatchPicker Picker { get; } = picker;
        public Func<string> Fallback { get; } = fallback;
        public bool Optional { get; } = optional;
        public bool Touched { get; set; } = touched;
    }
}

