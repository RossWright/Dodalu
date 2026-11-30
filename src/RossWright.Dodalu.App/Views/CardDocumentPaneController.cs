using Avalonia.Input;
using Avalonia.Threading;
using RossWright.Dodalu.App.Services;
using RossWright.MetalOculus.Avalonia;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed class CardDocumentPaneController : IDisposable
{
    private readonly CardDocumentService _cardDocuments;
    private readonly Action<Func<Task>> _scheduleUiWork;
    private readonly Stack<CardDocumentInfo> _backStack = new();
    private readonly object _watcherGate = new();
    private FileSystemWatcher? _documentWatcher;
    private CancellationTokenSource? _reloadDebounce;
    private DateTime _ignoreWatcherUntilUtc = DateTime.MinValue;
    private bool _disposed;

    public CardDocumentPaneController(CardDocumentService cardDocuments)
        : this(cardDocuments, work => Dispatcher.UIThread.Post(async () => await work()))
    {
    }

    internal CardDocumentPaneController(CardDocumentService cardDocuments, Action<Func<Task>> scheduleUiWork)
    {
        _cardDocuments = cardDocuments;
        _scheduleUiWork = scheduleUiWork;
    }

    public CardDocumentInfo? CurrentDocument { get; private set; }
    public MetalOculusMarkdownDocumentHost? CurrentView { get; private set; }
    public bool CanNavigateBack => _backStack.Count > 0;

    public string? ProjectRoot { get; set; }

    /// <summary>
    /// When set, Spec edit paste may register attachments and return Markdown to insert.
    /// </summary>
    public Func<string, Task<string?>>? TryBuildPasteMarkdownAsync { get; set; }

    /// <summary>
    /// When set, dropping files onto the Spec editor registers attachments and returns Markdown.
    /// </summary>
    public Func<string, IDataTransfer, Task<string?>>? TryBuildDropMarkdownAsync { get; set; }

    /// <summary>Back stack oldest-first (same order as shell session persistence).</summary>
    public IReadOnlyList<CardDocumentInfo> BackStackOldestFirst =>
        _backStack.Reverse().ToList();

    public event EventHandler<MarkdownDocumentNavigationRequestedEventArgs>? NavigationRequested;
    public event EventHandler<CardDocumentReloadedEventArgs>? DocumentReloaded;
    public event EventHandler? DocumentDeleted;

    public async Task<CardDocumentPaneContent> OpenCardAsync(string projectRoot, CardRecord card)
    {
        var document = await _cardDocuments.EnsureDocumentAsync(projectRoot, card);
        return await ShowAsync(document, clearHistory: true);
    }

    public async Task<CardDocumentCommandResult> OpenCardCommandAsync(string projectRoot, CardRecord card)
    {
        try
        {
            return CardDocumentCommandResult.Shown(await OpenCardAsync(projectRoot, card));
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not open card document", ex, new Dictionary<string, string?>
            {
                ["projectRoot"] = projectRoot,
                ["cardId"] = card.Id
            });
            return CardDocumentCommandResult.Failed("Could not open card document", ex.Message);
        }
    }

    public async Task<CardDocumentPaneContent?> RestoreAsync(
        string projectRoot,
        DodaluState state,
        string relativePath)
    {
        var reference = SplitDocumentReference(relativePath);
        var document = ResolveDocumentRef(
            projectRoot,
            state,
            new ProjectShellDocumentRef
            {
                RelativePath = reference.Path,
                Anchor = reference.Anchor
            });
        return document is null
            ? null
            : await ShowAsync(document, clearHistory: true);
    }

    /// <summary>
    /// Restores the docs pane current document and back stack from a machine-local shell session.
    /// </summary>
    public async Task<CardDocumentPaneContent?> RestoreSessionAsync(
        string projectRoot,
        DodaluState state,
        ProjectShellDocumentRef? current,
        IReadOnlyList<ProjectShellDocumentRef>? backStack)
    {
        _backStack.Clear();
        foreach (var entry in backStack ?? [])
        {
            var prior = ResolveDocumentRef(projectRoot, state, entry);
            if (prior is not null)
            {
                _backStack.Push(prior);
            }
        }

        if (current is null)
        {
            return null;
        }

        var document = ResolveDocumentRef(projectRoot, state, current);
        return document is null
            ? null
            : await ShowAsync(document, clearHistory: false);
    }

    public async Task<CardDocumentCommandResult> OpenProjectDocumentCommandAsync(
        string projectRoot,
        DodaluState state,
        string href)
    {
        var candidates = MarkdownDocumentLinkResolver.ResolveCandidates("", href);
        if (candidates.Count == 0)
        {
            return CardDocumentCommandResult.NoChange();
        }

        ResolvedMarkdownDocumentLink? target = null;
        foreach (var candidate in candidates)
        {
            var absolutePath = Path.GetFullPath(Path.Combine(
                projectRoot,
                candidate.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(absolutePath))
            {
                target = candidate;
                break;
            }
        }

        if (target is null)
        {
            return CardDocumentCommandResult.Failed(
                "Document not found",
                $"Dodalu could not find {candidates[0].RelativePath}.");
        }

        var relativePath = target.Value.RelativePath;
        if (!string.IsNullOrWhiteSpace(target.Value.Anchor))
        {
            relativePath += $"#{target.Value.Anchor}";
        }

        var content = await RestoreAsync(projectRoot, state, relativePath);
        if (content is null)
        {
            return CardDocumentCommandResult.Failed(
                "Document not found",
                $"Dodalu could not find {target.Value.RelativePath}.");
        }

        return CardDocumentCommandResult.Shown(content);
    }

    public async Task<CardDocumentPaneContent?> NavigateAsync(string projectRoot, string href)
    {
        if (CurrentDocument is null)
        {
            return null;
        }

        var target = ResolveExistingDocumentHref(projectRoot, CurrentDocument, href);
        if (target is null)
        {
            return null;
        }

        var absolutePath = Path.GetFullPath(Path.Combine(
            projectRoot,
            target.Value.RelativePath.Replace('/', Path.DirectorySeparatorChar)));

        _backStack.Push(CurrentDocument);
        var document = new CardDocumentInfo(
            CardId: CurrentDocument.CardId,
            Title: Path.GetFileNameWithoutExtension(absolutePath),
            RelativePath: target.Value.RelativePath,
            AbsolutePath: absolutePath,
            Anchor: target.Value.Anchor);
        return await ShowAsync(document, clearHistory: false);
    }

    public async Task<CardDocumentCommandResult> NavigateCommandAsync(string projectRoot, string href)
    {
        if (CurrentDocument is null)
        {
            return CardDocumentCommandResult.NoChange();
        }

        var candidates = MarkdownDocumentLinkResolver.ResolveCandidates(CurrentDocument.RelativePath, href);
        if (candidates.Count == 0)
        {
            return CardDocumentCommandResult.NoChange();
        }

        var target = ResolveExistingDocumentHref(projectRoot, CurrentDocument, href);
        if (target is null)
        {
            return CardDocumentCommandResult.Failed(
                "Document not found",
                $"Dodalu could not find {candidates[0].RelativePath}.");
        }

        var content = await NavigateAsync(projectRoot, href);
        return content is null
            ? CardDocumentCommandResult.Failed(
                "Document not found",
                $"Dodalu could not find {target.Value.RelativePath}.")
            : CardDocumentCommandResult.Shown(content);
    }

    public async Task<CardDocumentPaneContent?> NavigateBackAsync()
    {
        if (_backStack.Count == 0)
        {
            return null;
        }

        var document = _backStack.Pop();
        if (!File.Exists(document.AbsolutePath))
        {
            return null;
        }

        return await ShowAsync(document, clearHistory: false);
    }

    public async Task<CardDocumentCommandResult> NavigateBackCommandAsync()
    {
        var content = await NavigateBackAsync();
        return content is null
            ? CardDocumentCommandResult.NoChange()
            : CardDocumentCommandResult.Shown(content);
    }

    public void Clear()
    {
        if (CurrentView is { } view)
        {
            _ = view.FlushSaveAsync();
        }

        StopWatchingCurrentDocument();
        CurrentDocument = null;
        CurrentView = null;
        _backStack.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Clear();
    }

    private async Task<CardDocumentPaneContent> ShowAsync(CardDocumentInfo document, bool clearHistory)
    {
        if (CurrentView is { } previous)
        {
            await previous.FlushSaveAsync();
        }

        if (clearHistory)
        {
            _backStack.Clear();
        }

        var markdown = await _cardDocuments.ReadMarkdownAsync(document);
        CurrentDocument = document;
        CurrentView = new MetalOculusMarkdownDocumentHost(markdown, document.Anchor);
        if (!string.IsNullOrWhiteSpace(ProjectRoot))
        {
            CurrentView.SetPreviewContext(ProjectRoot, document.AbsolutePath);
        }

        if (!string.IsNullOrWhiteSpace(document.CardId))
        {
            var projectRoot = ProjectRoot ?? "";
            CurrentView.BuildMarkdownForAttachmentPath = relative =>
                CardSpecPasteService.BuildMarkdownForRelativePath(relative);
            CurrentView.AttachmentDropCanAccept = transfer =>
                AttachmentDropMarkdown.CanAcceptDataTransfer(transfer, projectRoot);
            if (TryBuildDropMarkdownAsync is not null)
            {
                var cardId = document.CardId;
                CurrentView.AttachmentDropMarkdownAsync = transfer =>
                    transfer is null
                        ? Task.FromResult<string?>(null)
                        : TryBuildDropMarkdownAsync(cardId, transfer);
            }
            else
            {
                CurrentView.AttachmentDropMarkdownAsync = transfer =>
                    Task.FromResult(AttachmentDropMarkdown.TryBuildFromDataTransfer(
                        transfer,
                        projectRoot));
            }
            if (TryBuildPasteMarkdownAsync is not null)
            {
                var cardId = document.CardId;
                CurrentView.PasteMarkdownAsync = async () =>
                    await TryBuildPasteMarkdownAsync(cardId);
            }
            else
            {
                CurrentView.PasteMarkdownAsync = null;
            }
        }
        else
        {
            CurrentView.PasteMarkdownAsync = null;
            CurrentView.AttachmentDropCanAccept = null;
            CurrentView.AttachmentDropMarkdownAsync = null;
            CurrentView.BuildMarkdownForAttachmentPath = null;
        }

        CurrentView.NavigationRequested += (_, args) => NavigationRequested?.Invoke(this, args);
        CurrentView.SaveRequested += (_, args) =>
        {
            args.SaveTask = SaveCurrentDocumentAsync(args.Markdown);
        };
        WatchCurrentDocument(document);

        return new CardDocumentPaneContent(
            document,
            CurrentView,
            document.RelativePath,
            string.IsNullOrWhiteSpace(document.Title) ? "Card Document" : document.Title,
            CanNavigateBack);
    }

    private async Task SaveCurrentDocumentAsync(string markdown)
    {
        var document = CurrentDocument;
        var view = CurrentView;
        if (document is null || view is null)
        {
            return;
        }

        _ignoreWatcherUntilUtc = DateTime.UtcNow.AddMilliseconds(900);
        await _cardDocuments.WriteMarkdownAsync(document, markdown);
        if (IsCurrentDocument(document))
        {
            view.MarkSaved(markdown);
        }
    }

    internal async Task<bool> ReloadCurrentDocumentAsync()
    {
        var document = CurrentDocument;
        var view = CurrentView;
        if (document is null || view is null || !File.Exists(document.AbsolutePath))
        {
            return false;
        }

        var markdown = await ReadMarkdownWithRetryAsync(document);
        if (!IsCurrentDocument(document))
        {
            return false;
        }

        view.SetMarkdown(markdown, document.Anchor);
        DocumentReloaded?.Invoke(this, new CardDocumentReloadedEventArgs(document, markdown));
        return true;
    }

    private void WatchCurrentDocument(CardDocumentInfo document)
    {
        StopWatchingCurrentDocument();

        var directory = Path.GetDirectoryName(document.AbsolutePath);
        var fileName = Path.GetFileName(document.AbsolutePath);
        if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(fileName) || !Directory.Exists(directory))
        {
            return;
        }

        var watcher = new FileSystemWatcher(directory, fileName)
        {
            NotifyFilter = NotifyFilters.FileName
                | NotifyFilters.LastWrite
                | NotifyFilters.Size
                | NotifyFilters.CreationTime
        };
        FileSystemEventHandler changed = (_, _) => QueueDocumentReload();
        RenamedEventHandler renamed = (_, _) => QueueDocumentReload();
        FileSystemEventHandler deleted = (_, _) => QueueDocumentDeleted();
        watcher.Changed += changed;
        watcher.Created += changed;
        watcher.Deleted += deleted;
        watcher.Renamed += renamed;
        watcher.EnableRaisingEvents = true;

        _documentWatcher = watcher;
    }

    private void QueueDocumentDeleted()
    {
        if (_disposed || DateTime.UtcNow < _ignoreWatcherUntilUtc)
        {
            return;
        }

        _scheduleUiWork(async () =>
        {
            var document = CurrentDocument;
            if (document is null)
            {
                return;
            }

            if (File.Exists(document.AbsolutePath))
            {
                return;
            }

            DocumentDeleted?.Invoke(this, EventArgs.Empty);
            await Task.CompletedTask;
        });
    }

    private void QueueDocumentReload()
    {
        if (_disposed || DateTime.UtcNow < _ignoreWatcherUntilUtc)
        {
            return;
        }

        if (CurrentView is { IsDirty: true })
        {
            return;
        }

        CancellationTokenSource debounce;
        lock (_watcherGate)
        {
            _reloadDebounce?.Cancel();
            _reloadDebounce?.Dispose();
            _reloadDebounce = new CancellationTokenSource();
            debounce = _reloadDebounce;
        }

        _ = DebouncedReloadAsync(debounce.Token);
    }

    private async Task DebouncedReloadAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(200, cancellationToken);
            _scheduleUiWork(async () =>
            {
                try
                {
                    await ReloadCurrentDocumentAsync();
                }
                catch
                {
                    // File watcher refreshes are opportunistic; the next save/open will retry.
                }
            });
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void StopWatchingCurrentDocument()
    {
        lock (_watcherGate)
        {
            _reloadDebounce?.Cancel();
            _reloadDebounce?.Dispose();
            _reloadDebounce = null;
        }

        _documentWatcher?.Dispose();
        _documentWatcher = null;
    }

    private bool IsCurrentDocument(CardDocumentInfo document)
    {
        return CurrentDocument is { } current
            && string.Equals(current.AbsolutePath, document.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> ReadMarkdownWithRetryAsync(CardDocumentInfo document)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                return await _cardDocuments.ReadMarkdownAsync(document);
            }
            catch (IOException ex)
            {
                last = ex;
                await Task.Delay(75);
            }
        }

        throw last ?? new IOException($"Could not read {document.AbsolutePath}.");
    }

    internal static CardRecord? FindCardByDocumentPath(DodaluState state, string relativePath)
    {
        return state.Cards.FirstOrDefault(card =>
            string.Equals(
                NormalizeRelativeProjectPath(card.BackingDoc),
                relativePath,
                StringComparison.OrdinalIgnoreCase));
    }

    private static CardDocumentInfo? ResolveDocumentRef(
        string projectRoot,
        DodaluState state,
        ProjectShellDocumentRef entry)
    {
        var normalizedPath = NormalizeRelativeProjectPath(entry.RelativePath);
        if (string.IsNullOrWhiteSpace(normalizedPath))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(entry.CardId))
        {
            var byId = state.Cards.FirstOrDefault(card =>
                string.Equals(card.Id, entry.CardId, StringComparison.OrdinalIgnoreCase));
            if (byId is not null
                && string.Equals(
                    NormalizeRelativeProjectPath(byId.BackingDoc),
                    normalizedPath,
                    StringComparison.OrdinalIgnoreCase))
            {
                var absoluteForCard = Path.GetFullPath(Path.Combine(
                    projectRoot,
                    normalizedPath.Replace('/', Path.DirectorySeparatorChar)));
                if (File.Exists(absoluteForCard))
                {
                    return new CardDocumentInfo(
                        byId.Id,
                        byId.Title,
                        normalizedPath,
                        absoluteForCard,
                        entry.Anchor);
                }
            }
        }

        var absolutePath = Path.GetFullPath(Path.Combine(
            projectRoot,
            normalizedPath.Replace('/', Path.DirectorySeparatorChar)));
        if (!File.Exists(absolutePath))
        {
            return null;
        }

        var card = FindCardByDocumentPath(state, normalizedPath);
        return new CardDocumentInfo(
            CardId: card?.Id ?? "",
            Title: card?.Title ?? Path.GetFileNameWithoutExtension(absolutePath),
            RelativePath: normalizedPath,
            AbsolutePath: absolutePath,
            Anchor: entry.Anchor);
    }

    internal static string NormalizeRelativeProjectPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }

        return MarkdownDocumentLinkResolver.NormalizeRelativeProjectPath(path);
    }

    internal static ResolvedMarkdownDocumentLink? ResolveDocumentHref(CardDocumentInfo currentDocument, string? href)
    {
        return MarkdownDocumentLinkResolver.Resolve(currentDocument.RelativePath, href);
    }

    internal static ResolvedMarkdownDocumentLink? ResolveExistingDocumentHref(
        string projectRoot,
        CardDocumentInfo currentDocument,
        string? href)
    {
        foreach (var candidate in MarkdownDocumentLinkResolver.ResolveCandidates(currentDocument.RelativePath, href))
        {
            var absolutePath = Path.GetFullPath(Path.Combine(
                projectRoot,
                candidate.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(absolutePath))
            {
                return candidate;
            }
        }

        return null;
    }

    private static DocumentReference SplitDocumentReference(string value)
    {
        var normalized = value.Replace('\\', '/');
        var parts = normalized.Split('#', 2);
        return new DocumentReference(parts[0], parts.Length == 2 ? parts[1] : null);
    }
}

