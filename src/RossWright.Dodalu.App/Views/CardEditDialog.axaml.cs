using Avalonia.Input.Platform;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;
using RossWright.MetalOculus.Avalonia;

namespace RossWright.Dodalu.App.Views;

public sealed partial class CardEditDialog : UserControl
{
    private const int PersistDebounceMs = 280;

    private readonly string _projectRoot;
    private readonly string _specDocumentsDirectory;
    private readonly Border _dialogRoot;
    private readonly TextBox _titleBox;
    private readonly TextEditor _summaryEditor;
    private readonly Border _summaryChrome;
    private readonly TextBlock _summaryCountLabel;
    private readonly SummaryOverflowColorizer _summaryOverflowColorizer = new();
    private readonly int _summaryDisplayLength;
    private readonly WrapPanel _selectedTagsPanel;
    private readonly StackPanel _stagePanel;
    private readonly Button _stageBox;
    private readonly Button _specLinkButton;
    private readonly Button _browseBackingDocButton;
    private readonly Button _clearSpecButton;
    private readonly CardAttachmentsSection? _attachmentsSection;
    private readonly CardNotesSection? _notesSection;
    private readonly Func<string, Task<IReadOnlyList<CardNote>>>? _deleteNoteAsync;
    private readonly Button _deleteButton;
    private readonly List<TagDefinition> _availableTags;
    private readonly List<string> _selectedTagIds = [];
    private readonly Func<Control?, Task<IReadOnlyList<TagDefinition>?>>? _manageTagsAsync;
    private readonly Func<CardLiveEditPatch, Task>? _persistAsync;
    private readonly Func<Task>? _openSpecAsync;
    private readonly Func<IReadOnlyList<string>, string, Task<IReadOnlyList<CardAttachment>>>? _addAttachmentFilesAsync;
    private readonly Func<byte[], string, Task<CardAttachment?>>? _addAttachmentPasteAsync;
    private readonly Func<string, bool, Task>? _removeAttachmentAsync;
    private readonly Func<string, bool, Task>? _setAttachmentShowOnFaceAsync;
    private readonly Func<IReadOnlyList<string>, Task>? _reorderAttachmentsAsync;
    private readonly Func<IReadOnlyList<AttachmentCopySizing.Entry>, Control?, Task<bool>>? _confirmAttachmentCopyAsync;
    private readonly bool _useEffort;
    private readonly string? _effortSuffix;
    private readonly string? _cardId;
    private readonly Func<decimal?, Task>? _setInitialEstimateAsync;
    private readonly Func<AddWorkDialogResult, Task<WorkEntry?>>? _addWorkAsync;
    private readonly Func<string, AddWorkDialogResult, Task<WorkEntry?>>? _updateWorkAsync;
    private readonly Func<string, Task>? _deleteWorkAsync;
    private readonly Grid? _initialEstimatePanel;
    private readonly TextBox? _initialEstimateBox;
    private readonly StackPanel? _workPanel;
    private readonly TextBlock? _workTotalsText;
    private readonly StackPanel? _workEntriesHost;
    private readonly Button? _addWorkButton;
    private readonly List<WorkEntry> _workEntries = [];
    private decimal? _initialEstimate;
    private string? _backingDoc;
    private Popup? _addTagPopup;
    private LightDismissPopupSession<bool>? _session;
    private readonly SemaphoreSlim _persistGate = new(1, 1);
    private CancellationTokenSource? _persistCts;
    private bool _suppressPersist;
    private string? _lastPersistedSignature;

    public CardEditDialog()
        : this(
            projectRoot: ".",
            title: null,
            summary: null,
            backingDoc: null,
            selectedTagIds: null,
            availableTags: null,
            allowDelete: false,
            useCardArchive: true,
            specDocumentsDirectory: null,
            summaryDisplayLength: null,
            manageTagsAsync: null,
            persistAsync: null,
            openSpecAsync: null,
            stages: null,
            selectedStageId: null,
            useEffort: false,
            effortSuffix: null,
            cardId: null,
            initialEstimate: null,
            workEntries: null,
            setInitialEstimateAsync: null,
            addWorkAsync: null,
            updateWorkAsync: null,
            deleteWorkAsync: null,
            initialAttachments: null,
            addAttachmentFilesAsync: null,
            addAttachmentPasteAsync: null,
            removeAttachmentAsync: null,
            setAttachmentShowOnFaceAsync: null,
            confirmAttachmentCopyAsync: null,
            reorderAttachmentsAsync: null,
            notes: null,
            addNoteAsync: null,
            deleteNoteAsync: null)
    {
    }

