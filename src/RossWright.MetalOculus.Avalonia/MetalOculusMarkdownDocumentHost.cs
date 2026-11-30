using System.Diagnostics;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.TextMate;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using MarkView.Avalonia;
using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.SyntaxHighlighting;
using TextMateSharp.Grammars;

namespace RossWright.MetalOculus.Avalonia;

/// <summary>
/// Preview-by-default MarkView surface with optional AvaloniaEdit split editing.
/// </summary>
public sealed class MetalOculusMarkdownDocumentHost : UserControl
{
    private const string AttachmentDragPrefix = "dodalu-card-attachment:";

    private static readonly Regex InlineProjectDocumentReference = new(
        @"`(?<path>(?:\.\/)?[^\s`]+\.md(?:#[^\s`]*)?)`",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly MarkdownPipeline HeadingPipeline = new MarkdownPipelineBuilder()
        .UseSupportedExtensions()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .Build();

    private readonly Grid _root;
    private readonly Grid _split;
    private readonly Border _editorChrome;
    private readonly Grid _previewHost;
    private readonly MarkdownViewer _markdownViewer;
    private readonly Button _editToggle;
    private TextEditor? _editor;
    private CancellationTokenSource? _previewDebounce;
    private CancellationTokenSource? _saveDebounce;
    private RegistryOptions? _registryOptions;
    private TextMate.Installation? _textMate;
    private bool _isEditing;
    private bool _updatingEditorText;
    private bool _isDirty;
    private bool _isEditable = true;
    private string _markdown = string.Empty;
    private string? _previewProjectRoot;
    private string? _previewSpecAbsolutePath;
    private Func<Task<string?>>? _pasteMarkdownAsync;
    private Func<IDataTransfer?, Task<string?>>? _attachmentDropMarkdownAsync;
    private Func<IDataTransfer?, bool>? _attachmentDropCanAccept;
    private string? _initialAnchor;
    private int _pendingAlignLine;
    private double _pendingAlignOffsetY = double.NaN;
    private EventHandler? _pendingAlignLayoutHandler;
    private int _alignGeneration;

    public MetalOculusMarkdownDocumentHost()
    {
        MinWidth = 320;
        MinHeight = 420;
        ClipToBounds = true;

        _editorChrome = new Border
        {
            IsVisible = false,
            ClipToBounds = true,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(18, 10, 18, 10)
        };

        _markdownViewer = new MarkdownViewer
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _markdownViewer.Pipeline = HeadingPipeline;
        _markdownViewer.Extensions.Add(new LocalFileImageExtension());
        _markdownViewer.UseTextMateHighlighting();
        _markdownViewer.LinkClicked += OnLinkClicked;

        _editToggle = CreateEditToggleButton();
        _editToggle.Click += (_, _) => SetEditing(!_isEditing);

        _previewHost = new Grid
        {
            Children =
            {
                _markdownViewer,
                _editToggle
            }
        };

        _split = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*"),
            Children =
            {
                _editorChrome,
                _previewHost
            }
        };
        Grid.SetColumn(_previewHost, 0);

        _root = new Grid { Children = { _split } };
        Content = _root;

        KeyDown += OnHostKeyDown;
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    public MetalOculusMarkdownDocumentHost(string markdown, string? initialAnchor = null)
        : this()
    {
        SetMarkdown(markdown, initialAnchor);
    }

    public event EventHandler<MarkdownDocumentNavigationRequestedEventArgs>? NavigationRequested;
    public event EventHandler<MarkdownDocumentSaveRequestedEventArgs>? SaveRequested;

    public bool IsEditing => _isEditing;
    public bool IsDirty => _isDirty;

    /// <summary>
    /// When set, Ctrl+V in edit mode tries this before plain-text paste.
    /// Return Markdown to insert at the caret, or null to paste clipboard text.
    /// </summary>
    public Func<Task<string?>>? PasteMarkdownAsync
    {
        get => _pasteMarkdownAsync;
        set => _pasteMarkdownAsync = value;
    }

    /// <summary>
    /// When set, dropping an attachment onto the editor inserts returned Markdown
    /// instead of raw paths.
    /// </summary>
    public Func<IDataTransfer?, Task<string?>>? AttachmentDropMarkdownAsync
    {
        get => _attachmentDropMarkdownAsync;
        set => _attachmentDropMarkdownAsync = value;
    }

    /// <summary>
    /// Optional predicate for attachment drops (e.g. project-relative file paths).
    /// When unset, only internal attachment-drag payloads are accepted.
    /// </summary>
    public Func<IDataTransfer?, bool>? AttachmentDropCanAccept
    {
        get => _attachmentDropCanAccept;
        set => _attachmentDropCanAccept = value;
    }

    /// <summary>
    /// Builds Markdown for a project-relative attachment path (from internal drag payloads).
    /// </summary>
    public Func<string, string?>? BuildMarkdownForAttachmentPath
    {
        get => _buildMarkdownForAttachmentPath;
        set => _buildMarkdownForAttachmentPath = value;
    }

    private Func<string, string?>? _buildMarkdownForAttachmentPath;

    /// <summary>
    /// Resolves local image paths in preview against the project tree and spec folder.
    /// </summary>
    public void SetPreviewContext(string projectRoot, string specAbsolutePath)
    {
        _previewProjectRoot = string.IsNullOrWhiteSpace(projectRoot) ? null : projectRoot;
        _previewSpecAbsolutePath = string.IsNullOrWhiteSpace(specAbsolutePath) ? null : specAbsolutePath;
        if (!string.IsNullOrWhiteSpace(_previewProjectRoot))
        {
            var rootFull = Path.GetFullPath(_previewProjectRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            _markdownViewer.BaseUri = new Uri(rootFull);
        }

        ApplyPreviewMarkdown(_markdown, scrollToInitialAnchor: false);
    }

    /// <summary>
    /// When false, the edit toggle is hidden and the host stays preview-only.
    /// </summary>
    public bool IsEditable
    {
        get => _isEditable;
        set
        {
            _isEditable = value;
            _editToggle.IsVisible = value;
            if (!value && _isEditing)
            {
                SetEditing(false);
            }
        }
    }

    internal int PendingAlignLine => _pendingAlignLine;
    internal double PendingAlignOffsetY => _pendingAlignOffsetY;

    public string Markdown
    {
        get => _isEditing && _editor is not null ? _editor.Text : _markdown;
        set => SetMarkdown(value, _initialAnchor);
    }

    public void SetMarkdown(string? markdown, string? initialAnchor = null)
    {
        _markdown = markdown ?? string.Empty;
        _initialAnchor = initialAnchor;
        _isDirty = false;
        ApplyPreviewMarkdown(_markdown, scrollToInitialAnchor: true);
        SyncEditorText(_markdown);
    }

    public void MarkSaved(string? markdown = null)
    {
        if (markdown is not null)
        {
            _markdown = markdown;
        }
        else if (_isEditing && _editor is not null)
        {
            _markdown = _editor.Text;
        }

        _isDirty = false;
    }

    public async Task FlushSaveAsync()
    {
        CancelDebounce(ref _saveDebounce);
        if (!_isDirty)
        {
            return;
        }

        var markdown = Markdown;
        var args = new MarkdownDocumentSaveRequestedEventArgs(markdown);
        SaveRequested?.Invoke(this, args);
        if (args.SaveTask is not null)
        {
            await args.SaveTask;
        }
    }

    public void SetEditing(bool editing)
    {
        if (!IsEditable)
        {
            editing = false;
        }

        if (_isEditing == editing)
        {
            return;
        }

        if (!editing)
        {
            _ = FlushSaveAsync();
            if (_editor is not null)
            {
                _markdown = _editor.Text;
            }

            ApplyPreviewMarkdown(_markdown, scrollToInitialAnchor: false);
        }
        else
        {
            EnsureEditor();
            SyncEditorText(_markdown);
        }

        _isEditing = editing;
        ApplyEditToggleChrome();

        if (editing)
        {
            _split.ColumnDefinitions = new ColumnDefinitions("*,*");
            _editorChrome.IsVisible = true;
            Grid.SetColumn(_editorChrome, 0);
            Grid.SetColumn(_previewHost, 1);
            Dispatcher.UIThread.Post(() => _editor?.Focus());
        }
        else
        {
            _split.ColumnDefinitions = new ColumnDefinitions("*");
            _editorChrome.IsVisible = false;
            Grid.SetColumn(_previewHost, 0);
        }
    }

    internal void ScrollSourceLineIntoView(int sourceLine, double viewportOffsetY)
    {
        _pendingAlignLine = Math.Max(1, sourceLine);
        _pendingAlignOffsetY = double.IsFinite(viewportOffsetY) ? Math.Max(0, viewportOffsetY) : 0;
        SchedulePendingAlign(ApplyPendingSourceLineAlign);
    }

    internal void TryUpdatePreviewMarkdown(string? markdown)
    {
        _markdown = markdown ?? string.Empty;
        _initialAnchor = null;
        ApplyPreviewMarkdown(_markdown, scrollToInitialAnchor: false);
        SchedulePendingAlign(ApplyPendingSourceLineAlign);
    }

    internal static string? FindHeadingAnchorForSourceLine(string markdown, int sourceLine)
    {
        if (sourceLine < 1 || string.IsNullOrEmpty(markdown))
        {
            return null;
        }

        var document = Markdig.Markdown.Parse(markdown, HeadingPipeline);
        string? best = null;
        var bestLine = -1;
        var target = sourceLine - 1;
        foreach (var heading in document.Descendants<HeadingBlock>())
        {
            if (heading.Line > target || heading.Line < bestLine)
            {
                continue;
            }

            var id = heading.GetAttributes().Id;
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            best = id;
            bestLine = heading.Line;
        }

        return best;
    }

    internal static string LinkifyProjectDocumentReferences(string markdown)
    {
        return InlineProjectDocumentReference.Replace(markdown, match =>
        {
            var path = match.Groups["path"].Value.Trim();
            return $"[`{path}`]({path})";
        });
    }

    private void ApplyPreviewMarkdown(string markdown, bool scrollToInitialAnchor)
    {
        var rendered = LinkifyProjectDocumentReferences(markdown);
        if (!string.IsNullOrWhiteSpace(_previewProjectRoot)
            && !string.IsNullOrWhiteSpace(_previewSpecAbsolutePath))
        {
            rendered = MarkdownLocalResourceResolver.LinkifyLocalImages(
                rendered,
                _previewProjectRoot,
                _previewSpecAbsolutePath);
        }

        if (!string.Equals(_markdownViewer.Markdown, rendered, StringComparison.Ordinal))
        {
            _markdownViewer.Markdown = rendered;
        }

        if (scrollToInitialAnchor && !string.IsNullOrWhiteSpace(_initialAnchor))
        {
            SchedulePendingAlign(() => TryScrollToAnchor(_initialAnchor!));
        }
    }

    private void EnsureEditor()
    {
        if (_editor is not null)
        {
            return;
        }

        _editor = CreateEditor();
        _editor.AddHandler(
            InputElement.KeyDownEvent,
            OnHostKeyDown,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        WireEditorAttachmentIntercept(_editor);
        _editorChrome.Child = MarkdownSyntaxHelp.CreateShell(
            _editor,
            MarkdownSyntaxHelpScope.Document,
            expandEditor: true,
            helpButtonSize: 26);
        WireEditorDropTargets(_editor, _editorChrome);
        _editor.TextChanged += OnEditorTextChanged;

        EnsureTextMate();
        ApplyTheme();
        SyncEditorText(_markdown);
    }

    private void SyncEditorText(string markdown)
    {
        if (_editor is null)
        {
            return;
        }

        _updatingEditorText = true;
        try
        {
            if (_editor.Document is null)
            {
                _editor.Document = new TextDocument(markdown);
            }
            else if (!string.Equals(_editor.Text, markdown, StringComparison.Ordinal))
            {
                _editor.Document.Text = markdown;
            }
        }
        finally
        {
            _updatingEditorText = false;
        }
    }

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (_updatingEditorText || !_isEditing)
        {
            return;
        }

        _isDirty = true;
        QueuePreviewRefresh();
        QueueSave();
    }

    private void QueuePreviewRefresh()
    {
        var token = RestartDebounce(ref _previewDebounce);
        _ = DebounceAsync(token, 150, RefreshPreviewFromEditor);
    }

    private void QueueSave()
    {
        var token = RestartDebounce(ref _saveDebounce);
        _ = DebounceAsync(token, 450, RequestSave);
    }

    private async Task DebounceAsync(CancellationToken token, int delayMs, Action action)
    {
        try
        {
            await Task.Delay(delayMs, token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            if (Dispatcher.UIThread.CheckAccess())
            {
                action();
            }
            else
            {
                await Dispatcher.UIThread.InvokeAsync(action);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static CancellationToken RestartDebounce(ref CancellationTokenSource? source)
    {
        source?.Cancel();
        source?.Dispose();
        source = new CancellationTokenSource();
        return source.Token;
    }

    private static void CancelDebounce(ref CancellationTokenSource? source)
    {
        source?.Cancel();
        source?.Dispose();
        source = null;
    }

    private void RefreshPreviewFromEditor()
    {
        if (_editor is null)
        {
            return;
        }

        var align = CaptureCaretAlign();
        if (align is not null)
        {
            ScrollSourceLineIntoView(align.Value.Line, align.Value.OffsetY);
        }

        TryUpdatePreviewMarkdown(_editor.Text);
    }

    private (int Line, double OffsetY)? CaptureCaretAlign()
    {
        if (_editor is null)
        {
            return null;
        }

        var caret = _editor.TextArea.Caret;
        var line = Math.Max(1, caret.Line);
        var textView = _editor.TextArea.TextView;
        double offsetY;
        try
        {
            var lineTop = textView.GetVisualTopByDocumentLine(line);
            offsetY = lineTop - textView.ScrollOffset.Y;
            offsetY = Math.Clamp(offsetY, 24, Math.Max(24, textView.Bounds.Height - 24));
        }
        catch
        {
            offsetY = Math.Max(24, textView.Bounds.Height * 0.35);
        }

        return (line, offsetY);
    }

    private void SchedulePendingAlign(Action align)
    {
        ArgumentNullException.ThrowIfNull(align);

        if (_pendingAlignLayoutHandler is not null)
        {
            _markdownViewer.LayoutUpdated -= _pendingAlignLayoutHandler;
            _pendingAlignLayoutHandler = null;
        }

        var generation = ++_alignGeneration;
        void Run()
        {
            if (generation != _alignGeneration)
            {
                return;
            }

            align();
        }

        _pendingAlignLayoutHandler = (_, _) =>
        {
            if (_pendingAlignLayoutHandler is not null)
            {
                _markdownViewer.LayoutUpdated -= _pendingAlignLayoutHandler;
                _pendingAlignLayoutHandler = null;
            }

            Run();
        };
        _markdownViewer.LayoutUpdated += _pendingAlignLayoutHandler;
        Dispatcher.UIThread.Post(Run, DispatcherPriority.Loaded);
    }

    private void ApplyPendingSourceLineAlign()
    {
        if (_pendingAlignLine <= 0)
        {
            return;
        }

        if (TryScrollToSourceLineFraction(_pendingAlignLine, _pendingAlignOffsetY))
        {
            return;
        }

        var anchor = FindHeadingAnchorForSourceLine(_markdown, _pendingAlignLine);
        if (!string.IsNullOrWhiteSpace(anchor))
        {
            TryScrollToAnchor(anchor);
        }
    }

    private bool TryScrollToSourceLineFraction(int sourceLine, double viewportOffsetY)
    {
        var scrollViewer = FindDescendantScrollViewer(_markdownViewer);
        if (scrollViewer is null)
        {
            return false;
        }

        var lineCount = Math.Max(1, CountLines(_markdown));
        var fraction = Math.Clamp((sourceLine - 1) / (double)Math.Max(1, lineCount - 1), 0, 1);
        var maxOffset = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
        if (maxOffset <= 0)
        {
            return false;
        }

        var offsetY = fraction * maxOffset;
        if (double.IsFinite(viewportOffsetY) && scrollViewer.Viewport.Height > 0)
        {
            offsetY = Math.Max(0, offsetY - Math.Clamp(viewportOffsetY, 0, scrollViewer.Viewport.Height));
        }

        scrollViewer.Offset = new Vector(scrollViewer.Offset.X, Math.Clamp(offsetY, 0, maxOffset));
        return true;
    }

    private static int CountLines(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 1;
        }

        var lines = 1;
        foreach (var ch in text)
        {
            if (ch == '\n')
            {
                lines++;
            }
        }

        return lines;
    }

    private static ScrollViewer? FindDescendantScrollViewer(Visual root)
    {
        if (root is ScrollViewer scrollViewer)
        {
            return scrollViewer;
        }

        foreach (var child in root.GetVisualChildren())
        {
            if (child is Visual visual)
            {
                var found = FindDescendantScrollViewer(visual);
                if (found is not null)
                {
                    return found;
                }
            }
        }

        return null;
    }

    private void TryScrollToAnchor(string anchor)
    {
        try
        {
            _markdownViewer.ScrollToAnchor(anchor);
        }
        catch
        {
            // Best-effort while the viewer is measuring.
        }
    }

    private void OnLinkClicked(object? sender, LinkClickedEventArgs e)
    {
        var url = e.Url?.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            e.Handled = true;
            return;
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute)
            && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            try
            {
                Process.Start(new ProcessStartInfo(absolute.AbsoluteUri) { UseShellExecute = true });
            }
            catch
            {
                // Ignore launch failures (no browser, policy, etc.).
            }

            e.Handled = true;
            return;
        }

        var href = url;
        if (Uri.TryCreate(url, UriKind.Absolute, out var abs) && abs.IsFile)
        {
            href = abs.AbsolutePath.TrimStart('/');
        }
        else if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            e.Handled = true;
            return;
        }

        NavigationRequested?.Invoke(this, new MarkdownDocumentNavigationRequestedEventArgs(href));
        e.Handled = true;
    }

    private Button CreateEditToggleButton()
    {
        var icon = new TextBlock
        {
            Text = "✎",
            FontSize = 16,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        return new Button
        {
            Width = 36,
            Height = 36,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 12, 12, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            ZIndex = 10,
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = icon
        };
    }

    private void ApplyEditToggleChrome()
    {
        ToolTip.SetTip(_editToggle, _isEditing ? "Exit edit mode" : "Edit markdown");
        _editToggle.Opacity = _isEditing ? 1 : 0.92;
    }

    private void RequestSave()
    {
        if (!_isDirty)
        {
            return;
        }

        SaveRequested?.Invoke(this, new MarkdownDocumentSaveRequestedEventArgs(Markdown));
    }

    private void OnHostKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_isEditing)
        {
            return;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (ctrl && e.Key == Key.S)
        {
            e.Handled = true;
            _ = FlushSaveAsync();
            return;
        }

        if (ctrl && e.Key == Key.V && !e.Handled)
        {
            e.Handled = true;
            _ = HandlePasteAsync();
        }
    }

    private void WireEditorAttachmentIntercept(TextEditor editor)
    {
        // AvaloniaEdit pastes DataTransfer text verbatim when enabled; we handle drops ourselves.
        editor.Options.EnableTextDragDrop = false;

        var textArea = editor.TextArea;
        textArea.TextEntering += OnTextAreaTextEntering;
        textArea.TextPasted += OnTextAreaTextPasted;
    }

    private bool _processingAttachmentDrop;

    private void WireEditorDropTargets(TextEditor editor, Control dropRoot)
    {
        var textArea = editor.TextArea;
        var textView = textArea.TextView;

        // Avalonia only shows a drop cursor on controls with AllowDrop; the hit target is
        // usually TextView. Register DragOver on each layer for feedback, but handle Drop once
        // on the chrome root so bubble routing does not insert duplicate Markdown.
        foreach (var target in new Control[] { dropRoot, editor, textArea, textView })
        {
            DragDrop.SetAllowDrop(target, true);
            target.AddHandler(DragDrop.DragOverEvent, OnEditorDragOver, RoutingStrategies.Bubble);
        }

        dropRoot.AddHandler(
            DragDrop.DropEvent,
            OnEditorDrop,
            RoutingStrategies.Bubble,
            handledEventsToo: true);
    }

    private void OnTextAreaTextEntering(object? sender, TextInputEventArgs e)
    {
        if (!_isEditing || string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        var markdown = TryBuildMarkdownFromAttachmentPayload(e.Text);
        if (markdown is null)
        {
            return;
        }

        e.Handled = true;
        InsertAtCaret(markdown);
    }

    private void OnTextAreaTextPasted(object? sender, TextEventArgs e)
    {
        if (!_isEditing || _editor is null || string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        var markdown = TryBuildMarkdownFromAttachmentPayload(e.Text);
        if (markdown is null)
        {
            return;
        }

        var doc = _editor.Document;
        var caret = _editor.CaretOffset;
        var start = caret - e.Text.Length;
        if (start < 0 || doc.GetText(start, e.Text.Length) != e.Text)
        {
            return;
        }

        _updatingEditorText = true;
        try
        {
            doc.Remove(start, e.Text.Length);
            doc.Insert(start, markdown);
            _editor.CaretOffset = start + markdown.Length;
        }
        finally
        {
            _updatingEditorText = false;
        }

        _isDirty = true;
        QueuePreviewRefresh();
        QueueSave();
    }

    private string? TryBuildMarkdownFromAttachmentPayload(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)
            || !text.StartsWith(AttachmentDragPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var relative = text.Substring(AttachmentDragPrefix.Length).Trim();
        if (string.IsNullOrWhiteSpace(relative))
        {
            return null;
        }

        if (_buildMarkdownForAttachmentPath is not null)
        {
            return _buildMarkdownForAttachmentPath(relative);
        }

        if (_attachmentDropMarkdownAsync is null)
        {
            return null;
        }

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(text));
        return _attachmentDropMarkdownAsync(transfer).GetAwaiter().GetResult();
    }

    private void OnEditorDragOver(object? sender, DragEventArgs e)
    {
        if (!_isEditing || !CanAcceptAttachmentDrop(e.DataTransfer))
        {
            return;
        }

        // Attachment reorder drags use Move; external file drops use Copy.
        e.DragEffects = IsInternalAttachmentDragData(e.DataTransfer)
            ? DragDropEffects.Move | DragDropEffects.Copy
            : DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void OnEditorDrop(object? sender, DragEventArgs e)
    {
        if (_processingAttachmentDrop || !_isEditing || _editor is null)
        {
            return;
        }

        var text = e.DataTransfer?.TryGetText() as string;
        var markdown = TryBuildMarkdownFromAttachmentPayload(text);
        if (markdown is null
            && e.DataTransfer is not null
            && _attachmentDropMarkdownAsync is not null)
        {
            try
            {
                markdown = await _attachmentDropMarkdownAsync(e.DataTransfer);
            }
            catch
            {
                return;
            }
        }

        if (string.IsNullOrEmpty(markdown))
        {
            return;
        }

        e.Handled = true;
        _processingAttachmentDrop = true;
        try
        {
            InsertAtOffset(GetDropCaretOffset(e), markdown);
        }
        finally
        {
            _processingAttachmentDrop = false;
        }
    }

    private static bool IsInternalAttachmentDragData(IDataTransfer? dataTransfer)
    {
        var text = dataTransfer?.TryGetText() as string;
        return !string.IsNullOrWhiteSpace(text)
            && text.StartsWith(AttachmentDragPrefix, StringComparison.Ordinal);
    }

    private int GetDropCaretOffset(DragEventArgs e)
    {
        if (_editor is null)
        {
            return 0;
        }

        var textView = _editor.TextArea.TextView;
        try
        {
            var point = e.GetPosition(textView);
            var scrolled = new Point(point.X + textView.ScrollOffset.X, point.Y + textView.ScrollOffset.Y);
            var position = textView.GetPosition(scrolled);
            if (position is not null && _editor.Document is not null)
            {
                return _editor.Document.GetOffset(position.Value.Location);
            }
        }
        catch
        {
            // Drop may originate from a parent chrome; fall back to caret.
        }

        return _editor.CaretOffset;
    }

    private bool CanAcceptAttachmentDrop(IDataTransfer? dataTransfer)
    {
        if (_attachmentDropCanAccept is not null && _attachmentDropCanAccept(dataTransfer))
        {
            return true;
        }

        return IsInternalAttachmentDragData(dataTransfer);
    }

    private static bool IsInternalAttachmentDragPayload(IDataTransfer? dataTransfer) =>
        IsInternalAttachmentDragData(dataTransfer);

    private async Task HandlePasteAsync()
    {
        if (!_isEditing || _editor is null)
        {
            return;
        }

        if (_pasteMarkdownAsync is not null)
        {
            try
            {
                var snippet = await _pasteMarkdownAsync();
                if (!string.IsNullOrEmpty(snippet))
                {
                    InsertAtCaret(snippet);
                    return;
                }
            }
            catch
            {
                // Fall back to plain-text paste when attachment paste fails.
            }
        }

        await PastePlainTextFromClipboardAsync();
    }

    private async Task PastePlainTextFromClipboardAsync()
    {
        if (_editor is null)
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        string? text = null;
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

        var markdown = TryBuildMarkdownFromAttachmentPayload(text);
        if (markdown is not null)
        {
            InsertAtCaret(markdown);
            return;
        }

        InsertAtCaret(text);
    }

    private void InsertAtCaret(string text)
    {
        if (_editor is null || string.IsNullOrEmpty(text))
        {
            return;
        }

        InsertAtOffset(_editor.CaretOffset, text);
    }

    private void InsertAtOffset(int offset, string text)
    {
        if (_editor is null || string.IsNullOrEmpty(text))
        {
            return;
        }

        offset = Math.Clamp(offset, 0, _editor.Document?.TextLength ?? 0);
        if (_editor.Document is null)
        {
            _editor.Document = new TextDocument(text);
            _editor.CaretOffset = text.Length;
        }
        else
        {
            _editor.Document.Insert(offset, text);
            _editor.CaretOffset = offset + text.Length;
        }

        _isDirty = true;
        QueuePreviewRefresh();
        QueueSave();
    }

    private static TextEditor CreateEditor()
    {
        return new TextEditor
        {
            ShowLineNumbers = false,
            WordWrap = true,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace"),
            FontSize = 15,
            Options =
            {
                EnableHyperlinks = false,
                EnableEmailHyperlinks = false,
                EnableTextDragDrop = false,
                ConvertTabsToSpaces = true,
                IndentationSize = 2
            }
        };
    }

    private void EnsureTextMate()
    {
        if (_textMate is not null || _editor is null)
        {
            return;
        }

        try
        {
            var theme = ActualThemeVariant == ThemeVariant.Dark
                ? ThemeName.DarkPlus
                : ThemeName.LightPlus;
            _registryOptions = new RegistryOptions(theme);
            _textMate = _editor.InstallTextMate(_registryOptions);
            var language = _registryOptions.GetLanguageByExtension(".md");
            if (language is not null)
            {
                _textMate.SetGrammar(_registryOptions.GetScopeByLanguageId(language.Id));
            }
        }
        catch
        {
            // TextMate is optional polish; the editor still works without highlighting.
        }
    }

    private void ApplyTheme()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var background = Color.Parse(dark ? "#111418" : "#f5f7fa");
        var border = Color.Parse(dark ? "#343d4a" : "#d8dee8");
        var foreground = Color.Parse(dark ? "#f7f9fc" : "#111827");

        _root.Background = new SolidColorBrush(background);
        _previewHost.Background = new SolidColorBrush(background);
        _editorChrome.Background = new SolidColorBrush(background);
        _editorChrome.BorderBrush = new SolidColorBrush(border);
        _editToggle.Background = new SolidColorBrush(Color.Parse(dark ? "#1b212b" : "#ffffff"));
        _editToggle.Foreground = new SolidColorBrush(foreground);
        if (_editToggle.Content is TextBlock icon)
        {
            icon.Foreground = _editToggle.Foreground;
        }

        ApplyEditToggleChrome();

        if (_editor is not null)
        {
            _editor.Background = new SolidColorBrush(background);
            _editor.Foreground = new SolidColorBrush(foreground);
        }

        if (_textMate is not null && _registryOptions is not null)
        {
            try
            {
                var theme = dark ? ThemeName.DarkPlus : ThemeName.LightPlus;
                _textMate.SetTheme(_registryOptions.LoadTheme(theme));
            }
            catch
            {
                // Theme swaps are best-effort.
            }
        }
    }
}

public sealed record MarkdownDocumentNavigationRequestedEventArgs(string Href);

public sealed class MarkdownDocumentSaveRequestedEventArgs : EventArgs
{
    public MarkdownDocumentSaveRequestedEventArgs(string markdown)
    {
        Markdown = markdown;
    }

    public string Markdown { get; }
    public Task? SaveTask { get; set; }
}
