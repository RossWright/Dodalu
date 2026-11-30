using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;
using IoPath = System.IO.Path;

namespace RossWright.Dodalu.App.Views;

public sealed partial class NewBoardWizardDialog : Window
{
    private enum Step
    {
        Destination = 0,
        Name = 1,
        Structure = 2,
        Look = 3,
        Settings = 4
    }

    private static readonly (Step Step, string Label)[] TimelineSteps =
    [
        (Step.Destination, "Location"),
        (Step.Name, "Name"),
        (Step.Structure, "Structure"),
        (Step.Look, "Look"),
        (Step.Settings, "Settings")
    ];

    private readonly Border _dialogRoot;
    private readonly Border _titleBar;
    private readonly Border _timelineBar;
    private readonly Border _footerBar;
    private readonly TextBlock _titleText;
    private readonly TextBlock _subtitleText;
    private readonly Grid _timelineHost;
    private readonly StackPanel _stepDestination;
    private readonly StackPanel _stepName;
    private readonly Grid _stepStructure;
    private readonly Grid _stepLook;
    private readonly Grid _stepSettings;
    private readonly Border _stagesGroup;
    private readonly Border _cardsGroup;
    private readonly Border _effortTrackingGroup;
    private readonly StackPanel _effortTrackingDetails;
    private readonly RadioButton _destQuick;
    private readonly RadioButton _destNewFolder;
    private readonly RadioButton _destExistingFolder;
    private readonly RadioButton _destTrelloImport;
    private readonly StackPanel _trelloImportPanel;
    private readonly Button _trelloChooseFileButton;
    private readonly TextBlock _trelloImportPathText;
    private readonly TextBlock _trelloImportSummaryText;
    private readonly TextBlock _folderPathText;
    private readonly TextBox _nameBox;
    private readonly StackPanel _newProjectPathPanel;
    private readonly TextBox _projectFolderPathBox;
    private readonly Button _projectFolderBrowseButton;
    private readonly TextBlock _setDefaultProjectPathLink;
    private readonly ListBox _structureList;
    private readonly StackPanel _structurePreviewHost;
    private readonly Border _structurePreviewChrome;
    private readonly ListBox _lookList;
    private readonly Border _lookPreviewHost;
    private readonly Border _lookPreviewChrome;
    private readonly TextBlock _recommendedLookHint;
    private readonly ToggleSwitch _stageTitleOnOwnRowSwitch;
    private readonly ToggleSwitch _centerStageTitlesSwitch;
    private readonly ToggleSwitch _showStageCardCountsSwitch;
    private readonly ToggleSwitch _showBucketCardCountsSwitch;
    private readonly ToggleSwitch _showTagFiltersSwitch;
    private readonly ToggleSwitch _showBoardTagFilterSwitch;
    private readonly ToggleSwitch _useColumnHeaderCardOpsSwitch;
    private readonly ToggleSwitch _useNumbersSwitch;
    private readonly ToggleSwitch _showTagsOnCardsSwitch;
    private readonly ToggleSwitch _showAttachmentCountSwitch;
    private readonly ToggleSwitch _useSpecsSwitch;
    private readonly ToggleSwitch _useCardArchiveSwitch;
    private readonly ToggleSwitch _useEffortSwitch;
    private readonly ToggleSwitch _hideEmptyEffortBubblesSwitch;
    private readonly ToggleSwitch _showRemainingEffortSwitch;
    private readonly ToggleSwitch _showSpentEffortSwitch;
    private readonly ToggleSwitch _allowMcpEffortWritesSwitch;
    private readonly Button _backButton;
    private readonly Button _nextButton;
    private readonly Button _cancelButton;
    private readonly ScrollViewer _contentScroll;
    private readonly ScrollViewer _settingsScroll;

    private readonly BoardTemplateStore _templates = new();
    private readonly BoardWallpaperService _wallpapers = new();
    private readonly Dictionary<string, DodaluContent> _structureCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DodaluLook> _lookCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<TimelineNode> _timelineNodes = [];
    private AppOptionsService? _appOptions;
    private Step _step = Step.Destination;
    private Step _furthestStep = Step.Destination;
    private string? _folderPath;
    private string _defaultProjectPath = AppOptionsService.ResolveOsDefaultProjectPath();
    private string _projectsRoot = AppOptionsService.ResolveOsDefaultProjectPath();
    private bool _suppressPathUiEvents;
    private IReadOnlyList<BoardTemplateInfo> _allTemplates = [];
    private string? _recommendedLookId;
    private bool _settingsHydrated;
    private Bitmap? _lookPreviewWallpaper;
    private int _structurePreviewGeneration;
    private int _lookPreviewGeneration;
    private TrelloBoardImportResult? _trelloImportResult;
    private string? _trelloImportPath;
    private NewBoardWizardResult? _result;