    private CardEditDialog(
        string projectRoot,
        string? title,
        string? summary,
        string? backingDoc,
        IEnumerable<string>? selectedTagIds,
        IEnumerable<TagDefinition>? availableTags,
        bool allowDelete,
        bool useCardArchive,
        string? specDocumentsDirectory,
        int? summaryDisplayLength,
        Func<Control?, Task<IReadOnlyList<TagDefinition>?>>? manageTagsAsync,
        Func<CardLiveEditPatch, Task>? persistAsync,
        Func<Task>? openSpecAsync,
        IEnumerable<StageDefinition>? stages = null,
        string? selectedStageId = null,
        bool useEffort = false,
        string? effortSuffix = null,
        string? cardId = null,
        decimal? initialEstimate = null,
        IEnumerable<WorkEntry>? workEntries = null,
        Func<decimal?, Task>? setInitialEstimateAsync = null,
        Func<AddWorkDialogResult, Task<WorkEntry?>>? addWorkAsync = null,
        Func<string, AddWorkDialogResult, Task<WorkEntry?>>? updateWorkAsync = null,
        Func<string, Task>? deleteWorkAsync = null,
        IEnumerable<CardAttachment>? initialAttachments = null,
        Func<IReadOnlyList<string>, string, Task<IReadOnlyList<CardAttachment>>>? addAttachmentFilesAsync = null,
        Func<byte[], string, Task<CardAttachment?>>? addAttachmentPasteAsync = null,
        Func<string, bool, Task>? removeAttachmentAsync = null,
        Func<string, bool, Task>? setAttachmentShowOnFaceAsync = null,
        Func<IReadOnlyList<AttachmentCopySizing.Entry>, Control?, Task<bool>>? confirmAttachmentCopyAsync = null,
        Func<IReadOnlyList<string>, Task>? reorderAttachmentsAsync = null,
        IEnumerable<CardNote>? notes = null,
        Func<string, Task<IReadOnlyList<CardNote>>>? addNoteAsync = null,
        Func<string, Task<IReadOnlyList<CardNote>>>? deleteNoteAsync = null)
    {
        _deleteNoteAsync = deleteNoteAsync;
        _projectRoot = Path.GetFullPath(projectRoot);
        _specDocumentsDirectory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(specDocumentsDirectory);
        _summaryDisplayLength = DodaluBoardRules.NormalizeSummaryDisplayLength(
            summaryDisplayLength ?? DodaluState.DefaultSummaryDisplayLength);
        _manageTagsAsync = manageTagsAsync;
        _persistAsync = persistAsync;
        _openSpecAsync = openSpecAsync;
        _addAttachmentFilesAsync = addAttachmentFilesAsync;
        _addAttachmentPasteAsync = addAttachmentPasteAsync;
        _removeAttachmentAsync = removeAttachmentAsync;
        _setAttachmentShowOnFaceAsync = setAttachmentShowOnFaceAsync;
        _confirmAttachmentCopyAsync = confirmAttachmentCopyAsync;
        _reorderAttachmentsAsync = reorderAttachmentsAsync;
        _useEffort = useEffort;
        _effortSuffix = effortSuffix;
        _cardId = cardId;
        _setInitialEstimateAsync = setInitialEstimateAsync;
        _addWorkAsync = addWorkAsync;
        _updateWorkAsync = updateWorkAsync;
        _deleteWorkAsync = deleteWorkAsync;
        _initialEstimate = initialEstimate;
        if (workEntries is not null)
        {
            _workEntries.AddRange(workEntries.Select(entry => entry.Clone()));
        }

        _availableTags = (availableTags ?? [])
            .Select(CloneTag)
            .Where(tag => !string.IsNullOrWhiteSpace(tag.Title))
            .GroupBy(tag => tag.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _titleBox = this.FindControl<TextBox>("TitleBox")!;
        _selectedTagsPanel = this.FindControl<WrapPanel>("SelectedTagsPanel")!;
        _stagePanel = this.FindControl<StackPanel>("StagePanel")!;
        _stageBox = this.FindControl<Button>("StageBox")!;
        _specLinkButton = this.FindControl<Button>("SpecLinkButton")!;
        _browseBackingDocButton = this.FindControl<Button>("BrowseBackingDocButton")!;
        _clearSpecButton = this.FindControl<Button>("ClearSpecButton")!;
        _attachmentsSection = this.FindControl<CardAttachmentsSection>("AttachmentsSection");
        _notesSection = this.FindControl<CardNotesSection>("NotesSection");
        _deleteButton = this.FindControl<Button>("DeleteButton")!;
        _initialEstimatePanel = this.FindControl<Grid>("InitialEstimatePanel");
        _initialEstimateBox = this.FindControl<TextBox>("InitialEstimateBox");
        _workPanel = this.FindControl<StackPanel>("WorkPanel");
        _workTotalsText = this.FindControl<TextBlock>("WorkTotalsText");
        _workEntriesHost = this.FindControl<StackPanel>("WorkEntriesHost");
        if (_workEntriesHost is not null)
        {
            // Header + rows are separate Grids; share Auto column widths so
            // Date / Time / Spent / Remains line up like a real table.
            Grid.SetIsSharedSizeScope(_workEntriesHost, true);
        }

        _addWorkButton = this.FindControl<Button>("AddWorkButton");
        ConfigureRemoveButton(
            _deleteButton,
            useCardArchive ? TrashIconPath : CloseIconPath,
            useCardArchive ? "Archive card" : "Delete card");

        if (_useEffort)
        {
            MinWidth = 720;
            MaxWidth = 900;
            if (this.FindControl<Grid>("ContentGrid") is { } contentGrid)
            {
                contentGrid.ColumnDefinitions = new ColumnDefinitions("*,*");
            }

            if (_initialEstimatePanel is not null)
            {
                _initialEstimatePanel.IsVisible = true;
            }

            if (_workPanel is not null)
            {
                _workPanel.IsVisible = true;
            }
        }
        _summaryOverflowColorizer.Limit = _summaryDisplayLength;
        _summaryEditor = CreateSummaryEditor();
        _summaryChrome = new Border
        {
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 6, 8, 6),
            MinHeight = 88,
            Child = _summaryEditor
        };
        _summaryCountLabel = new TextBlock
        {
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 2, 0)
        };
        ToolTip.SetTip(
            _summaryCountLabel,
            "Characters vs board card summary display limit");

        var summaryHost = this.FindControl<Panel>("SummaryEditorHost")!;
        summaryHost.Children.Add(
            MarkdownSyntaxHelp.CreateShell(
                _summaryChrome,
                MarkdownSyntaxHelpScope.CardSummary,
                expandEditor: false,
                betweenEditorAndHelp: _summaryCountLabel,
                focusTarget: _summaryEditor));

        _suppressPersist = true;
        _titleBox.Text = title ?? "";
        _summaryEditor.Text = summary ?? "";
        _backingDoc = CardDocumentService.NormalizeSpecPath(backingDoc, _specDocumentsDirectory);
        _deleteButton.IsVisible = allowDelete;
        if (_initialEstimateBox is not null)
        {
            _initialEstimateBox.Text = _initialEstimate is { } estimate
                ? EffortFormat.FormatDisplay(estimate)
                : "";
            RefreshInitialEstimateEnabled();
        }

        _titleBox.MaxLength = DodaluState.MaxTitleLength;
        RefreshSpecChrome();
        ConfigureAttachmentsSection(initialAttachments);
        ConfigureNotesSection(notes, addNoteAsync);
        WireAttachmentPasteIntercept();
        RefreshSummaryCount();

        foreach (var tagId in selectedTagIds ?? [])
        {
            TrySelectExistingTagId(tagId);
        }

        RebuildSelectedTags();
        _stagePanel.IsVisible = StageComboHelper.Populate(
            _stageBox,
            stages,
            selectedStageId,
            onChanged: () => SchedulePersist(immediate: true)) > 0;
        _lastPersistedSignature = BuildSignature();
        _suppressPersist = false;

