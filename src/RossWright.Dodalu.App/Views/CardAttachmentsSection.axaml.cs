using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed partial class CardAttachmentsSection : UserControl
{
    private const double ThumbGap = 20;
    private const double MinThumbSize = 48;
    private const double FileRowHeight = 28;
    private const int MaxVisibleFileRows = 4;
    private const double FilesScrollBarGutter = 16;
    private const double ChipSize = 22;
    private const double ChipRadius = 4;

    private readonly Border _dropHost;
    private readonly Button _addButton;
    private readonly Grid _thumbsHost;
    private readonly ScrollViewer _filesScroller;
    private readonly StackPanel _filesHost;
    private readonly List<CardAttachment> _attachments = [];

    private string _projectRoot = ".";
    private string _specDocumentsDirectory = DodaluState.DefaultSpecDocumentsDirectory;
    private string? _cardId;
    private Func<IReadOnlyList<string>, string, Task<IReadOnlyList<CardAttachment>>>? _addFilesAsync;
    private Func<byte[], string, Task<CardAttachment?>>? _addPasteAsync;
    private Func<string, bool, Task>? _removeAsync;
    private Func<string, bool, Task>? _setShowOnFaceAsync;
    private Func<IReadOnlyList<AttachmentCopySizing.Entry>, Control?, Task<bool>>? _confirmCopyAsync;
    private Func<IReadOnlyList<string>, Task>? _reorderAttachmentsAsync;
    private Func<Task>? _disableHostLightDismissAsync;
    private Func<Task>? _enableHostLightDismissAsync;
    private bool _dropHighlight;
    private Point? _attachDragStart;
    private PointerPressedEventArgs? _attachDragPressArgs;
    private string? _attachDragPayload;
    private Control? _attachDragVisual;

    public CardAttachmentsSection()
    {
        InitializeComponent();
        _dropHost = this.FindControl<Border>("DropHost")!;
        _addButton = this.FindControl<Button>("AddButton")!;
        _thumbsHost = this.FindControl<Grid>("ThumbsHost")!;
        _filesScroller = this.FindControl<ScrollViewer>("FilesScroller")!;
        _filesHost = this.FindControl<StackPanel>("FilesHost")!;

        DragDrop.SetAllowDrop(_dropHost, true);
        _dropHost.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        _dropHost.AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        _dropHost.AddHandler(DragDrop.DropEvent, OnDrop);
        DragDrop.SetAllowDrop(_thumbsHost, true);
        _thumbsHost.AddHandler(DragDrop.DragOverEvent, OnThumbsDragOver);
        _thumbsHost.AddHandler(DragDrop.DragLeaveEvent, OnThumbsDragLeave);
        _thumbsHost.AddHandler(DragDrop.DropEvent, OnThumbsDrop);
        _thumbsHost.SizeChanged += OnThumbsHostSizeChanged;
        _addButton.Click += async (_, _) => await BrowseAsync();
        KeyboardFocusNavigation.MarkTarget(_addButton);
        AddHandler(KeyDownEvent, OnKeyDown, handledEventsToo: true);
        ApplyDropChrome();
        RefreshList();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    public void Configure(
        string projectRoot,
        string? cardId,
        string? specDocumentsDirectory,
        IEnumerable<CardAttachment>? attachments,
        Func<IReadOnlyList<string>, string, Task<IReadOnlyList<CardAttachment>>> addFilesAsync,
        Func<byte[], string, Task<CardAttachment?>> addPasteAsync,
        Func<string, bool, Task> removeAsync,
        Func<string, bool, Task>? setShowOnFaceAsync = null,
        Func<IReadOnlyList<AttachmentCopySizing.Entry>, Control?, Task<bool>>? confirmCopyAsync = null,
        Func<IReadOnlyList<string>, Task>? reorderAttachmentsAsync = null,
        Func<Task>? disableHostLightDismissAsync = null,
        Func<Task>? enableHostLightDismissAsync = null)
    {
        _projectRoot = Path.GetFullPath(projectRoot);
        _specDocumentsDirectory = DodaluBoardRules.NormalizeSpecDocumentsDirectory(specDocumentsDirectory);
        _cardId = cardId;
        _addFilesAsync = addFilesAsync;
        _addPasteAsync = addPasteAsync;
        _removeAsync = removeAsync;
        _setShowOnFaceAsync = setShowOnFaceAsync;
        _confirmCopyAsync = confirmCopyAsync;
        _reorderAttachmentsAsync = reorderAttachmentsAsync;
        _disableHostLightDismissAsync = disableHostLightDismissAsync;
        _enableHostLightDismissAsync = enableHostLightDismissAsync;
        _attachments.Clear();
        if (attachments is not null)
        {
            _attachments.AddRange(attachments.Select(a => a.Clone()));
        }

        IsVisible = !string.IsNullOrWhiteSpace(cardId);
        RefreshList();
    }

    /// <summary>
    /// Attaches clipboard files/image when present. Returns true when paste was consumed
    /// (including when title/summary has focus — those fields don't accept files/images).
    /// </summary>
    public async Task<bool> TryPasteAttachmentAsync()
    {
        if (string.IsNullOrWhiteSpace(_cardId))
        {
            return false;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        var clipboard = topLevel?.Clipboard;
        if (clipboard is null)
        {
            return false;
        }

        var paths = await AttachmentInputPaths.FromClipboardAsync(clipboard);
        if (paths.Count > 0)
        {
            if (_addFilesAsync is null)
            {
                return false;
            }

            await AddFilesCoreAsync(paths, CardAttachmentSources.Drop);
            return true;
        }

        if (_addPasteAsync is null)
        {
            return false;
        }

        var bitmap = await clipboard.TryGetBitmapAsync();
        if (bitmap is null)
        {
            return false;
        }

        await using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        var bytes = stream.ToArray();
        if (bytes.Length == 0)
        {
            return false;
        }

        if (!await ConfirmPasteBytesAsync(bytes.Length))
        {
            return true;
        }

        var added = await _addPasteAsync(bytes, ".png");
        if (added is not null)
        {
            _attachments.Add(added.Clone());
            RefreshList();
        }

        return true;
    }

    private async void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl || e.Key != Key.V || e.Handled)
        {
            return;
        }

        if (await TryPasteAttachmentAsync())
        {
            e.Handled = true;
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var paths = AttachmentInputPaths.FromDataTransfer(e.DataTransfer);
        if (paths.Count == 0)
        {
            e.DragEffects = DragDropEffects.None;
            e.Handled = true;
            SetDropHighlight(false);
            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
        SetDropHighlight(true);
    }

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        SetDropHighlight(false);
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        SetDropHighlight(false);
        var paths = AttachmentInputPaths.FromDataTransfer(e.DataTransfer);
        if (paths.Count == 0)
        {
            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
        await AddFilesCoreAsync(paths, CardAttachmentSources.Drop);
    }

    private async Task BrowseAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add attachments",
            AllowMultiple = true
        });
        var paths = AttachmentInputPaths.FromStorageItems(files);
        if (paths.Count == 0)
        {
            return;
        }

        await AddFilesCoreAsync(paths, CardAttachmentSources.Browse);
    }

    private async Task AddFilesCoreAsync(IReadOnlyList<string> paths, string source)
    {
        if (_addFilesAsync is null || paths.Count == 0)
        {
            return;
        }

        var needsCopy = AttachmentCopySizing.PathsNeedingCopy(_projectRoot, paths);
        if (needsCopy.Count > 0
            && !await ConfirmCopyEntriesAsync(AttachmentCopySizing.Measure(needsCopy), launcher: null))
        {
            return;
        }

        var added = await _addFilesAsync(paths, source);
        foreach (var item in added)
        {
            _attachments.Add(item.Clone());
        }

        RefreshList();
    }

    private async Task<bool> ConfirmCopyEntriesAsync(
        IReadOnlyList<AttachmentCopySizing.Entry> entries,
        Control? launcher)
    {
        if (_confirmCopyAsync is null || entries.Count == 0)
        {
            return true;
        }

        if (_disableHostLightDismissAsync is not null)
        {
            await _disableHostLightDismissAsync();
        }

        try
        {
            return await _confirmCopyAsync(entries, launcher);
        }
        finally
        {
            if (_enableHostLightDismissAsync is not null)
            {
                await _enableHostLightDismissAsync();
            }
        }
    }

    private async Task<bool> ConfirmPasteBytesAsync(long byteCount) =>
        await ConfirmCopyEntriesAsync(
            [new AttachmentCopySizing.Entry("", "Pasted image", Math.Max(0, byteCount))],
            launcher: null);

    private void SetDropHighlight(bool on)
    {
        _dropHighlight = on;
        ApplyDropChrome();
    }

    private void ApplyDropChrome()
    {
        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        if (_dropHighlight)
        {
            _dropHost.Background = new SolidColorBrush(Color.Parse("#224c8bf5"));
            _dropHost.BorderBrush = new SolidColorBrush(Color.Parse("#4c8bf5"));
            _dropHost.BorderThickness = new Thickness(1.5);
            _dropHost.CornerRadius = new CornerRadius(6);
            _dropHost.Padding = new Thickness(4);
            return;
        }

        _dropHost.Background = Brushes.Transparent;
        _dropHost.BorderBrush = null;
        _dropHost.BorderThickness = new Thickness(0);
        _dropHost.CornerRadius = default;
        _dropHost.Padding = new Thickness(0);
        _ = dark;
    }

    private void RefreshList()
    {
        _thumbsHost.Children.Clear();
        _filesHost.Children.Clear();

        var thumbCount = 0;
        foreach (var attachment in _attachments)
        {
            if (IsImageAttachment(attachment) && thumbCount < CardAttachmentService.MaxVisibleThumbnails)
            {
                var tile = BuildImageTile(attachment, thumbCount);
                Grid.SetColumn(tile, thumbCount);
                _thumbsHost.Children.Add(tile);
                thumbCount++;
            }
            else
            {
                _filesHost.Children.Add(BuildFileRow(attachment));
            }
        }

        _thumbsHost.IsVisible = _thumbsHost.Children.Count > 0;
        if (_thumbsHost.IsVisible)
        {
            // Layout first so column widths are known, then make thumbs square.
            _thumbsHost.InvalidateMeasure();
            Dispatcher.UIThread.Post(SyncThumbSquares, DispatcherPriority.Loaded);
        }
        else
        {
            _thumbsHost.Height = double.NaN;
        }

        var fileCount = _filesHost.Children.Count;
        _filesScroller.IsVisible = fileCount > 0;
        if (fileCount > 0)
        {
            _filesScroller.Padding = new Thickness(0, 0, FilesScrollBarGutter, 0);
            var maxHeight = (MaxVisibleFileRows * FileRowHeight)
                + ((MaxVisibleFileRows - 1) * 4);
            _filesScroller.MaxHeight = maxHeight;
            _filesScroller.VerticalScrollBarVisibility = fileCount > MaxVisibleFileRows
                ? ScrollBarVisibility.Auto
                : ScrollBarVisibility.Disabled;
        }
    }

    private void OnThumbsHostSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (!_thumbsHost.IsVisible || _thumbsHost.Children.Count == 0)
        {
            return;
        }

        SyncThumbSquares();
    }

    /// <summary>
    /// Four equal columns + <see cref="ThumbGap"/> spacing fill the content width;
    /// each thumb is square to its column width (same side margins as other popup fields).
    /// </summary>
    private void SyncThumbSquares()
    {
        var width = _thumbsHost.Bounds.Width;
        if (width <= 0)
        {
            return;
        }

        var gaps = (CardAttachmentService.MaxVisibleThumbnails - 1) * ThumbGap;
        var size = Math.Max(MinThumbSize, Math.Floor((width - gaps) / CardAttachmentService.MaxVisibleThumbnails));
        _thumbsHost.Height = size;
        foreach (var tile in _thumbsHost.Children.OfType<Border>())
        {
            tile.Height = size;
            tile.MinHeight = size;
            tile.MaxHeight = size;
        }
    }

    private bool IsImageAttachment(CardAttachment attachment)
    {
        var absolute = ResolveAbsolute(attachment.Path);
        if (Directory.Exists(absolute))
        {
            return false;
        }

        return CardAttachmentService.IsImagePath(attachment.Path);
    }

    private string ResolveAbsolute(string relativePath) =>
        Path.GetFullPath(Path.Combine(_projectRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    private Control BuildImageTile(CardAttachment attachment, int thumbIndex)
    {
        var absolute = ResolveAbsolute(attachment.Path);
        var name = Path.GetFileName(attachment.Path.TrimEnd('/', '\\'));
        var missing = !File.Exists(absolute);
        var content = new Grid
        {
            ClipToBounds = true
        };

        if (missing)
        {
            content.Children.Add(BuildMissingThumb());
        }
        else
        {
            try
            {
                content.Children.Add(new Image
                {
                    Source = new Bitmap(absolute),
                    Stretch = Stretch.UniformToFill,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                });
            }
            catch
            {
                content.Children.Add(BuildMissingThumb());
                missing = true;
            }
        }

        var tip = missing ? $"{name} (missing)" : name;

        var hideableOverlays = new List<Border>();
        var remove = CreateOverlayChip(
            CreateOverlayPathIcon(CloseIconPath),
            HorizontalAlignment.Right,
            VerticalAlignment.Top,
            new Thickness(0, 3, 3, 0),
            "Remove");
        remove.Tag = "attachment-remove";
        KeyboardFocusNavigation.MarkTarget(remove, () => _ = RemoveAsync(attachment, remove, missing));
        remove.PointerPressed += async (_, e) =>
        {
            e.Handled = true;
            await RemoveAsync(attachment, remove, missing);
        };
        content.Children.Add(remove);
        hideableOverlays.Add(remove);

        if (!missing && _setShowOnFaceAsync is not null)
        {
            var face = BuildFaceToggle(attachment);
            content.Children.Add(face);
            if (attachment.ShowOnFace)
            {
                face.Opacity = 1;
                face.IsHitTestVisible = true;
            }
            else
            {
                hideableOverlays.Add(face);
            }
        }

        var tile = new Border
        {
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            Background = Brushes.Transparent,
            Cursor = missing ? Cursor.Default : new Cursor(StandardCursorType.Hand),
            Tag = NormalizeAttachmentPath(attachment.Path),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = content
        };
        KeyboardFocusNavigation.MarkTarget(tile, () =>
        {
            if (!missing)
            {
                FileShell.TryOpen(absolute);
            }
        });
        ToolTip.SetTip(tile, tip);
        WireAttachmentDrag(tile, attachment, tile, onClick: missing ? null : () => FileShell.TryOpen(absolute));
        WireThumbDropTarget(tile, thumbIndex);
        WireHoverRevealOverlays(tile, hideableOverlays);
        return tile;
    }

    private static void WireHoverRevealOverlays(Control host, IReadOnlyList<Border> overlays)
    {
        void Update()
        {
            var show = host.IsPointerOver || host.IsKeyboardFocusWithin;
            foreach (var chip in overlays)
            {
                chip.Opacity = show ? 1 : 0;
                // Keep hit-testing on while the host has focus so Tab can reach chips;
                // otherwise only while the pointer is over the thumb.
                chip.IsHitTestVisible = show;
            }
        }

        foreach (var chip in overlays)
        {
            chip.Opacity = 0;
            chip.IsHitTestVisible = false;
        }

        host.PointerEntered += (_, _) => Update();
        host.PointerExited += (_, _) => Update();
        host.GotFocus += (_, _) =>
        {
            // Thumb focused via Tab — enable chip hit-testing so the next Tab lands on them.
            foreach (var chip in overlays)
            {
                chip.IsHitTestVisible = true;
            }

            Update();
        };
        host.LostFocus += (_, _) => Update();
        foreach (var chip in overlays)
        {
            chip.GotFocus += (_, _) => Update();
            chip.LostFocus += (_, _) => Update();
            chip.PointerEntered += (_, _) => Update();
            chip.PointerExited += (_, _) => Update();
        }
    }

    private static Control BuildMissingThumb()
    {
        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        return new Border
        {
            Background = new SolidColorBrush(Color.Parse(dark ? "#3a4555" : "#e8edf4")),
            Child = new TextBlock
            {
                Text = "!",
                FontWeight = FontWeight.SemiBold,
                FontSize = 20,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.Parse("#8b2e2e"))
            }
        };
    }

    private Control BuildFileRow(CardAttachment attachment)
    {
        var absolute = ResolveAbsolute(attachment.Path);
        var fileName = Path.GetFileName(attachment.Path.TrimEnd('/', '\\'));
        var isDir = Directory.Exists(absolute);
        var missing = !File.Exists(absolute) && !isDir;
        var ext = FormatExtensionLabel(attachment.Path, isDir);
        var displayName = isDir
            ? fileName
            : Path.GetFileNameWithoutExtension(fileName);
        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = fileName;
        }

        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        var linkInk = Color.Parse(dark ? "#9ec1ff" : "#2458c9");
        var muted = Color.Parse(dark ? "#98a2b3" : "#667085");

        void OpenTarget()
        {
            if (missing)
            {
                return;
            }

            if (isDir)
            {
                FolderReveal.TryOpen(absolute);
            }
            else
            {
                FileShell.TryOpen(absolute);
            }
        }

        var typeBadge = BuildTypeBadge(ext, linkInk, dark, missing);
        var nameBlock = new TextBlock
        {
            Text = displayName,
            TextDecorations = TextDecorations.Underline,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Foreground = new SolidColorBrush(missing ? muted : linkInk)
        };
        var nameHost = new Border
        {
            Child = nameBlock,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(8, 0, 8, 0),
            MinWidth = 0,
            ClipToBounds = true,
            Background = Brushes.Transparent,
            Cursor = missing ? Cursor.Default : new Cursor(StandardCursorType.Hand)
        };
        if (missing)
        {
            ToolTip.SetTip(nameHost, $"{fileName} (missing)");
            ToolTip.SetTip(typeBadge, $"{fileName} (missing)");
        }
        else
        {
            ToolTip.SetTip(nameHost, fileName);
            ToolTip.SetTip(typeBadge, "Open");
            KeyboardFocusNavigation.MarkTarget(typeBadge, OpenTarget);
            KeyboardFocusNavigation.MarkTarget(nameHost, OpenTarget);
        }

        var remove = CreateOverlayChip(
            CreateOverlayPathIcon(CloseIconPath),
            HorizontalAlignment.Right,
            VerticalAlignment.Center,
            new Thickness(0),
            "Remove");
        remove.Tag = "attachment-remove";
        KeyboardFocusNavigation.MarkTarget(remove, () => _ = RemoveAsync(attachment, remove, missing));
        remove.PointerPressed += async (_, e) =>
        {
            e.Handled = true;
            await RemoveAsync(attachment, remove, missing);
        };

        var row = new Grid
        {
            Height = FileRowHeight,
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Cursor = missing ? Cursor.Default : new Cursor(StandardCursorType.Hand)
        };
        row.Children.Add(typeBadge);
        Grid.SetColumn(nameHost, 1);
        row.Children.Add(nameHost);
        Grid.SetColumn(remove, 2);
        row.Children.Add(remove);
        WireAttachmentDrag(
            row,
            attachment,
            row,
            onClick: missing ? null : OpenTarget);
        WireFileRowDropTarget(row, attachment.Path);
        return row;
    }

    private static string FormatExtensionLabel(string path, bool isDir)
    {
        if (isDir)
        {
            return "DIR";
        }

        var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(ext))
        {
            return "FILE";
        }

        return ext.Length <= 4 ? ext : ext[..4];
    }

    private static Border BuildTypeBadge(string ext, Color linkInk, bool dark, bool missing)
    {
        var background = Color.Parse(dark ? "#2a3340" : "#eef2f7");
        var border = Color.Parse(dark ? "#566173" : "#c8d0dc");
        return new Border
        {
            MinWidth = 36,
            Height = 22,
            Padding = new Thickness(6, 0),
            CornerRadius = new CornerRadius(ChipRadius),
            Background = new SolidColorBrush(background),
            BorderBrush = new SolidColorBrush(border),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = missing ? Cursor.Default : new Cursor(StandardCursorType.Hand),
            Child = new TextBlock
            {
                Text = ext,
                FontSize = 10,
                FontWeight = FontWeight.SemiBold,
                TextDecorations = TextDecorations.Underline,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(linkInk)
            }
        };
    }

    /// <summary>
    /// Square overlay chip (delete / face). Border — not Button — so Fluent
    /// pointer-over styles cannot blank nested icons on the tile.
    /// </summary>
    private static Border CreateOverlayChip(
        Control icon,
        HorizontalAlignment horizontal,
        VerticalAlignment vertical,
        Thickness margin,
        string tip,
        bool accent = false)
    {
        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        var background = accent
            ? Color.Parse("#fec33d")
            : Color.Parse(dark ? "#343d4a" : "#eef2f7");
        var border = Color.Parse(dark ? "#566173" : "#c8d0dc");
        var chip = new Border
        {
            Width = ChipSize,
            Height = ChipSize,
            MinWidth = ChipSize,
            MinHeight = ChipSize,
            CornerRadius = new CornerRadius(ChipRadius),
            Background = new SolidColorBrush(background),
            BorderBrush = new SolidColorBrush(border),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = horizontal,
            VerticalAlignment = vertical,
            Margin = margin,
            Cursor = new Cursor(StandardCursorType.Hand),
            ZIndex = 10,
            Child = new Viewbox
            {
                Width = ChipSize * 0.55,
                Height = ChipSize * 0.55,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = icon
            }
        };
        ToolTip.SetTip(chip, tip);
        return chip;
    }

    private static Control CreateOverlayPathIcon(string pathData, bool onAccent = false)
    {
        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        var ink = onAccent
            ? Color.Parse("#1b1f24")
            : Color.Parse(dark ? "#f7f9fc" : "#344054");
        return new Avalonia.Controls.Shapes.Path
        {
            Width = 24,
            Height = 24,
            Stretch = Stretch.Uniform,
            Fill = new SolidColorBrush(ink),
            Data = Geometry.Parse(pathData)
        };
    }

    private Border BuildFaceToggle(CardAttachment attachment)
    {
        var pinned = attachment.ShowOnFace;
        var toggle = CreateOverlayChip(
            CreateOverlayPathIcon(EyeIconPath, onAccent: pinned),
            HorizontalAlignment.Left,
            VerticalAlignment.Bottom,
            new Thickness(3, 0, 0, 3),
            pinned ? "Hide cover image" : "Use as cover image",
            accent: pinned);
        toggle.Tag = "attachment-face";
        KeyboardFocusNavigation.MarkTarget(toggle, () => _ = ToggleFaceAsync(attachment));
        toggle.PointerPressed += async (_, e) =>
        {
            e.Handled = true;
            await ToggleFaceAsync(attachment);
        };
        return toggle;
    }

    private async Task ToggleFaceAsync(CardAttachment attachment)
    {
        if (_setShowOnFaceAsync is null)
        {
            return;
        }

        var next = !attachment.ShowOnFace;
        await _setShowOnFaceAsync(attachment.Path, next);
        foreach (var item in _attachments)
        {
            item.ShowOnFace = next
                && string.Equals(item.Path, attachment.Path, StringComparison.OrdinalIgnoreCase);
        }

        RefreshList();
    }

    private static string NormalizeAttachmentPath(string path) =>
        BackingDocumentConventions.NormalizePath(path);

    private static string AttachmentDragPayload(string path) =>
        CardAttachmentDrag.Payload(path);

    private static bool TryParseAttachmentDragPayload(string? text, out string path) =>
        CardAttachmentDrag.TryParsePayload(text, out path);

    private void WireAttachmentDrag(
        Control handle,
        CardAttachment attachment,
        Control visual,
        Action? onClick = null)
    {
        var payload = AttachmentDragPayload(attachment.Path);
        handle.PointerPressed += (_, args) =>
        {
            if (args.Handled
                || !args.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            {
                return;
            }

            if (args.Source is Visual source && IsAttachmentDragExcluded(source, handle))
            {
                return;
            }

            _attachDragStart = args.GetPosition(handle);
            _attachDragPressArgs = args;
            _attachDragPayload = payload;
            _attachDragVisual = visual;
        };

        handle.PointerMoved += async (_, args) =>
        {
            if (_attachDragStart is null
                || _attachDragPressArgs is null
                || _attachDragPayload is null
                || !string.Equals(_attachDragPayload, payload, StringComparison.Ordinal)
                || !args.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            {
                return;
            }

            var delta = args.GetPosition(handle) - _attachDragStart.Value;
            if (Math.Abs(delta.X) < 6 && Math.Abs(delta.Y) < 6)
            {
                return;
            }

            var pressArgs = _attachDragPressArgs;
            _attachDragStart = null;
            _attachDragPressArgs = null;

            var data = new DataTransfer();
            data.Add(DataTransferItem.CreateText(payload));
            try
            {
                await DragDrop.DoDragDropAsync(pressArgs, data, DragDropEffects.Move);
            }
            finally
            {
                _attachDragPayload = null;
                _attachDragVisual = null;
            }
        };

        handle.PointerReleased += (_, args) =>
        {
            if (args.Source is Visual source && IsAttachmentDragExcluded(source, handle))
            {
                _attachDragStart = null;
                _attachDragPressArgs = null;
                _attachDragPayload = null;
                _attachDragVisual = null;
                return;
            }

            var wasPendingClick = _attachDragStart is not null
                && string.Equals(_attachDragPayload, payload, StringComparison.Ordinal);
            _attachDragStart = null;
            _attachDragPressArgs = null;
            _attachDragPayload = null;
            _attachDragVisual = null;
            if (wasPendingClick
                && args.InitialPressMouseButton == MouseButton.Left
                && onClick is not null)
            {
                onClick();
            }
        };
    }

    private static bool IsAttachmentDragExcluded(Visual source, Control dragHandle)
    {
        for (var current = source; current is not null; current = current.GetVisualParent())
        {
            if (ReferenceEquals(current, dragHandle))
            {
                return false;
            }

            if (current is Border { Tag: string tag }
                && string.Equals(tag, "attachment-remove", StringComparison.Ordinal))
            {
                return true;
            }

            if (current is Border { Tag: string faceTag }
                && string.Equals(faceTag, "attachment-face", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void WireThumbDropTarget(Control target, int thumbIndex)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (!TryGetReorderDrag(e.DataTransfer, out string? _))
            {
                return;
            }

            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
            SetThumbDropHighlight(target, true);
        });
        target.AddHandler(DragDrop.DragLeaveEvent, (_, _) => SetThumbDropHighlight(target, false));
        target.AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            SetThumbDropHighlight(target, false);
            if (!TryGetReorderDrag(e.DataTransfer, out var draggedPath))
            {
                return;
            }

            e.Handled = true;
            await ApplyThumbSlotDropAsync(draggedPath, thumbIndex);
        });
    }

    private void WireFileRowDropTarget(Control target, string beforePath)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (!TryGetReorderDrag(e.DataTransfer, out string? _))
            {
                return;
            }

            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
        });
        target.AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            if (!TryGetReorderDrag(e.DataTransfer, out var draggedPath))
            {
                return;
            }

            e.Handled = true;
            await MoveAttachmentBeforeAsync(draggedPath, beforePath);
        });
    }

    private void OnThumbsDragOver(object? sender, DragEventArgs e)
    {
        if (!TryGetReorderDrag(e.DataTransfer, out _))
        {
            return;
        }

        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void OnThumbsDragLeave(object? sender, DragEventArgs e)
    {
        foreach (var child in _thumbsHost.Children.OfType<Border>())
        {
            SetThumbDropHighlight(child, false);
        }
    }

    private async void OnThumbsDrop(object? sender, DragEventArgs e)
    {
        foreach (var child in _thumbsHost.Children.OfType<Border>())
        {
            SetThumbDropHighlight(child, false);
        }

        if (!TryGetReorderDrag(e.DataTransfer, out var draggedPath))
        {
            return;
        }

        e.Handled = true;
        var thumbSlot = _thumbsHost.Children.Count;
        await ApplyThumbSlotDropAsync(draggedPath, thumbSlot);
    }

    private static void SetThumbDropHighlight(Control target, bool on)
    {
        if (target is not Border thumb)
        {
            return;
        }

        thumb.BorderBrush = on
            ? new SolidColorBrush(Color.Parse("#4c8bf5"))
            : null;
        thumb.BorderThickness = on ? new Thickness(2) : new Thickness(0);
    }

    private bool TryGetReorderDrag(IDataTransfer? dataTransfer, out string path)
    {
        var text = dataTransfer?.TryGetText() as string;
        return TryParseAttachmentDragPayload(text, out path);
    }

    private async Task ApplyThumbSlotDropAsync(string draggedPath, int thumbSlotIndex)
    {
        var normalized = NormalizeAttachmentPath(draggedPath);
        var dragged = _attachments.FirstOrDefault(a =>
            string.Equals(NormalizeAttachmentPath(a.Path), normalized, StringComparison.OrdinalIgnoreCase));
        if (dragged is null || !IsImageAttachment(dragged))
        {
            return;
        }

        _attachments.Remove(dragged);

        var imageIndices = new List<int>();
        for (var i = 0; i < _attachments.Count; i++)
        {
            if (IsImageAttachment(_attachments[i]))
            {
                imageIndices.Add(i);
            }
        }

        var slot = Math.Clamp(thumbSlotIndex, 0, CardAttachmentService.MaxVisibleThumbnails);
        var insertAt = slot <= 0
            ? imageIndices.Count > 0 ? imageIndices[0] : 0
            : slot >= imageIndices.Count
                ? imageIndices.Count > 0 ? imageIndices[^1] + 1 : 0
                : imageIndices[slot];

        _attachments.Insert(insertAt, dragged);
        await PersistReorderAsync();
        RefreshList();
    }

    private async Task MoveAttachmentBeforeAsync(string draggedPath, string beforePath)
    {
        var draggedNorm = NormalizeAttachmentPath(draggedPath);
        var beforeNorm = NormalizeAttachmentPath(beforePath);
        if (string.Equals(draggedNorm, beforeNorm, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var draggedIdx = _attachments.FindIndex(a =>
            string.Equals(NormalizeAttachmentPath(a.Path), draggedNorm, StringComparison.OrdinalIgnoreCase));
        if (draggedIdx < 0)
        {
            return;
        }

        var item = _attachments[draggedIdx];
        _attachments.RemoveAt(draggedIdx);

        var beforeIdx = _attachments.FindIndex(a =>
            string.Equals(NormalizeAttachmentPath(a.Path), beforeNorm, StringComparison.OrdinalIgnoreCase));
        if (beforeIdx < 0)
        {
            _attachments.Add(item);
        }
        else
        {
            _attachments.Insert(beforeIdx, item);
        }

        await PersistReorderAsync();
        RefreshList();
    }

    private async Task PersistReorderAsync()
    {
        if (_reorderAttachmentsAsync is null)
        {
            return;
        }

        await _reorderAttachmentsAsync(_attachments.Select(a => a.Path).ToList());
    }

    private async Task RemoveAsync(CardAttachment attachment, Control launcher, bool missing)
    {
        if (_removeAsync is null)
        {
            return;
        }

        var owner = this.FindAncestorOfType<Window>()
            ?? TopLevel.GetTopLevel(this) as Window;
        if (owner is null)
        {
            return;
        }

        var managed = !missing
            && !string.IsNullOrWhiteSpace(_cardId)
            && CardAttachmentService.IsDodaluManagedPath(
                _specDocumentsDirectory,
                _cardId!,
                attachment.Path);

        bool deleteFile;
        if (!managed)
        {
            deleteFile = false;
        }
        else
        {
            if (_disableHostLightDismissAsync is not null)
            {
                await _disableHostLightDismissAsync();
            }

            AttachmentClearChoice choice;
            try
            {
                var fromPaste = string.Equals(
                    attachment.Source,
                    CardAttachmentSources.Paste,
                    StringComparison.OrdinalIgnoreCase);
                choice = await AttachmentClearDialog.ShowAsync(
                    owner,
                    Path.GetFileName(attachment.Path.TrimEnd('/', '\\')),
                    fromPaste,
                    launcher: launcher);
            }
            finally
            {
                if (_enableHostLightDismissAsync is not null)
                {
                    await _enableHostLightDismissAsync();
                }
            }

            if (choice == AttachmentClearChoice.Cancel)
            {
                return;
            }

            deleteFile = choice == AttachmentClearChoice.DeleteFile;
        }

        await _removeAsync(attachment.Path, deleteFile);
        _attachments.RemoveAll(item =>
            string.Equals(item.Path, attachment.Path, StringComparison.OrdinalIgnoreCase));
        RefreshList();
    }

    private const string CloseIconPath =
        "M19 6.41 L17.59 5 L12 10.59 L6.41 5 L5 6.41 L10.59 12 L5 17.59 L6.41 19 L12 13.41 L17.59 19 L19 17.59 L13.41 12 Z";

    private const string EyeIconPath =
        "M12 4.5 C7 4.5 2.73 7.61 1 12 C2.73 16.39 7 19.5 12 19.5 S21.27 16.39 23 12 C21.27 7.61 17 4.5 12 4.5 Z M12 17 C9.24 17 7 14.76 7 12 S9.24 7 12 7 S17 9.24 17 12 S14.76 17 12 17 Z M12 9 C10.34 9 9 10.34 9 12 S10.34 15 12 15 S15 13.66 15 12 S13.66 9 12 9 Z";
}