    public NewBoardWizardDialog()
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _titleBar = this.FindControl<Border>("TitleBar")!;
        _timelineBar = this.FindControl<Border>("TimelineBar")!;
        _footerBar = this.FindControl<Border>("FooterBar")!;
        _titleText = this.FindControl<TextBlock>("TitleText")!;
        _subtitleText = this.FindControl<TextBlock>("SubtitleText")!;
        _timelineHost = this.FindControl<Grid>("TimelineHost")!;
        _stepDestination = this.FindControl<StackPanel>("StepDestination")!;
        _stepName = this.FindControl<StackPanel>("StepName")!;
        _stepStructure = this.FindControl<Grid>("StepStructure")!;
        _stepLook = this.FindControl<Grid>("StepLook")!;
        _stepSettings = this.FindControl<Grid>("StepSettings")!;
        _stagesGroup = this.FindControl<Border>("StagesGroup")!;
        _cardsGroup = this.FindControl<Border>("CardsGroup")!;
        _effortTrackingGroup = this.FindControl<Border>("EffortTrackingGroup")!;
        _effortTrackingDetails = this.FindControl<StackPanel>("EffortTrackingDetails")!;
        _destQuick = this.FindControl<RadioButton>("DestQuick")!;
        _destNewFolder = this.FindControl<RadioButton>("DestNewFolder")!;
        _destExistingFolder = this.FindControl<RadioButton>("DestExistingFolder")!;
        _destTrelloImport = this.FindControl<RadioButton>("DestTrelloImport")!;
        _trelloImportPanel = this.FindControl<StackPanel>("TrelloImportPanel")!;
        _trelloChooseFileButton = this.FindControl<Button>("TrelloChooseFileButton")!;
        _trelloImportPathText = this.FindControl<TextBlock>("TrelloImportPathText")!;
        _trelloImportSummaryText = this.FindControl<TextBlock>("TrelloImportSummaryText")!;
        _folderPathText = this.FindControl<TextBlock>("FolderPathText")!;
        _nameBox = this.FindControl<TextBox>("NameBox")!;
        _newProjectPathPanel = this.FindControl<StackPanel>("NewProjectPathPanel")!;
        _projectFolderPathBox = this.FindControl<TextBox>("ProjectFolderPathBox")!;
        _projectFolderBrowseButton = this.FindControl<Button>("ProjectFolderBrowseButton")!;
        _setDefaultProjectPathLink = this.FindControl<TextBlock>("SetDefaultProjectPathLink")!;
        _structureList = this.FindControl<ListBox>("StructureList")!;
        _structurePreviewHost = this.FindControl<StackPanel>("StructurePreviewHost")!;
        _structurePreviewChrome = this.FindControl<Border>("StructurePreviewChrome")!;
        _lookList = this.FindControl<ListBox>("LookList")!;
        _lookPreviewHost = this.FindControl<Border>("LookPreviewHost")!;
        _lookPreviewChrome = this.FindControl<Border>("LookPreviewChrome")!;
        _recommendedLookHint = this.FindControl<TextBlock>("RecommendedLookHint")!;
        _stageTitleOnOwnRowSwitch = this.FindControl<ToggleSwitch>("StageTitleOnOwnRowSwitch")!;
        _centerStageTitlesSwitch = this.FindControl<ToggleSwitch>("CenterStageTitlesSwitch")!;
        _showStageCardCountsSwitch = this.FindControl<ToggleSwitch>("ShowStageCardCountsSwitch")!;
        _showBucketCardCountsSwitch = this.FindControl<ToggleSwitch>("ShowBucketCardCountsSwitch")!;
        _showTagFiltersSwitch = this.FindControl<ToggleSwitch>("ShowTagFiltersSwitch")!;
        _showBoardTagFilterSwitch = this.FindControl<ToggleSwitch>("ShowBoardTagFilterSwitch")!;
        _useColumnHeaderCardOpsSwitch = this.FindControl<ToggleSwitch>("UseColumnHeaderCardOpsSwitch")!;
        _useNumbersSwitch = this.FindControl<ToggleSwitch>("UseNumbersSwitch")!;
        _showTagsOnCardsSwitch = this.FindControl<ToggleSwitch>("ShowTagsOnCardsSwitch")!;
        _showAttachmentCountSwitch = this.FindControl<ToggleSwitch>("ShowAttachmentCountSwitch")!;
        _useSpecsSwitch = this.FindControl<ToggleSwitch>("UseSpecsSwitch")!;
        _useCardArchiveSwitch = this.FindControl<ToggleSwitch>("UseCardArchiveSwitch")!;
        _useEffortSwitch = this.FindControl<ToggleSwitch>("UseEffortSwitch")!;
        _hideEmptyEffortBubblesSwitch = this.FindControl<ToggleSwitch>("HideEmptyEffortBubblesSwitch")!;
        _showRemainingEffortSwitch = this.FindControl<ToggleSwitch>("ShowRemainingEffortSwitch")!;
        _showSpentEffortSwitch = this.FindControl<ToggleSwitch>("ShowSpentEffortSwitch")!;
        _allowMcpEffortWritesSwitch = this.FindControl<ToggleSwitch>("AllowMcpEffortWritesSwitch")!;
        _backButton = this.FindControl<Button>("BackButton")!;
        _nextButton = this.FindControl<Button>("NextButton")!;
        _cancelButton = this.FindControl<Button>("CancelButton")!;
        _contentScroll = this.FindControl<ScrollViewer>("ContentScroll")!;
        _settingsScroll = this.FindControl<ScrollViewer>("SettingsScroll")!;

        BuildTimeline();

        _destQuick.IsCheckedChanged += (_, _) => SyncDestinationModeUi();
        _destNewFolder.IsCheckedChanged += (_, _) => SyncDestinationModeUi();
        _destExistingFolder.IsCheckedChanged += (_, _) => SyncDestinationModeUi();
        _destTrelloImport.IsCheckedChanged += (_, _) => SyncDestinationModeUi();
        _structureList.SelectionChanged += async (_, _) =>
        {
            UpdateRecommendedLook();
            await RefreshStructurePreviewAsync();
        };
        _trelloChooseFileButton.Click += async (_, _) => await ChooseTrelloJsonAsync();
        _lookList.SelectionChanged += async (_, _) => await RefreshLookPreviewAsync();
        _useEffortSwitch.IsCheckedChanged += (_, _) => RefreshEffortTrackingDetailsVisibility();
        _nameBox.TextChanged += (_, _) =>
        {
            if (_destNewFolder.IsChecked == true)
            {
                RefreshNewProjectFolderPath();
            }
        };
        _projectFolderPathBox.TextChanged += (_, _) =>
        {
            if (_suppressPathUiEvents || _destNewFolder.IsChecked != true)
            {
                return;
            }

            TrySyncProjectsRootFromPathBox();
            RefreshSetDefaultProjectPathLink();
        };
        _projectFolderBrowseButton.Click += async (_, _) => await BrowseProjectsRootAsync();
        _setDefaultProjectPathLink.PointerPressed += async (_, args) =>
        {
            if (!args.GetCurrentPoint(_setDefaultProjectPathLink).Properties.IsLeftButtonPressed
                || _appOptions is null
                || string.IsNullOrWhiteSpace(_projectsRoot)
                || PathsEqual(_projectsRoot, _defaultProjectPath))
            {
                return;
            }

            args.Handled = true;
            await _appOptions.SetDefaultProjectPathAsync(_projectsRoot);
            _defaultProjectPath = _projectsRoot;
            RefreshSetDefaultProjectPathLink();
        };