        _specLinkButton.Click += async (_, _) => await OnSpecLinkClickAsync();
        _browseBackingDocButton.Click += async (_, _) => await BrowseBackingDocAsync();
        _clearSpecButton.Click += async (_, _) => await ClearSpecAsync();
        _deleteButton.Click += (_, _) => _session?.Complete(true);
        _titleBox.TextChanged += (_, _) => SchedulePersist();
        _titleBox.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter)
            {
                return;
            }

            args.Handled = true;
            _session?.Complete(false);
        };
        _summaryEditor.TextChanged += (_, _) =>
        {
            RefreshSummaryCount();
            SchedulePersist();
        };

        if (_initialEstimateBox is not null)
        {
            _initialEstimateBox.LostFocus += async (_, _) => await PersistInitialEstimateAsync();
            _initialEstimateBox.KeyDown += async (_, args) =>
            {
                if (args.Key != Key.Enter)
                {
                    return;
                }

                args.Handled = true;
                await PersistInitialEstimateAsync();
            };
        }

        if (_addWorkButton is not null)
        {
            _addWorkButton.Click += async (_, _) => await AddWorkEntryAsync();
        }

        if (_useEffort)
        {
            RebuildWorkEntries();
        }

        ActualThemeVariantChanged += (_, _) =>
        {
            ApplyThemeBrushes();
            RebuildSelectedTags();
            StageComboHelper.RefreshDisplay(_stageBox);
            RefreshSpecChrome();
            RefreshSummaryCount();
        };
        ApplyThemeBrushes();
    }

    private TextEditor CreateSummaryEditor()
    {
        var editor = new TextEditor
        {
            MinHeight = 72,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            ShowLineNumbers = false,
            WordWrap = true,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            FontSize = 14,
            Document = new TextDocument(),
            // Prefer chrome focus (summary border), not Avalonia's inset white adorner.
            FocusAdorner = null
        };
        // Tab / Shift+Tab move focus out of the summary; Ctrl+I inserts a tab character.
        editor.Options.AcceptsTab = false;
        editor.Options.EnableHyperlinks = false;
        editor.Options.EnableEmailHyperlinks = false;
        editor.Options.AllowScrollBelowDocument = false;
        editor.TextArea.FocusAdorner = null;
        editor.TextArea.TextView.LineTransformers.Add(_summaryOverflowColorizer);
        editor.TextArea.AddHandler(
            InputElement.KeyDownEvent,
            OnSummaryKeyDown,
            RoutingStrategies.Tunnel);
        editor.TextArea.GotFocus += (_, _) => SetSummaryChromeFocused(true);
        editor.TextArea.LostFocus += (_, _) => SetSummaryChromeFocused(false);
        return editor;
    }

    private void OnSummaryKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.I
            || (e.KeyModifiers & KeyModifiers.Control) == 0
            || (e.KeyModifiers & KeyModifiers.Alt) != 0)
        {
            return;
        }

        // Ctrl+I → literal tab (AcceptsTab is false so plain Tab leaves the field).
        _summaryEditor.Document.Insert(_summaryEditor.CaretOffset, "\t");
        e.Handled = true;
    }

    private void SetSummaryChromeFocused(bool focused)
    {
        _summaryChrome.BorderBrush = focused
            ? DodaluBrand.AccentYellowBrush
            : DividerBrush();
        _summaryChrome.BorderThickness = new Thickness(focused ? 1.5 : 1);
    }

    private string? GetSummaryText()
    {
        var text = _summaryEditor.Text;
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private void RefreshSummaryCount()
    {
        var count = _summaryEditor.Text?.Length ?? 0;
        _summaryCountLabel.Text = $"{count}/{_summaryDisplayLength}";
        var over = count > _summaryDisplayLength;
        _summaryCountLabel.Foreground = over
            ? new SolidColorBrush(Color.Parse("#e35d6a"))
            : MutedBrush();
        _summaryOverflowColorizer.Limit = _summaryDisplayLength;
        _summaryOverflowColorizer.OverBrush = new SolidColorBrush(Color.Parse("#e35d6a"));
        _summaryEditor.TextArea.TextView.Redraw();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void FocusTitleBox()
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                _titleBox.Focus();
                _titleBox.SelectAll();
            },
            DispatcherPriority.Input);
    }

    private void TrySelectExistingTagId(string tagId)
    {
        if (string.IsNullOrWhiteSpace(tagId)
            || _selectedTagIds.Count >= DodaluState.MaxTagsPerCard
            || _selectedTagIds.Contains(tagId, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var match = _availableTags.FirstOrDefault(tag =>
            string.Equals(tag.Id, tagId, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return;
        }

        _selectedTagIds.Add(match.Id);
    }

    private void RebuildSelectedTags()
    {
        _selectedTagsPanel.Children.Clear();
        var selected = _selectedTagIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in _availableTags)
        {
            if (!selected.Contains(tag.Id))
            {
                continue;
            }

            selected.Remove(tag.Id);
            _selectedTagsPanel.Children.Add(CreateEditableTagChip(tag));
        }

        // Drop ids that are no longer in the catalog.
        if (selected.Count > 0)
        {
            _selectedTagIds.RemoveAll(id => selected.Contains(id));
        }

        if (_selectedTagIds.Count < DodaluState.MaxTagsPerCard)
        {
            _selectedTagsPanel.Children.Add(CreateAddTagChip());
        }
    }

    private Control CreateEditableTagChip(TagDefinition tag)
    {
        var ink = BoardColorPalette.ContrastingInk(tag.Color);
        var chip = CreateTagChipButton(
            content: new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 2,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = tag.Title,
                        FontSize = 11,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = ink,
                        VerticalAlignment = VerticalAlignment.Center
                    },
                    new TextBlock
                    {
                        Text = "×",
                        FontSize = 14,
                        Foreground = ink,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(2, -1, 0, 0)
                    }
                }
            },
            background: BoardColorPalette.BrushOrFallback(tag.Color, TagColorPalette.Default),
            borderBrush: Brushes.Transparent,
            borderThickness: new Thickness(0),
            padding: new Thickness(8, 2, 6, 2),
            tooltip: $"Remove {tag.Title}");
        chip.Click += (_, _) => RemoveSelectedTag(tag.Id);
        chip.KeyDown += (_, args) =>
        {
            if (args.Key is not (Key.Delete or Key.Back))
            {
                return;
            }

            RemoveSelectedTag(tag.Id);
            args.Handled = true;
        };
        return chip;
    }

    private Control CreateAddTagChip()
    {
        var chip = CreateTagChipButton(
            content: new TextBlock
            {
                Text = "+ Add",
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = MutedBrush(),
                VerticalAlignment = VerticalAlignment.Center
            },
            background: Brushes.Transparent,
            borderBrush: DividerBrush(),
            borderThickness: new Thickness(1),
            padding: new Thickness(10, 4),
            tooltip: "Add tag");
        chip.Click += (_, _) => ShowAddTagPopup(chip);
        return chip;
    }

    private void RemoveSelectedTag(string tagId)
    {
        _selectedTagIds.RemoveAll(id => string.Equals(id, tagId, StringComparison.OrdinalIgnoreCase));
        RebuildSelectedTags();
        SchedulePersist(immediate: true);
        FocusAddTagChip();
    }

    private void FocusAddTagChip()
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                var add = _selectedTagsPanel.Children.OfType<Button>().LastOrDefault();
                add?.Focus();
            },
            DispatcherPriority.Input);
    }

    private static Button CreateTagChipButton(
        object content,
        IBrush background,
        IBrush borderBrush,
        Thickness borderThickness,
        Thickness padding,
        string tooltip)
    {
        var chip = new Button
        {
            Content = content,
            Background = background,
            BorderBrush = borderBrush,
            BorderThickness = borderThickness,
            CornerRadius = new CornerRadius(10),
            Padding = padding,
            Margin = new Thickness(0, 0, 6, 6),
            MinHeight = 0,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            FocusAdorner = null
        };
        ToolTip.SetTip(chip, tooltip);
        chip.GotFocus += (_, _) =>
        {
            chip.BorderBrush = DodaluBrand.AccentYellowBrush;
            chip.BorderThickness = new Thickness(1.5);
        };
        chip.LostFocus += (_, _) =>
        {
            chip.BorderBrush = borderBrush;
            chip.BorderThickness = borderThickness;
        };
        return chip;
    }

    private void ShowAddTagPopup(Control launcher)
    {
        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return;
        }

        if (_addTagPopup is { IsOpen: true })
        {
            _addTagPopup.Close();
        }

        var available = _availableTags
            .Where(tag => !_selectedTagIds.Contains(tag.Id, StringComparer.OrdinalIgnoreCase))
            .ToList();

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        header.Children.Add(new TextBlock
        {
            Text = available.Count > 0 ? "Add a tag" : "No unused tags",
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });

        if (_manageTagsAsync is not null)
        {
            var gear = CreateGearButton();
            gear.Click += async (_, args) =>
            {
                args.Handled = true;
                _addTagPopup?.Close();
                await RunWithHostLightDismissDisabledAsync(async () =>
                {
                    // Anchor to this dialog — gear is torn down with the add-tag popup.
                    var updated = await _manageTagsAsync(this);
                    if (updated is null)
                    {
                        return;
                    }

                    ApplyManagedTags(updated);
                });
            };
            Grid.SetColumn(gear, 1);
            header.Children.Add(gear);
        }

        var chips = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var tag in available)
        {
            chips.Children.Add(CreatePickerTagChip(tag, () =>
            {
                TrySelectExistingTagId(tag.Id);
                RebuildSelectedTags();
                _addTagPopup?.Close();
                SchedulePersist(immediate: true);
            }));
        }

        if (available.Count == 0)
        {
            chips.Children.Add(new TextBlock
            {
                Text = _manageTagsAsync is null
                    ? "No tags available."
                    : "Use the gear to manage tags.",
                Opacity = 0.75,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
        }

        var content = new Border
        {
            Background = SurfaceBrush(),
            BorderBrush = DividerBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14),
            Child = new StackPanel
            {
                Spacing = 10,
                Children = { header, chips }
            }
        };
        content.MaxWidth = 420;

        _addTagPopup = LightDismissPopupHelper.ShowNear(
            owner,
            launcher,
            content,
            minWidth: 220,
            minHeight: 80,
            onClosed: () =>
            {
                _addTagPopup = null;
                FocusAddTagChip();
            });
        Dispatcher.UIThread.Post(
            () =>
            {
                var first = chips.Children.OfType<Button>().FirstOrDefault()
                    ?? (header.Children.OfType<Button>().FirstOrDefault());
                first?.Focus();
            },
            DispatcherPriority.Input);
    }

    private void ApplyManagedTags(IReadOnlyList<TagDefinition> updated)
    {
        _availableTags.Clear();
        _availableTags.AddRange(
            updated
                .Select(CloneTag)
                .Where(tag => !string.IsNullOrWhiteSpace(tag.Title))
                .GroupBy(tag => tag.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()));
        _selectedTagIds.RemoveAll(id =>
            !_availableTags.Any(tag => string.Equals(tag.Id, id, StringComparison.OrdinalIgnoreCase)));
        RebuildSelectedTags();
        SchedulePersist(immediate: true);
    }

    private Button CreateGearButton()
    {
        var button = new Button
        {
            Width = 28,
            MinWidth = 28,
            Height = 28,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new PathIcon
            {
                Data = Geometry.Parse(GearIconPath),
                Width = 16,
                Height = 16,
                Foreground = PrimaryBrush(),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        ToolTip.SetTip(button, "Board tags");
        return button;
    }

    private void ConfigureRemoveButton(Button button, string iconPath, string tooltip)
    {
        button.Content = new PathIcon
        {
            Data = Geometry.Parse(iconPath),
            Width = 16,
            Height = 16,
            Foreground = PrimaryBrush(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(button, tooltip);
    }

    private Control CreatePickerTagChip(TagDefinition tag, Action onPick)
    {
        var chip = CreateTagChipButton(
            content: new TextBlock
            {
                Text = tag.Title,
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = BoardColorPalette.ContrastingInk(tag.Color),
                VerticalAlignment = VerticalAlignment.Center
            },
            background: BoardColorPalette.BrushOrFallback(tag.Color, TagColorPalette.Default),
            borderBrush: Brushes.Transparent,
            borderThickness: new Thickness(0),
            padding: new Thickness(10, 4),
            tooltip: $"Add {tag.Title}");
        chip.Click += (_, _) => onPick();
        return chip;
    }

    private void RefreshSpecChrome()
    {
        var hasSpec = BackingDocumentConventions.IsVersionedMarkdownPath(_backingDoc);
        if (hasSpec)
        {
            var fileName = Path.GetFileNameWithoutExtension(_backingDoc);
            _specLinkButton.Content = new TextBlock
            {
                Text = fileName,
                TextDecorations = TextDecorations.Underline,
                Foreground = AccentBrush(),
                TextWrapping = TextWrapping.Wrap
            };
            ToolTip.SetTip(_specLinkButton, _backingDoc);
        }
        else
        {
            _specLinkButton.Content = new TextBlock
            {
                Text = "Add a spec for this card",
                TextDecorations = TextDecorations.Underline,
                Foreground = AccentBrush(),
                TextWrapping = TextWrapping.Wrap
            };
            ToolTip.SetTip(_specLinkButton, "Create a Markdown spec from the card title and summary");
        }

        _clearSpecButton.IsEnabled = hasSpec;
        _clearSpecButton.Opacity = hasSpec ? 1 : 0.4;
    }

    private IBrush AccentBrush() =>
        new SolidColorBrush(Color.Parse(IsDark ? "#8ab4ff" : "#1a5fb4"));

    private async Task OnSpecLinkClickAsync()
    {
        if (!BackingDocumentConventions.IsVersionedMarkdownPath(_backingDoc))
        {
            await CreateDefaultSpecAsync();
            return;
        }

        await FlushPersistAsync();
        if (_openSpecAsync is not null)
        {
            await _openSpecAsync();
        }
    }

    private async Task CreateDefaultSpecAsync()
    {
        var title = _titleBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(title))
        {
            var owner = ResolveOwnerWindow();
            if (owner is not null)
            {
                await RunWithHostLightDismissDisabledAsync(async () =>
                    await ConfirmDialog.ShowMessageAsync(
                        owner,
                        "Title required",
                        "Enter a card title before creating a spec document.",
                        "OK"));
            }

            return;
        }

        var relative = AllocateSpecRelativePath(title);
        var absolute = Path.GetFullPath(Path.Combine(
            _projectRoot,
            relative.Replace('/', Path.DirectorySeparatorChar)));
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        if (!File.Exists(absolute) || new FileInfo(absolute).Length == 0)
        {
            var summary = GetSummaryText();
            var markdown = CardDocumentService.BuildInitialSpecMarkdown(title, summary);
            await File.WriteAllTextAsync(absolute, markdown, Encoding.UTF8);
        }

        _backingDoc = relative;
        RefreshSpecChrome();
        SchedulePersist(immediate: true);
        await FlushPersistAsync();
        if (_openSpecAsync is not null)
        {
            await _openSpecAsync();
        }
    }

    private string AllocateSpecRelativePath(string title)
    {
        var directory = _specDocumentsDirectory;
        var stem = DodaluBoardRules.KebabFileName(title, fallback: "card");
        var relative = $"{directory}/{stem}.md";
        var n = 2;
        while (File.Exists(Path.Combine(
                   _projectRoot,
                   relative.Replace('/', Path.DirectorySeparatorChar))))
        {
            relative = $"{directory}/{stem}-{n}.md";
            n++;
        }

        return relative;
    }

    private async Task ClearSpecAsync()
    {
        if (!BackingDocumentConventions.IsVersionedMarkdownPath(_backingDoc))
        {
            return;
        }

        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return;
        }

        var pathToClear = _backingDoc!;
        var label = Path.GetFileNameWithoutExtension(pathToClear) ?? "spec";
        var choice = SpecClearChoice.Cancel;
        await RunWithHostLightDismissDisabledAsync(async () =>
        {
            choice = await SpecClearDialog.ShowAsync(owner, label, launcher: _clearSpecButton);
        });

        if (choice == SpecClearChoice.Cancel)
        {
            return;
        }

        if (choice == SpecClearChoice.DeleteFile)
        {
            TryDeleteBackingDocument(_projectRoot, pathToClear);
        }

        _backingDoc = null;
        RefreshSpecChrome();
        SchedulePersist(immediate: true);
        await FlushPersistAsync();
    }

    private void TryDeleteBackingDocument(string projectRoot, string? backingDoc)
    {
        // Prefer staging into the live window's undo service when available.
        if (ResolveOwnerWindow() is MainWindow main)
        {
            main.TryDeleteBackingDocumentForUndo(projectRoot, backingDoc);
            return;
        }

        BackingFileSnapshots.Delete(projectRoot, backingDoc);
    }

    private async Task BrowseBackingDocAsync()
    {
        var storage = ResolveStorageProvider();
        if (storage is null)
        {
            return;
        }

        await RunWithHostLightDismissDisabledAsync(async () =>
        {
            // Save picker allows choosing an existing file or typing a new name.
            var options = new FilePickerSaveOptions
            {
                Title = "Choose or create Spec Markdown document",
                DefaultExtension = "md",
                SuggestedFileName = SuggestSpecFileName(),
                FileTypeChoices =
                [
                    new FilePickerFileType("Markdown")
                    {
                        Patterns = ["*.md"]
                    }
                ]
            };

            var startFolder = await ResolvePickerStartFolderAsync(storage);
            if (startFolder is not null)
            {
                options.SuggestedStartLocation = startFolder;
            }

            var file = await storage.SaveFilePickerAsync(options);
            var path = file?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            if (!TryMakeProjectRelative(path, out var relative, out var error))
            {
                var owner = ResolveOwnerWindow();
                if (owner is not null)
                {
                    await ConfirmDialog.ShowMessageAsync(owner, "Invalid Spec path", error, "OK");
                }

                return;
            }

            _backingDoc = relative;
            RefreshSpecChrome();
            SchedulePersist(immediate: true);
        });
    }

    private string SuggestSpecFileName()
    {
        var current = CardDocumentService.NormalizeSpecPath(_backingDoc, _specDocumentsDirectory);
        if (!string.IsNullOrWhiteSpace(current))
        {
            return Path.GetFileName(current);
        }

        var title = _titleBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(title) || title.Equals("New card", StringComparison.OrdinalIgnoreCase))
        {
            return "card.md";
        }

        return DodaluBoardRules.KebabFileName(title) + ".md";
    }

    private async Task<IStorageFolder?> ResolvePickerStartFolderAsync(IStorageProvider storage)
    {
        var current = CardDocumentService.NormalizeSpecPath(_backingDoc, _specDocumentsDirectory);
        if (!string.IsNullOrWhiteSpace(current))
        {
            var absolute = Path.GetFullPath(Path.Combine(
                _projectRoot,
                current.Replace('/', Path.DirectorySeparatorChar)));
            var directory = Path.GetDirectoryName(absolute);
            if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
            {
                var folder = await storage.TryGetFolderFromPathAsync(directory);
                if (folder is not null)
                {
                    return folder;
                }
            }
        }

        var configured = Path.GetFullPath(Path.Combine(
            _projectRoot,
            _specDocumentsDirectory.Replace('/', Path.DirectorySeparatorChar)));
        Directory.CreateDirectory(configured);
        var cardsFolder = await storage.TryGetFolderFromPathAsync(configured);
        if (cardsFolder is not null)
        {
            return cardsFolder;
        }

        if (Directory.Exists(_projectRoot))
        {
            return await storage.TryGetFolderFromPathAsync(_projectRoot);
        }

        return null;
    }

    private bool TryMakeProjectRelative(string absolutePath, out string relative, out string error)
    {
        relative = "";
        error = "";
        var fullPath = Path.GetFullPath(absolutePath);
        var rootWithSep = _projectRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(fullPath, _projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            error = "Choose a Markdown file inside the project folder.";
            return false;
        }

        relative = NormalizeRelativePath(Path.GetRelativePath(_projectRoot, fullPath))!;
        if (!relative.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            error = "Backing documents must be Markdown files (.md).";
            return false;
        }

        if (relative.StartsWith($"{DodaluBoardStore.ReservedWorkspaceDirectoryName}/", StringComparison.OrdinalIgnoreCase))
        {
            error = $"Backing documents cannot live under {DodaluBoardStore.ReservedWorkspaceDirectoryName}/.";
            return false;
        }

        return true;
    }

    private void SchedulePersist(bool immediate = false)
    {
        if (_suppressPersist || _persistAsync is null)
        {
            return;
        }

        _persistCts?.Cancel();
        _persistCts?.Dispose();
        _persistCts = new CancellationTokenSource();
        var token = _persistCts.Token;
        _ = PersistDebouncedAsync(immediate, token);
    }

    private async Task PersistDebouncedAsync(bool immediate, CancellationToken token)
    {
        try
        {
            if (!immediate)
            {
                await Task.Delay(PersistDebounceMs, token);
            }

            await PersistAsync();
        }
        catch (OperationCanceledException)
        {
            // Newer edit superseded this persist.
        }
    }

    private async Task PersistAsync()
    {
        if (_persistAsync is null)
        {
            return;
        }

        await _persistGate.WaitAsync();
        try
        {
            var title = _titleBox.Text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(title))
            {
                return;
            }

            var summary = GetSummaryText();
            var backingDoc = CardDocumentService.NormalizeSpecPath(_backingDoc, _specDocumentsDirectory);
            if (!string.IsNullOrWhiteSpace(backingDoc))
            {
                if (Path.IsPathRooted(backingDoc)
                    || backingDoc.Contains(':', StringComparison.Ordinal)
                    || backingDoc.StartsWith($"{DodaluBoardStore.ReservedWorkspaceDirectoryName}/", StringComparison.OrdinalIgnoreCase)
                    || !backingDoc.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                    || !BackingDocumentConventions.IsVersionedMarkdownPath(backingDoc))
                {
                    return;
                }

                if (!string.Equals(_backingDoc, backingDoc, StringComparison.Ordinal))
                {
                    _backingDoc = backingDoc;
                    RefreshSpecChrome();
                }
            }
            else
            {
                _backingDoc = null;
            }

            var signature = BuildSignature(title, summary, backingDoc);
            if (string.Equals(signature, _lastPersistedSignature, StringComparison.Ordinal))
            {
                return;
            }

            var patch = new CardLiveEditPatch(
                title,
                summary,
                backingDoc,
                _selectedTagIds.ToArray(),
                StageComboHelper.SelectedStageId(_stageBox));
            await _persistAsync(patch);
            _lastPersistedSignature = signature;
        }
        finally
        {
            _persistGate.Release();
        }
    }

    private async Task FlushPersistAsync()
    {
        _persistCts?.Cancel();
        _persistCts?.Dispose();
        _persistCts = null;
        await PersistAsync();
    }

    private string BuildSignature() =>
        BuildSignature(
            _titleBox.Text?.Trim() ?? "",
            GetSummaryText(),
            CardDocumentService.NormalizeSpecPath(_backingDoc, _specDocumentsDirectory));

    private string BuildSignature(string title, string? summary, string? backingDoc)
    {
        var tags = string.Join('\u001f', _selectedTagIds);
        var stage = StageComboHelper.SelectedStageId(_stageBox) ?? "";
        return $"{title}\u001e{summary}\u001e{backingDoc}\u001e{tags}\u001e{stage}";
    }

    private async Task RunWithHostLightDismissDisabledAsync(Func<Task> action)
    {
        _session?.SetLightDismissEnabled(false);
        try
        {
            await action();
        }
        finally
        {
            if (_addTagPopup is not { IsOpen: true })
            {
                _session?.SetLightDismissEnabled(true);
            }
        }
    }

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

    private static TagDefinition CloneTag(TagDefinition tag)
    {
        return new TagDefinition
        {
            Id = tag.Id,
            Title = tag.Title,
            Color = tag.Color,
            ShowOnCards = tag.ShowOnCards
        };
    }

    private static string? NormalizeRelativePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        return path.Trim().Replace('\\', '/').TrimStart('/');
    }

    private void ApplyThemeBrushes()
    {
        _dialogRoot.Background = SurfaceBrush();
        _dialogRoot.BorderBrush = DividerBrush();
        if (_deleteButton.Content is PathIcon icon)
        {
            icon.Foreground = PrimaryBrush();
        }

        var dark = IsDark;
        _summaryChrome.Background = new SolidColorBrush(Color.Parse(dark ? "#1b212b" : "#ffffff"));
        _summaryChrome.BorderBrush = DividerBrush();
        _summaryEditor.Background = Brushes.Transparent;
        _summaryEditor.Foreground = PrimaryBrush();
        _summaryOverflowColorizer.OverBrush = new SolidColorBrush(Color.Parse("#e35d6a"));
        _summaryEditor.TextArea.TextView.Redraw();
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private IBrush SurfaceBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));

    private IBrush DividerBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#566173" : "#d8dee8"));

    private IBrush MutedBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#a8b1bf" : "#667085"));

    private IBrush PrimaryBrush() => new SolidColorBrush(Color.Parse(IsDark ? "#f7f9fc" : "#18202b"));

    private const string GearIconPath =
        "M19.43 12.98 C19.47 12.66 19.5 12.34 19.5 12 C19.5 11.66 19.47 11.33 19.42 11.02 L21.54 9.37 L19.54 5.91 L17.04 6.92 C16.52 6.52 15.97 6.2 15.34 5.95 L14.96 3.29 L10.96 3.29 L10.58 5.95 C9.96 6.2 9.39 6.53 8.89 6.92 L6.38 5.91 L4.38 9.37 L6.5 11.02 C6.45 11.34 6.42 11.67 6.42 12 C6.42 12.33 6.45 12.66 6.5 12.98 L4.38 14.63 L6.38 18.09 L8.89 17.08 C9.4 17.48 9.96 17.8 10.58 18.05 L10.96 20.71 L14.96 20.71 L15.34 18.05 C15.96 17.8 16.53 17.47 17.04 17.08 L19.54 18.09 L21.54 14.63 Z M12.96 15.5 C11.03 15.5 9.46 13.93 9.46 12 C9.46 10.07 11.03 8.5 12.96 8.5 C14.89 8.5 16.46 10.07 16.46 12 C16.46 13.93 14.89 15.5 12.96 15.5 Z";

    private const string TrashIconPath =
        "M6 19 C6 20.1 6.9 21 8 21 H16 C17.1 21 18 20.1 18 19 V7 H6 V19 Z M19 4 H15.5 L14.5 3 H9.5 L8.5 4 H5 V6 H19 V4 Z";

    private const string CloseIconPath =
        "M19 6.41 L17.59 5 L12 10.59 L6.41 5 L5 6.41 L10.59 12 L5 17.59 L6.41 19 L12 13.41 L17.59 19 L19 17.59 L13.41 12 Z";

    private void RefreshInitialEstimateEnabled()
    {
        if (_initialEstimateBox is null)
        {
            return;
        }

        var locked = CardWorkRules.HasWorkEntries(new CardWorkLog { Entries = _workEntries });
        _initialEstimateBox.IsEnabled = !locked;
        ToolTip.SetTip(
            _initialEstimateBox,
            locked
                ? "Initial effort estimate is locked while work entries exist."
                : "First remaining effort estimate before any work is logged.");
    }

    private async Task PersistInitialEstimateAsync()
    {
        if (!_useEffort || _setInitialEstimateAsync is null || _initialEstimateBox is null)
        {
            return;
        }

        if (!_initialEstimateBox.IsEnabled)
        {
            return;
        }

        decimal? next = null;
        if (!string.IsNullOrWhiteSpace(_initialEstimateBox.Text))
        {
            if (!EffortFormat.TryParse(_initialEstimateBox.Text, out var parsed))
            {
                _initialEstimateBox.Text = _initialEstimate is { } current
                    ? EffortFormat.FormatDisplay(current)
                    : "";
                return;
            }

            next = parsed;
        }

        if (next == _initialEstimate)
        {
            return;
        }

        try
        {
            await _setInitialEstimateAsync(next);
            _initialEstimate = next;
            _initialEstimateBox.Text = next is { } value ? EffortFormat.FormatDisplay(value) : "";
        }
        catch (Exception ex)
        {
            var owner = ResolveOwnerWindow();
            if (owner is not null)
            {
                await ConfirmDialog.ShowMessageAsync(owner, "Could not save estimate", ex.Message, "OK");
            }
        }
    }

    private void RebuildWorkEntries()
    {
        if (_workEntriesHost is null)
        {
            return;
        }

        _workEntriesHost.Children.Clear();
        RefreshWorkTotals();

        var ordered = CardWorkRules.OrderChronologically(_workEntries).Reverse().ToList();
        if (ordered.Count == 0)
        {
            _workEntriesHost.Children.Add(new TextBlock
            {
                Text = "No work entries yet.",
                Opacity = 0.7,
                FontSize = 12,
                Margin = new Thickness(0, 4, 0, 0)
            });
            RefreshInitialEstimateEnabled();
            return;
        }

        _workEntriesHost.Children.Add(CreateWorkTableHeader());
        foreach (var entry in ordered)
        {
            _workEntriesHost.Children.Add(CreateWorkEntryRow(entry));
        }

        RefreshInitialEstimateEnabled();
    }

    private void RefreshWorkTotals()
    {
        if (_workTotalsText is null)
        {
            return;
        }

        var log = new CardWorkLog { InitialEstimate = _initialEstimate, Entries = _workEntries };
        var spent = CardWorkRules.SpentTotalOf(log);
        var remaining = CardWorkRules.RemainingOf(log);
        var projected = CardWorkRules.ProjectedOf(log);
        var spentText = EffortFormat.FormatWithSuffix(spent, _effortSuffix);
        var remainingText = EffortFormat.FormatWithSuffix(remaining, _effortSuffix);
        var projectedText = EffortFormat.FormatWithSuffix(projected, _effortSuffix);
        _workTotalsText.Text =
            $"Spent {spentText}  ·  Remaining {remainingText}  ·  Projected {projectedText}";
    }

    private static ColumnDefinitions WorkTableColumns()
    {
        var columns = new ColumnDefinitions();
        columns.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star))
        {
            MinWidth = 88
        });
        columns.Add(new ColumnDefinition(GridLength.Auto)
        {
            SharedSizeGroup = "WorkTime",
            MinWidth = 48
        });
        columns.Add(new ColumnDefinition(GridLength.Auto)
        {
            SharedSizeGroup = "WorkSpent",
            MinWidth = 52
        });
        columns.Add(new ColumnDefinition(GridLength.Auto)
        {
            SharedSizeGroup = "WorkRemains",
            MinWidth = 60
        });
        return columns;
    }

    private Control CreateWorkTableHeader()
    {
        var header = new Grid
        {
            ColumnDefinitions = WorkTableColumns(),
            ColumnSpacing = 12,
            Margin = new Thickness(0, 2, 0, 4)
        };
        header.Children.Add(CreateWorkTableCell("Date", 0, muted: true, header: true));
        header.Children.Add(CreateWorkTableCell("Time", 1, muted: true, header: true, right: true));
        header.Children.Add(CreateWorkTableCell("Spent", 2, muted: true, header: true, right: true));
        header.Children.Add(CreateWorkTableCell("Remains", 3, muted: true, header: true, right: true));
        return header;
    }

    private Control CreateWorkEntryRow(WorkEntry entry)
    {
        var timePart = string.IsNullOrWhiteSpace(entry.Time) ? "—" : entry.Time!;
        var spent = EffortFormat.FormatWithSuffix(entry.Spent, _effortSuffix);
        var remaining = EffortFormat.FormatWithSuffix(entry.Remaining, _effortSuffix);

        var row = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(0, 5),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Grid
            {
                ColumnDefinitions = WorkTableColumns(),
                ColumnSpacing = 12,
                Children =
                {
                    CreateWorkTableCell(entry.Date, 0),
                    CreateWorkTableCell(timePart, 1, right: true),
                    CreateWorkTableCell(spent, 2, right: true),
                    CreateWorkTableCell(remaining, 3, right: true)
                }
            }
        };
        ToolTip.SetTip(row, "Edit work entry");
        row.PointerPressed += async (_, args) =>
        {
            if (!args.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
            {
                return;
            }

            args.Handled = true;
            await EditWorkEntryAsync(entry);
        };
        return row;
    }

    private static TextBlock CreateWorkTableCell(
        string text,
        int column,
        bool muted = false,
        bool header = false,
        bool right = false)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = header ? 11 : 12,
            FontWeight = header ? FontWeight.SemiBold : FontWeight.Normal,
            Opacity = muted ? 0.7 : 1,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left
        };
        Grid.SetColumn(block, column);
        return block;
    }

    private async Task AddWorkEntryAsync()
    {
        if (_addWorkAsync is null)
        {
            return;
        }

        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return;
        }

        await PersistInitialEstimateAsync();
        var previous = CardWorkRules.PreviousRemainingForAutofill(
            new CardWorkLog { InitialEstimate = _initialEstimate, Entries = _workEntries });
        var close = await RunWithHostLightDismissDisabledAsync(async () =>
            await AddWorkDialog.ShowAsync(owner, _addWorkButton, previous));
        if (close.Saved is null)
        {
            return;
        }

        try
        {
            var created = await _addWorkAsync(close.Saved);
            if (created is not null)
            {
                _workEntries.Add(created);
                RebuildWorkEntries();
            }
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(owner, "Could not add work", ex.Message, "OK");
        }
    }

    private async Task EditWorkEntryAsync(WorkEntry entry)
    {
        if (_updateWorkAsync is null)
        {
            return;
        }

        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return;
        }

        await PersistInitialEstimateAsync();
        // Autofill baseline: remaining before this entry (exclude it from the log).
        var others = _workEntries
            .Where(item => !string.Equals(item.Id, entry.Id, StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Clone())
            .ToList();
        var previous = CardWorkRules.PreviousRemainingForAutofill(
            new CardWorkLog { InitialEstimate = _initialEstimate, Entries = others });
        var close = await RunWithHostLightDismissDisabledAsync(async () =>
            await AddWorkDialog.ShowAsync(owner, _addWorkButton, previous, entry));
        if (close.Deleted)
        {
            await DeleteWorkEntryAsync(entry, confirm: true);
            return;
        }

        if (close.Saved is null)
        {
            return;
        }

        try
        {
            var updated = await _updateWorkAsync(entry.Id, close.Saved);
            if (updated is not null)
            {
                var index = _workEntries.FindIndex(item =>
                    string.Equals(item.Id, entry.Id, StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                {
                    _workEntries[index] = updated;
                }

                RebuildWorkEntries();
            }
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(owner, "Could not update work", ex.Message, "OK");
        }
    }

    private async Task DeleteWorkEntryAsync(WorkEntry entry, bool confirm = true)
    {
        if (_deleteWorkAsync is null)
        {
            return;
        }

        var owner = ResolveOwnerWindow();
        if (owner is null)
        {
            return;
        }

        if (confirm)
        {
            var confirmed = await RunWithHostLightDismissDisabledAsync(async () =>
                await ConfirmDialog.ShowAsync(
                    owner,
                    "Delete work entry?",
                    "Remove this work entry from the card log.",
                    "Delete",
                    "Cancel"));
            if (!confirmed)
            {
                return;
            }
        }

        try
        {
            await _deleteWorkAsync(entry.Id);
            _workEntries.RemoveAll(item =>
                string.Equals(item.Id, entry.Id, StringComparison.OrdinalIgnoreCase));
            RebuildWorkEntries();
        }
        catch (Exception ex)
        {
            await ConfirmDialog.ShowMessageAsync(owner, "Could not delete work", ex.Message, "OK");
        }
    }

    private async Task<T> RunWithHostLightDismissDisabledAsync<T>(Func<Task<T>> action)
    {
        _session?.SetLightDismissEnabled(false);
        try
        {
            return await action();
        }
        finally
        {
            _session?.SetLightDismissEnabled(true);
        }
    }

    /// <summary>
    /// Opens a live-edit popup. Returns <c>true</c> when Archive/Delete was chosen; otherwise dismissed.
    /// </summary>


    private void WireAttachmentPasteIntercept()
    {
        if (_attachmentsSection is null)
        {
            return;
        }

        // TextBox.Paste raises PastingFromClipboard synchronously before reading
        // clipboard text — cancel here, then attach or re-insert plain text.
        _titleBox.AddHandler(
            TextBox.PastingFromClipboardEvent,
            (_, e) =>
            {
                e.Handled = true;
                _ = PasteTitleOrAttachAsync();
            });

        // AvaloniaEdit paste is async; tunnel Ctrl+V and take over before the editor.
        _summaryEditor.AddHandler(
            InputElement.KeyDownEvent,
            (_, e) =>
            {
                var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
                    || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
                if (!ctrl || e.Key != Key.V || e.Handled)
                {
                    return;
                }

                e.Handled = true;
                _ = PasteSummaryOrAttachAsync();
            },
            RoutingStrategies.Tunnel);
    }

    private async Task PasteTitleOrAttachAsync()
    {
        if (_attachmentsSection is not null
            && await _attachmentsSection.TryPasteAttachmentAsync())
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        string? text;
        try
        {
            text = await clipboard.TryGetTextAsync();
        }
        catch (TimeoutException)
        {
            return;
        }

        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        InsertTextBoxText(_titleBox, text);
    }

    private async Task PasteSummaryOrAttachAsync()
    {
        if (_attachmentsSection is not null
            && await _attachmentsSection.TryPasteAttachmentAsync())
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        string? text;
        try
        {
            text = await clipboard.TryGetTextAsync();
        }
        catch (TimeoutException)
        {
            return;
        }

        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var document = _summaryEditor.Document;
        var selection = _summaryEditor.TextArea.Selection;
        if (!selection.IsEmpty && selection.SurroundingSegment is { } segment)
        {
            document.Replace(segment.Offset, segment.Length, text);
            _summaryEditor.CaretOffset = segment.Offset + text.Length;
            return;
        }

        document.Insert(_summaryEditor.CaretOffset, text);
    }

    private static void InsertTextBoxText(TextBox box, string text)
    {
        var value = box.Text ?? "";
        var start = Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, value.Length);
        var end = Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), 0, value.Length);
        var next = value.Remove(start, end - start).Insert(start, text);
        if (box.MaxLength > 0 && next.Length > box.MaxLength)
        {
            next = next[..box.MaxLength];
        }

        box.Text = next;
        box.CaretIndex = Math.Min(start + text.Length, box.Text?.Length ?? 0);
    }

    private void ConfigureNotesSection(
        IEnumerable<CardNote>? notes,
        Func<string, Task<IReadOnlyList<CardNote>>>? addNoteAsync)
    {
        if (_notesSection is null)
        {
            return;
        }

        if (addNoteAsync is null || string.IsNullOrWhiteSpace(_cardId))
        {
            _notesSection.IsVisible = false;
            return;
        }

        _notesSection.IsVisible = true;
        _notesSection.Configure(notes, addNoteAsync, _deleteNoteAsync);
    }

    private void ConfigureAttachmentsSection(IEnumerable<CardAttachment>? initialAttachments)
    {
        if (_attachmentsSection is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_cardId)
            || _addAttachmentFilesAsync is null
            || _addAttachmentPasteAsync is null
            || _removeAttachmentAsync is null)
        {
            _attachmentsSection.IsVisible = false;
            return;
        }

        _attachmentsSection.Configure(
            _projectRoot,
            _cardId,
            _specDocumentsDirectory,
            initialAttachments,
            _addAttachmentFilesAsync,
            _addAttachmentPasteAsync,
            _removeAttachmentAsync,
            setShowOnFaceAsync: _setAttachmentShowOnFaceAsync,
            confirmCopyAsync: _confirmAttachmentCopyAsync,
            reorderAttachmentsAsync: _reorderAttachmentsAsync,
            disableHostLightDismissAsync: async () =>
            {
                _session?.SetLightDismissEnabled(false);
                await Task.CompletedTask;
            },
            enableHostLightDismissAsync: async () =>
            {
                _session?.SetLightDismissEnabled(true);
                await Task.CompletedTask;
            });
    }

    public static async Task<bool> ShowLiveAsync(
        Window owner,
        string projectRoot,
        string title,
        string? summary,
        string? backingDoc,
        IEnumerable<string> selectedTagIds,
        IEnumerable<TagDefinition> availableTags,
        Control? launcher,
        Func<CardLiveEditPatch, Task> persistAsync,
        Func<Control?, Task<IReadOnlyList<TagDefinition>?>>? manageTagsAsync = null,
        Func<Task>? openSpecAsync = null,
        string? specDocumentsDirectory = null,
        int? summaryDisplayLength = null,
        bool allowDelete = true,
        bool useCardArchive = true,
        IEnumerable<StageDefinition>? stages = null,
        string? selectedStageId = null,
        bool useEffort = false,
        string? effortSuffix = null,
        string? cardId = null,
        decimal? initialEstimate = null,
        IEnumerable<WorkEntry>? workEntries = null,
        Func<decimal?, Task>? setInitialEstimateAsync = null,
        Func<AddWorkDialogResult, Task<WorkEntry?>>? addWorkAsync = null,
        Func<string, AddWorkDialogResult, Task<WorkEntry?>>? updateWorkAsync = null,
        Func<string, Task>? deleteWorkAsync = null,
        IEnumerable<CardAttachment>? initialAttachments = null,
        Func<IReadOnlyList<string>, string, Task<IReadOnlyList<CardAttachment>>>? addAttachmentFilesAsync = null,
        Func<byte[], string, Task<CardAttachment?>>? addAttachmentPasteAsync = null,
        Func<string, bool, Task>? removeAttachmentAsync = null,
        Func<string, bool, Task>? setAttachmentShowOnFaceAsync = null,
        Func<IReadOnlyList<AttachmentCopySizing.Entry>, Control?, Task<bool>>? confirmAttachmentCopyAsync = null,
        Func<IReadOnlyList<string>, Task>? reorderAttachmentsAsync = null,
        IEnumerable<CardNote>? notes = null,
        Func<string, Task<IReadOnlyList<CardNote>>>? addNoteAsync = null,
        Func<string, Task<IReadOnlyList<CardNote>>>? deleteNoteAsync = null)
    {
        var dialog = new CardEditDialog(
            projectRoot,
            title,
            summary,
            backingDoc,
            selectedTagIds,
            availableTags,
            allowDelete,
            useCardArchive,
            specDocumentsDirectory,
            summaryDisplayLength,
            manageTagsAsync,
            persistAsync,
            openSpecAsync,
            stages,
            selectedStageId,
            useEffort,
            effortSuffix,
            cardId,
            initialEstimate,
            workEntries,
            setInitialEstimateAsync,
            addWorkAsync,
            updateWorkAsync,
            deleteWorkAsync,
            initialAttachments,
            addAttachmentFilesAsync,
            addAttachmentPasteAsync,
            removeAttachmentAsync,
            setAttachmentShowOnFaceAsync,
            confirmAttachmentCopyAsync,
            reorderAttachmentsAsync,
            notes,
            addNoteAsync,
            deleteNoteAsync);
        var session = LightDismissPopupHelper.ShowNearAsync(
            owner,
            launcher,
            dialog,
            dismissResult: false,
            minWidth: useEffort ? 720 : 420,
            minHeight: 240);
        dialog._session = session;
        dialog.FocusTitleBox();
        var deleted = await session.Task;
        if (!deleted)
        {
            await dialog.FlushPersistAsync();
            if (useEffort)
            {
                await dialog.PersistInitialEstimateAsync();
            }
        }

        return deleted;
    }
}

public sealed record CardLiveEditPatch(
    string Title,
    string? Summary,
    string? BackingDoc,
    IReadOnlyList<string> TagIds,
    string? StageId);