public sealed record CardDocumentPaneContent(
    CardDocumentInfo Document,
    MetalOculusMarkdownDocumentHost View,
    string DisplayTitle,
    string WindowTitle,
    bool CanNavigateBack);

public sealed record CardDocumentCommandResult(
    CardDocumentCommandOutcome Outcome,
    CardDocumentPaneContent? Content,
    string? FailureTitle,
    string? FailureMessage)
{
    public static CardDocumentCommandResult Shown(CardDocumentPaneContent content)
    {
        return new CardDocumentCommandResult(
            CardDocumentCommandOutcome.Shown,
            content,
            FailureTitle: null,
            FailureMessage: null);
    }

    public static CardDocumentCommandResult NoChange()
    {
        return new CardDocumentCommandResult(
            CardDocumentCommandOutcome.NoChange,
            Content: null,
            FailureTitle: null,
            FailureMessage: null);
    }

    public static CardDocumentCommandResult Failed(string title, string message)
    {
        return new CardDocumentCommandResult(
            CardDocumentCommandOutcome.Failed,
            Content: null,
            title,
            message);
    }
}

public enum CardDocumentCommandOutcome
{
    Shown,
    NoChange,
    Failed
}

public sealed class CardDocumentReloadedEventArgs : EventArgs
{
    public CardDocumentReloadedEventArgs(CardDocumentInfo document, string markdown)
    {
        Document = document;
        Markdown = markdown;
    }

    public CardDocumentInfo Document { get; }
    public string Markdown { get; }
}

internal readonly record struct DocumentReference(string Path, string? Anchor);