        _backButton.Click += (_, _) => GoBack();
        _nextButton.Click += async (_, _) => await GoNextAsync();
        _cancelButton.Click += (_, _) =>
        {
            _result = null;
            Close(null);
        };

        ActualThemeVariantChanged += (_, _) =>
        {
            ApplyTheme();
            RefreshTimelineVisuals();
            RefreshSetDefaultProjectPathLink();
            if (_step == Step.Look)
            {
                _ = RefreshLookPreviewAsync();
            }
        };
        ApplyTheme();
        RefreshEffortTrackingDetailsVisibility();
        ShowStep(Step.Destination);
        Closed += (_, _) => DisposeLookPreviewWallpaper();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    public static async Task<NewBoardWizardResult?> ShowAsync(
        Window owner,
        Control? launcher,
        NewBoardWizardDestination? initialDestination = null)
    {
        var dialog = new NewBoardWizardDialog();
        dialog._appOptions = App.Services.GetRequiredService<AppOptionsService>();
        await dialog._appOptions.EnsureLoadedAsync();
        dialog._defaultProjectPath = await dialog._appOptions.GetDefaultProjectPathAsync();
        dialog._projectsRoot = dialog._defaultProjectPath;

        if (initialDestination == NewBoardWizardDestination.Quick)
        {
            dialog._destQuick.IsChecked = true;
        }
        else if (initialDestination == NewBoardWizardDestination.NewFolder)
        {
            dialog._destNewFolder.IsChecked = true;
        }
        else if (initialDestination == NewBoardWizardDestination.ExistingFolder)
        {
            dialog._destExistingFolder.IsChecked = true;
        }

        dialog._allTemplates = await dialog._templates.ListAsync();
        dialog.PopulateStructureList();
        dialog.PopulateLookList(recommendedId: null);
        dialog.SyncDestinationModeUi();

        return await DialogPlacementHelper.ShowAsync<NewBoardWizardResult?>(
            dialog,
            owner,
            DialogPlacementMode.CenterOwner,
            launcher);
    }

    private void BuildTimeline()
    {
        _timelineNodes.Clear();
        _timelineHost.Children.Clear();
        _timelineHost.ColumnDefinitions = new ColumnDefinitions(
            string.Join(",", Enumerable.Repeat("*", TimelineSteps.Length)));

        for (var i = 0; i < TimelineSteps.Length; i++)
        {
            var (step, label) = TimelineSteps[i];
            var node = CreateTimelineNode(step, label, i + 1, isLast: i == TimelineSteps.Length - 1);
            Grid.SetColumn(node.Root, i);
            _timelineHost.Children.Add(node.Root);
            _timelineNodes.Add(node);
        }
    }

    private TimelineNode CreateTimelineNode(Step step, string label, int number, bool isLast)
    {
        var root = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Cursor = new Cursor(StandardCursorType.Hand),
            Tag = step
        };

        var circle = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            BorderThickness = new Thickness(1.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = number.ToString(),
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var labelBlock = new TextBlock
        {
            Text = label,
            FontSize = 11,
            Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.NoWrap
        };

        var leftStack = new StackPanel
        {
            Spacing = 0,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children = { circle, labelBlock }
        };
        Grid.SetColumn(leftStack, 0);
        root.Children.Add(leftStack);

        Rectangle? connector = null;
        if (!isLast)
        {
            connector = new Rectangle
            {
                Height = 2,
                Margin = new Thickness(6, 12, 6, 0),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Opacity = 0.55
            };
            Grid.SetColumn(connector, 1);
            root.Children.Add(connector);
        }

        root.PointerPressed += (_, args) =>
        {
            if (args.GetCurrentPoint(root).Properties.IsLeftButtonPressed
                && root.Tag is Step target
                && target <= _furthestStep
                && target != _step)
            {
                args.Handled = true;
                NavigateToStep(target);
            }
        };

        return new TimelineNode(step, root, circle, labelBlock, connector);
    }

    private void PopulateStructureList()
    {
        _structureList.Items.Clear();
        foreach (var info in _allTemplates.Where(t => t.HasStructure))
        {
            _structureList.Items.Add(new TemplateListItem(info));
        }

        if (_structureList.Items.Count > 0)
        {
            _structureList.SelectedIndex = 0;
        }

        UpdateRecommendedLook();
    }

    private void SyncDestinationModeUi()
    {
        var isTrello = _destTrelloImport.IsChecked == true;
        _trelloImportPanel.IsVisible = isTrello;
        if (isTrello)
        {
            _folderPath = null;
            _folderPathText.IsVisible = false;
            _folderPathText.Text = "";
            _newProjectPathPanel.IsVisible = false;
        }
        else
        {
            SyncFolderPathVisibility();
        }

        RefreshDestinationNextButton();
    }

    private void RefreshDestinationNextButton()
    {
        if (_step != Step.Destination)
        {
            return;
        }

        _nextButton.Content = _destTrelloImport.IsChecked == true ? "Create" : "Next";
    }

    private void PopulateLookList(string? recommendedId)
    {
        _lookList.Items.Clear();
        _lookList.Items.Add(new TemplateListItem(null, "Default look"));
        var looks = _allTemplates.Where(t => t.HasLook).ToList();
        TemplateListItem? recommended = null;
        foreach (var info in looks)
        {
            var label = info.HasStructure && string.Equals(info.Id, recommendedId, StringComparison.OrdinalIgnoreCase)
                ? $"{info.Name} (recommended)"
                : info.Name;
            var item = new TemplateListItem(info, label);
            _lookList.Items.Add(item);
            if (string.Equals(info.Id, recommendedId, StringComparison.OrdinalIgnoreCase))
            {
                recommended = item;
            }
        }

        _lookList.SelectedItem = recommended ?? _lookList.Items[0];
        _recommendedLookHint.Text = recommended is not null
            ? "Recommended look comes from the structure template you chose. You can pick a different one."
            : "Choose a look template, or keep the default look.";
    }

    private void UpdateRecommendedLook()
    {
        var structure = SelectedStructure();
        _recommendedLookId = structure is { HasLook: true } ? structure.Id : null;
        if (_step == Step.Look || _step > Step.Structure)
        {
            PopulateLookList(_recommendedLookId);
        }
    }

    private void SyncFolderPathVisibility()
    {
        var isExisting = _destExistingFolder.IsChecked == true;
        _folderPathText.IsVisible = isExisting && !string.IsNullOrWhiteSpace(_folderPath);
        if (_destQuick.IsChecked == true)
        {
            _folderPath = null;
            _folderPathText.Text = "";
            _folderPathText.IsVisible = false;
        }
        else if (isExisting && !string.IsNullOrWhiteSpace(_folderPath))
        {
            _folderPathText.Text = _folderPath;
        }

        SyncNewProjectPathPanel();
    }

    private void SyncNewProjectPathPanel()
    {
        var show = _step == Step.Name && _destNewFolder.IsChecked == true;
        _newProjectPathPanel.IsVisible = show;
        if (show)
        {
            RefreshNewProjectFolderPath();
            RefreshSetDefaultProjectPathLink();
        }
    }

    private void RefreshNewProjectFolderPath()
    {
        if (_suppressPathUiEvents || _destNewFolder.IsChecked != true)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_projectsRoot))
        {
            _projectsRoot = _defaultProjectPath;
        }

        var path = AllocateUniqueBoardFolder(_projectsRoot, _nameBox.Text);
        _suppressPathUiEvents = true;
        try
        {
            _projectFolderPathBox.Text = path;
        }
        finally
        {
            _suppressPathUiEvents = false;
        }

        RefreshSetDefaultProjectPathLink();
    }

    private void RefreshSetDefaultProjectPathLink()
    {
        var differs = !string.IsNullOrWhiteSpace(_projectsRoot)
            && !PathsEqual(_projectsRoot, _defaultProjectPath);
        _setDefaultProjectPathLink.IsVisible = differs;
        if (!differs)
        {
            _setDefaultProjectPathLink.Text = "";
            return;
        }

        _setDefaultProjectPathLink.Text =
            $"Set {_projectsRoot} as my default project path (current default is {_defaultProjectPath})";
        _setDefaultProjectPathLink.TextDecorations = TextDecorations.Underline;
        _setDefaultProjectPathLink.Foreground = new SolidColorBrush(
            Color.Parse(IsDark ? "#6ea8fe" : "#2f6fed"));
    }

    private void TrySyncProjectsRootFromPathBox()
    {
        var path = _projectFolderPathBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var full = IoPath.GetFullPath(path);
            var parent = IoPath.GetDirectoryName(full);
            if (!string.IsNullOrWhiteSpace(parent))
            {
                _projectsRoot = IoPath.GetFullPath(parent);
            }
        }
        catch
        {
            // Keep previous projects root until the path is valid.
        }
    }

    private async Task BrowseProjectsRootAsync()
    {
        var options = new FolderPickerOpenOptions
        {
            Title = "Choose projects folder",
            AllowMultiple = false
        };
        var start = await TryGetStorageFolderAsync(_projectsRoot)
            ?? await TryGetStorageFolderAsync(_defaultProjectPath);
        if (start is not null)
        {
            options.SuggestedStartLocation = start;
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(options);
        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _projectsRoot = IoPath.GetFullPath(path);
        RefreshNewProjectFolderPath();
    }

    private async Task ChooseTrelloJsonAsync()
    {
        var options = new FilePickerOpenOptions
        {
            Title = "Choose Trello board JSON",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Trello JSON") { Patterns = ["*.json"] },
                FilePickerFileTypes.All
            ]
        };

        var files = await StorageProvider.OpenFilePickerAsync(options);
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var imported = TrelloBoardImporter.ImportFromFile(path);
            _trelloImportResult = imported;
            _trelloImportPath = path;
            _trelloImportPathText.Text = path;
            _trelloImportPathText.IsVisible = true;

            var cardCount = imported.Content.Cards.Count(c => !c.IsArchived);
            var tagCount = imported.Content.Tags.Count;
            _trelloImportSummaryText.Text =
                $"{imported.SourceBoardName ?? "Imported board"} — {imported.Content.Stages.Count} stages, {cardCount} cards"
                + (tagCount > 0 ? $", {tagCount} tags" : "")
                + (string.IsNullOrWhiteSpace(imported.WallpaperUrl) ? "" : ", Trello background");
            _trelloImportSummaryText.IsVisible = true;
        }
        catch (Exception ex)
        {
            _trelloImportResult = null;
            _trelloImportPath = null;
            _trelloImportPathText.IsVisible = false;
            _trelloImportSummaryText.Text = $"Could not import Trello JSON: {ex.Message}";
            _trelloImportSummaryText.IsVisible = true;
        }
    }

    private async Task<IStorageFolder?> TryGetStorageFolderAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            var full = IoPath.GetFullPath(path);
            if (!Directory.Exists(full))
            {
                Directory.CreateDirectory(full);
            }

            return await StorageProvider.TryGetFolderFromPathAsync(full);
        }
        catch
        {
            return null;
        }
    }

    private static string AllocateUniqueBoardFolder(string projectsRoot, string? boardName)
    {
        var slug = DodaluLocalState.SanitizeProjectId(boardName);
        if (string.IsNullOrWhiteSpace(slug) || slug.Equals("unknown", StringComparison.OrdinalIgnoreCase))
        {
            slug = "board";
        }

        var candidate = IoPath.Combine(projectsRoot, slug);
        var suffix = 2;
        while (Directory.Exists(candidate))
        {
            candidate = IoPath.Combine(projectsRoot, $"{slug}-{suffix}");
            suffix++;
        }

        return candidate;
    }

    private static bool PathsEqual(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        try
        {
            return string.Equals(
                IoPath.GetFullPath(left.Trim()).TrimEnd(IoPath.DirectorySeparatorChar, IoPath.AltDirectorySeparatorChar),
                IoPath.GetFullPath(right.Trim()).TrimEnd(IoPath.DirectorySeparatorChar, IoPath.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private void ShowStep(Step step)
    {
        _step = step;
        if (step > _furthestStep)
        {
            _furthestStep = step;
        }

        var settings = step == Step.Settings;
        _contentScroll.IsVisible = step is Step.Destination or Step.Name;
        _settingsScroll.IsVisible = settings;
        _stepDestination.IsVisible = step == Step.Destination;
        _stepName.IsVisible = step == Step.Name;
        _stepStructure.IsVisible = step == Step.Structure;
        _stepLook.IsVisible = step == Step.Look;
        _backButton.IsVisible = step != Step.Destination;
        _nextButton.Content = settings ? "Create" : "Next";
        _contentScroll.Offset = new Vector(0, 0);
        _settingsScroll.Offset = new Vector(0, 0);

        (_titleText.Text, _subtitleText.Text) = step switch
        {
            Step.Destination => ("New board",
                _destTrelloImport.IsChecked == true
                    ? "Import a Trello board JSON export as a quick board on this computer."
                    : "Choose where this board should live."),
            Step.Name => ("Name your board",
                _destNewFolder.IsChecked == true
                    ? "Choose a title and the folder where this board will live."
                    : "This title appears in the Boards list and window chrome."),
            Step.Structure => ("Structure", "Pick stages and optional starter cards."),
            Step.Look => ("Look", "Colors, wallpaper, and display preferences."),
            Step.Settings => ("Settings", "Review defaults from your templates before creating."),
            _ => ("New board", "")
        };

        SyncNewProjectPathPanel();
        RefreshTimelineVisuals();
        RefreshDestinationNextButton();
        if (step == Step.Structure)
        {
            _ = RefreshStructurePreviewAsync();
        }
        else if (step == Step.Look)
        {
            _ = RefreshLookPreviewAsync();
        }
    }

    private void RefreshEffortTrackingDetailsVisibility()
    {
        _effortTrackingDetails.IsVisible = _useEffortSwitch.IsChecked == true;
    }

    private void NavigateToStep(Step step)
    {
        if (step > _furthestStep)
        {
            return;
        }

        ShowStep(step);
        if (step == Step.Name)
        {
            _nameBox.Focus();
        }
    }

    private void GoBack()
    {
        if (_step == Step.Destination)
        {
            return;
        }

        NavigateToStep(_step - 1);
    }

    private async Task GoNextAsync()
    {
        switch (_step)
        {
            case Step.Destination:
                if (_destTrelloImport.IsChecked == true)
                {
                    if (_trelloImportResult is null)
                    {
                        return;
                    }

                    CompleteTrelloCreate();
                    return;
                }

                if (!await AdvanceFromDestinationAsync())
                {
                    return;
                }

                ShowStep(Step.Name);
                _nameBox.Focus();
                break;
            case Step.Name:
                if (string.IsNullOrWhiteSpace(_nameBox.Text))
                {
                    _nameBox.Focus();
                    return;
                }

                if (_destNewFolder.IsChecked == true && !await CommitNewProjectFolderPathAsync())
                {
                    return;
                }

                ShowStep(Step.Structure);
                break;
            case Step.Structure:
                if (SelectedStructure() is null)
                {
                    return;
                }

                UpdateRecommendedLook();
                PopulateLookList(_recommendedLookId);
                _settingsHydrated = false;
                ShowStep(Step.Look);
                break;
            case Step.Look:
                await HydrateSettingsAsync();
                ShowStep(Step.Settings);
                break;
            case Step.Settings:
                await CompleteCreateAsync();
                break;
        }
    }

    private async Task<bool> AdvanceFromDestinationAsync()
    {
        if (_destQuick.IsChecked == true)
        {
            _folderPath = null;
            SyncFolderPathVisibility();
            return true;
        }

        if (_destNewFolder.IsChecked == true)
        {
            _folderPath = null;
            if (string.IsNullOrWhiteSpace(_projectsRoot))
            {
                _projectsRoot = _defaultProjectPath;
            }

            SyncFolderPathVisibility();
            return true;
        }

        var options = new FolderPickerOpenOptions
        {
            Title = "Choose an existing project folder",
            AllowMultiple = false
        };
        var start = await TryGetStorageFolderAsync(_defaultProjectPath);
        if (start is not null)
        {
            options.SuggestedStartLocation = start;
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(options);
        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        path = IoPath.GetFullPath(path);
        if (!await SnapFileAccessPrompt.AllowAsync(this, path, DialogPlacementMode.CenterOwner))
        {
            return false;
        }

        var contentPath = IoPath.Combine(path, DodaluBoardStore.ContentFileName);
        if (File.Exists(contentPath))
        {
            _result = NewBoardWizardResult.OpenExisting(path);
            Close(_result);
            return false;
        }

        _folderPath = path;
        SyncFolderPathVisibility();
        if (string.IsNullOrWhiteSpace(_nameBox.Text))
        {
            _nameBox.Text = new DirectoryInfo(path).Name;
        }

        return true;
    }

    private async Task<bool> CommitNewProjectFolderPathAsync()
    {
        var path = _projectFolderPathBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(path))
        {
            RefreshNewProjectFolderPath();
            path = _projectFolderPathBox.Text?.Trim() ?? "";
        }

        try
        {
            path = IoPath.GetFullPath(path);
        }
        catch
        {
            await ConfirmDialog.ShowMessageAsync(
                this,
                "Invalid folder",
                "Enter a valid project folder path.",
                "OK",
                DialogPlacementMode.CenterOwner);
            return false;
        }

        if (!await SnapFileAccessPrompt.AllowAsync(this, path, DialogPlacementMode.CenterOwner))
        {
            return false;
        }

        var contentPath = IoPath.Combine(path, DodaluBoardStore.ContentFileName);
        if (File.Exists(contentPath))
        {
            await ConfirmDialog.ShowMessageAsync(
                this,
                "Folder already has a board",
                $"{path} already contains a Dodalu board (dodalu.json). Choose another folder.",
                "OK",
                DialogPlacementMode.CenterOwner);
            return false;
        }

        var parent = IoPath.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(parent))
        {
            _projectsRoot = IoPath.GetFullPath(parent);
        }

        _folderPath = path;
        _projectFolderPathBox.Text = path;
        RefreshSetDefaultProjectPathLink();
        return true;
    }

    private async Task HydrateSettingsAsync()
    {
        if (_settingsHydrated)
        {
            return;
        }

        DodaluContent? structure = null;
        DodaluLook? look = null;
        var structureInfo = SelectedStructure();
        if (structureInfo is not null)
        {
            var loaded = await _templates.LoadAsync(structureInfo.Id);
            structure = loaded.Content;
        }

        var lookInfo = SelectedLook();
        if (lookInfo is not null)
        {
            var loaded = await _templates.LoadAsync(lookInfo.Id);
            look = loaded.Look;
        }

        look ??= DodaluLook.CreateDefault("wizard");
        structure ??= DodaluContent.CreateDefault("wizard");

        _stageTitleOnOwnRowSwitch.IsChecked = look.Features.StageTitleOnOwnRow != false;
        _centerStageTitlesSwitch.IsChecked = look.Features.CenterStageTitles == true;
        _showStageCardCountsSwitch.IsChecked = look.Features.ShowStageCardCounts
            ?? look.Features.ShowStageBucketCardCounts
            ?? true;
        _showBucketCardCountsSwitch.IsChecked = look.Features.ShowBucketCardCounts
            ?? look.Features.ShowStageBucketCardCounts
            ?? true;
        _showTagFiltersSwitch.IsChecked = look.Features.ShowTagFilters != false;
        _showBoardTagFilterSwitch.IsChecked =
            (look.Features.ShowBoardTagFilter ?? look.Features.ShowTagFilters) != false;
        _useColumnHeaderCardOpsSwitch.IsChecked = look.Features.UseColumnHeaderCardOps != false;
        _useNumbersSwitch.IsChecked = look.Features.UseNumbers != false;
        _showTagsOnCardsSwitch.IsChecked = look.Features.ShowTagsOnCards != false;
        _showAttachmentCountSwitch.IsChecked = look.Features.ShowAttachmentCount != false;
        _useSpecsSwitch.IsChecked = look.Features.UseSpecs != false;
        _useCardArchiveSwitch.IsChecked = structure.UseCardArchive != false;
        _useEffortSwitch.IsChecked = structure.UseEffort == true;
        _hideEmptyEffortBubblesSwitch.IsChecked = look.Features.HideEmptyEffortBubbles == true;
        _showRemainingEffortSwitch.IsChecked = look.Features.ShowRemainingEffort != false;
        _showSpentEffortSwitch.IsChecked = look.Features.ShowSpentEffort == true;
        _allowMcpEffortWritesSwitch.IsChecked = structure.AllowMcpEffortWrites == true;
        RefreshEffortTrackingDetailsVisibility();
        _settingsHydrated = true;
    }

    private async Task CompleteCreateAsync()
    {
        var name = _nameBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowStep(Step.Name);
            _nameBox.Focus();
            return;
        }

        var structure = SelectedStructure();
        if (structure is null)
        {
            ShowStep(Step.Structure);
            return;
        }

        if (_destNewFolder.IsChecked == true)
        {
            if (!await CommitNewProjectFolderPathAsync())
            {
                ShowStep(Step.Name);
                return;
            }
        }

        _result = new NewBoardWizardResult
        {
            Outcome = NewBoardWizardOutcome.Create,
            DisplayName = name,
            DestinationRoot = _folderPath,
            StructureTemplateId = structure.Id,
            LookTemplateId = SelectedLook()?.Id,
            Overrides = new BoardTemplateCreateOverrides
            {
                StageTitleOnOwnRow = _stageTitleOnOwnRowSwitch.IsChecked == true,
                CenterStageTitles = _centerStageTitlesSwitch.IsChecked == true,
                ShowStageCardCounts = _showStageCardCountsSwitch.IsChecked == true,
                ShowBucketCardCounts = _showBucketCardCountsSwitch.IsChecked == true,
                ShowTagFilters = _showTagFiltersSwitch.IsChecked == true,
                ShowBoardTagFilter = _showBoardTagFilterSwitch.IsChecked == true,
                UseColumnHeaderCardOps = _useColumnHeaderCardOpsSwitch.IsChecked == true,
                UseNumbers = _useNumbersSwitch.IsChecked == true,
                ShowTagsOnCards = _showTagsOnCardsSwitch.IsChecked == true,
                ShowAttachmentCount = _showAttachmentCountSwitch.IsChecked == true,
                UseSpecs = _useSpecsSwitch.IsChecked == true,
                UseCardArchive = _useCardArchiveSwitch.IsChecked == true,
                UseEffort = _useEffortSwitch.IsChecked == true,
                HideEmptyEffortBubbles = _hideEmptyEffortBubblesSwitch.IsChecked == true,
                ShowRemainingEffort = _showRemainingEffortSwitch.IsChecked == true,
                ShowSpentEffort = _showSpentEffortSwitch.IsChecked == true,
                AllowMcpEffortWrites = _allowMcpEffortWritesSwitch.IsChecked == true
            }
        };
        Close(_result);
    }

    private void CompleteTrelloCreate()
    {
        if (_trelloImportResult is null)
        {
            return;
        }

        var name = _trelloImportResult.SourceBoardName?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "Imported board";
        }

        name = DodaluBoardRules.Truncate(name, DodaluState.MaxTitleLength);
        _result = new NewBoardWizardResult
        {
            Outcome = NewBoardWizardOutcome.Create,
            IsTrelloImport = true,
            DisplayName = name,
            DestinationRoot = null,
            TrelloImport = _trelloImportResult
        };
        Close(_result);
    }

    private BoardTemplateInfo? SelectedStructure() =>
        (_structureList.SelectedItem as TemplateListItem)?.Info;

    private BoardTemplateInfo? SelectedLook() =>
        (_lookList.SelectedItem as TemplateListItem)?.Info;

    private async Task RefreshStructurePreviewAsync()
    {
        var generation = ++_structurePreviewGeneration;
        var info = SelectedStructure();
        _structurePreviewHost.Children.Clear();
        if (info is null)
        {
            _structurePreviewHost.Children.Add(MutedPreviewText("Select a structure template."));
            return;
        }

        DodaluContent? content;
        try
        {
            content = await LoadStructureContentAsync(info);
        }
        catch (Exception ex)
        {
            if (generation != _structurePreviewGeneration)
            {
                return;
            }

            _structurePreviewHost.Children.Add(MutedPreviewText($"Could not load template: {ex.Message}"));
            return;
        }

        if (generation != _structurePreviewGeneration || content is null)
        {
            return;
        }

        Dictionary<string, string>? tagColors = null;
        if (info.HasLook)
        {
            try
            {
                var look = await LoadLookAsync(info);
                tagColors = look?.Tags
                    .Where(t => !string.IsNullOrWhiteSpace(t.Id))
                    .ToDictionary(
                        t => t.Id,
                        t => string.IsNullOrWhiteSpace(t.Color) ? TagColorPalette.Default : t.Color,
                        StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                // Structure preview still works without tag colors.
            }
        }

        if (generation != _structurePreviewGeneration)
        {
            return;
        }

        RenderStructurePreview(content, tagColors);
    }

    private void RenderStructurePreview(DodaluContent content, IReadOnlyDictionary<string, string>? tagColors)
    {
        _structurePreviewHost.Children.Clear();

        var stages = content.Stages.OrderBy(s => s.Index).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ToList();
        var cards = content.Cards.Where(c => !c.IsArchived).ToList();
        _structurePreviewHost.Children.Add(PreviewSectionHeader("Stages"));
        if (stages.Count == 0)
        {
            _structurePreviewHost.Children.Add(MutedPreviewText("No stages."));
        }
        else
        {
            var stageList = new StackPanel { Spacing = 4 };
            foreach (var stage in stages)
            {
                var cardCount = CountStarterCardsInStage(cards, stage.Id);
                var title = BoardColorPalette.DisplayStageTitle(stage.Title);
                stageList.Children.Add(new TextBlock
                {
                    Text = cardCount > 0 ? $"{title} (with {cardCount} cards)" : title,
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap
                });
            }

            _structurePreviewHost.Children.Add(stageList);
        }

        _structurePreviewHost.Children.Add(PreviewSectionHeader("Tags"));
        var tags = content.Tags
            .OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (tags.Count == 0)
        {
            _structurePreviewHost.Children.Add(MutedPreviewText("No tags."));
        }
        else
        {
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
            for (var i = 0; i < tags.Count; i++)
            {
                var tag = tags[i];
                var color = tagColors is not null && tagColors.TryGetValue(tag.Id, out var fromLook)
                    ? fromLook
                    : TagColorPalette.Swatches[i % TagColorPalette.Swatches.Length];
                wrap.Children.Add(new Border
                {
                    Background = BoardColorPalette.BrushOrFallback(color, TagColorPalette.Default),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 3),
                    Margin = new Thickness(0, 0, 6, 6),
                    Child = new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(tag.Title) ? tag.Id : tag.Title.Trim(),
                        FontSize = 11,
                        Foreground = BoardColorPalette.ContrastingInk(color)
                    }
                });
            }

            _structurePreviewHost.Children.Add(wrap);
        }
    }

    private static int CountStarterCardsInStage(IReadOnlyList<CardRecord> cards, string stageId)
    {
        var topLevel = cards
            .Where(c =>
                (c.Parent is not null
                    && string.Equals(c.Parent.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(c.Parent.Id, stageId, StringComparison.OrdinalIgnoreCase))
                || ((c.Parent is null || string.IsNullOrWhiteSpace(c.Parent.Id))
                    && string.Equals(c.StageId, stageId, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var count = 0;
        foreach (var item in topLevel)
        {
            if (string.Equals(item.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase))
            {
                count += cards.Count(c =>
                    c.Parent is not null
                    && c.Parent.IsBucket(item.Id)
                    && !string.Equals(c.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                count++;
            }
        }

        return count;
    }

    private async Task RefreshLookPreviewAsync()
    {
        var generation = ++_lookPreviewGeneration;
        var item = _lookList.SelectedItem as TemplateListItem;
        DodaluLook look;
        string? templateDir = null;
        try
        {
            if (item?.Info is null)
            {
                look = DodaluLook.CreateDefault("preview");
            }
            else
            {
                look = await LoadLookAsync(item.Info) ?? DodaluLook.CreateDefault("preview");
                templateDir = item.Info.DirectoryPath;
            }
        }
        catch
        {
            look = DodaluLook.CreateDefault("preview");
        }

        if (generation != _lookPreviewGeneration)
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
            systemIsDark: IsDark,
            _wallpapers,
            out var wallpaper);
        _lookPreviewWallpaper = wallpaper;
        _lookPreviewHost.Child = root;
        _lookPreviewHost.Background = null;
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

    private async Task<DodaluContent?> LoadStructureContentAsync(BoardTemplateInfo info)
    {
        if (_structureCache.TryGetValue(info.Id, out var cached))
        {
            return cached;
        }

        var loaded = await _templates.LoadAsync(info.Id);
        if (loaded.Content is not null)
        {
            _structureCache[info.Id] = loaded.Content;
        }

        if (loaded.Look is not null)
        {
            _lookCache[info.Id] = loaded.Look;
        }

        return loaded.Content;
    }

    private async Task<DodaluLook?> LoadLookAsync(BoardTemplateInfo info)
    {
        if (_lookCache.TryGetValue(info.Id, out var cached))
        {
            return cached;
        }

        var loaded = await _templates.LoadAsync(info.Id);
        if (loaded.Content is not null)
        {
            _structureCache[info.Id] = loaded.Content;
        }

        if (loaded.Look is not null)
        {
            _lookCache[info.Id] = loaded.Look;
        }

        return loaded.Look;
    }

    private static TextBlock PreviewSectionHeader(string text) =>
        new()
        {
            Text = text,
            FontWeight = FontWeight.SemiBold,
            FontSize = 13
        };

    private TextBlock MutedPreviewText(string text) =>
        new()
        {
            Text = text,
            FontSize = 12,
            Opacity = 0.75,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#b8c0cc" : "#5a6572"))
        };

    private void RefreshTimelineVisuals()
    {
        var dark = IsDark;
        var accent = Color.Parse(dark ? "#6ea8fe" : "#2f6fed");
        var accentBrush = new SolidColorBrush(accent);
        var muted = Color.Parse(dark ? "#6b7585" : "#9aa3b0");
        var mutedBrush = new SolidColorBrush(muted);
        var surface = Color.Parse(dark ? "#222832" : "#ffffff");
        var completedFill = Color.Parse(dark ? "#243247" : "#e8f0ff");
        var primary = Color.Parse(dark ? "#f7f9fc" : "#18202b");

        foreach (var node in _timelineNodes)
        {
            var isCurrent = node.Step == _step;
            var isReached = node.Step <= _furthestStep;
            var isPast = node.Step < _step;
            var clickable = node.Step <= _furthestStep && node.Step != _step;
            node.Root.Cursor = clickable
                ? new Cursor(StandardCursorType.Hand)
                : new Cursor(StandardCursorType.Arrow);
            node.Root.Opacity = isReached ? 1 : 0.55;

            if (node.Circle.Child is TextBlock numberText)
            {
                numberText.Foreground = isCurrent || isPast
                    ? new SolidColorBrush(isCurrent ? primary : accent)
                    : mutedBrush;
            }

            if (isCurrent)
            {
                node.Circle.Background = accentBrush;
                node.Circle.BorderBrush = accentBrush;
                if (node.Circle.Child is TextBlock currentNum)
                {
                    currentNum.Foreground = new SolidColorBrush(surface);
                }

                node.Label.FontWeight = FontWeight.SemiBold;
                node.Label.Foreground = new SolidColorBrush(primary);
            }
            else if (isPast)
            {
                node.Circle.Background = new SolidColorBrush(completedFill);
                node.Circle.BorderBrush = accentBrush;
                node.Label.FontWeight = FontWeight.Normal;
                node.Label.Foreground = accentBrush;
            }
            else
            {
                node.Circle.Background = Brushes.Transparent;
                node.Circle.BorderBrush = mutedBrush;
                node.Label.FontWeight = FontWeight.Normal;
                node.Label.Foreground = mutedBrush;
            }

            if (node.Connector is not null)
            {
                node.Connector.Fill = node.Step < _step ? accentBrush : mutedBrush;
            }
        }
    }

    private void ApplyTheme()
    {
        var dark = IsDark;
        var surface = new SolidColorBrush(Color.Parse(dark ? "#222832" : "#ffffff"));
        var hairline = new SolidColorBrush(Color.Parse(dark ? "#3a4352" : "#e2e7ef"));
        var chrome = new SolidColorBrush(Color.Parse(dark ? "#1b212b" : "#f5f7fa"));
        var divider = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#d8dee8"));
        Background = surface;
        _dialogRoot.Background = surface;
        _titleBar.Background = chrome;
        _titleBar.BorderBrush = hairline;
        _timelineBar.Background = surface;
        _timelineBar.BorderBrush = hairline;
        _footerBar.Background = chrome;
        _footerBar.BorderBrush = hairline;
        _titleText.Foreground = new SolidColorBrush(Color.Parse(dark ? "#f7f9fc" : "#18202b"));
        _subtitleText.Foreground = new SolidColorBrush(Color.Parse(dark ? "#b8c0cc" : "#5a6572"));
        _stagesGroup.BorderBrush = divider;
        _cardsGroup.BorderBrush = divider;
        _effortTrackingGroup.BorderBrush = divider;
        _structurePreviewChrome.BorderBrush = divider;
        _structurePreviewChrome.Background = chrome;
        _lookPreviewChrome.BorderBrush = divider;
        _lookPreviewChrome.Background = chrome;
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private sealed class TimelineNode(
        Step step,
        Grid root,
        Border circle,
        TextBlock label,
        Rectangle? connector)
    {
        public Step Step { get; } = step;
        public Grid Root { get; } = root;
        public Border Circle { get; } = circle;
        public TextBlock Label { get; } = label;
        public Rectangle? Connector { get; } = connector;
    }

    private sealed class TemplateListItem
    {
        public TemplateListItem(BoardTemplateInfo info)
            : this(info, BuildLabel(info))
        {
        }

        public TemplateListItem(BoardTemplateInfo? info, string label)
        {
            Info = info;
            Label = label;
        }

        public BoardTemplateInfo? Info { get; }
        public string Label { get; }
        public override string ToString() => Label;

        private static string BuildLabel(BoardTemplateInfo info)
        {
            var parts = new List<string> { info.Name };
            if (info.HasStarterCards)
            {
                parts.Add("starter cards");
            }

            return string.Join(" — ", parts);
        }
    }
}

public enum NewBoardWizardDestination
{
    Quick,
    NewFolder,
    ExistingFolder
}

public enum NewBoardWizardOutcome
{
    OpenExisting,
    Create
}

public sealed class NewBoardWizardResult
{
    public NewBoardWizardOutcome Outcome { get; init; }
    public string? ExistingRoot { get; init; }
    public string DisplayName { get; init; } = "";
    public string? DestinationRoot { get; init; }
    public string? StructureTemplateId { get; init; }
    public string? LookTemplateId { get; init; }
    public bool IsTrelloImport { get; init; }
    public TrelloBoardImportResult? TrelloImport { get; init; }
    public BoardTemplateCreateOverrides Overrides { get; init; } = new();

    public static NewBoardWizardResult OpenExisting(string root) =>
        new()
        {
            Outcome = NewBoardWizardOutcome.OpenExisting,
            ExistingRoot = root
        };
}
