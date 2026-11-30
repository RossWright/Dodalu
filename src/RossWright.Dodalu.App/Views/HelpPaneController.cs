using RossWright.MetalOculus.Avalonia;
using RossWright.Dodalu.App.Services;

namespace RossWright.Dodalu.App.Views;

public sealed class HelpPaneController
{
    private readonly HelpDocumentService _documents;
    private readonly Stack<HelpDocumentInfo> _backStack = new();

    public HelpPaneController(HelpDocumentService documents)
    {
        _documents = documents;
    }

    public HelpDocumentInfo? CurrentDocument { get; private set; }
    public MetalOculusMarkdownDocumentHost? CurrentView { get; private set; }
    public bool CanNavigateBack => _backStack.Count > 0;

    public event EventHandler<MarkdownDocumentNavigationRequestedEventArgs>? NavigationRequested;

    public HelpPaneContent OpenIndex()
    {
        return OpenPage(HelpDocumentService.IndexFileName);
    }

    /// <summary>
    /// Opens a Help pack page as a fresh entry (clears back stack). Unknown pages fall back to the index.
    /// </summary>
    public HelpPaneContent OpenPage(string? relativePath)
    {
        var page = HelpDocumentService.NormalizePageName(relativePath) ?? HelpDocumentService.IndexFileName;
        if (!_documents.TryLoad(page, out var document))
        {
            document = _documents.Index;
        }

        return Show(document, clearHistory: true);
    }

    public HelpPaneContent? Navigate(string href)
    {
        var page = HelpDocumentService.NormalizePageName(href);
        var anchor = HelpDocumentService.NormalizeAnchor(href);
        if (page is null || !_documents.TryLoad(page, out var document))
        {
            return null;
        }

        if (CurrentDocument is not null)
        {
            _backStack.Push(CurrentDocument);
        }

        if (!string.IsNullOrWhiteSpace(anchor))
        {
            // Anchor-only scroll within same page: still treat as navigation for back.
        }

        return Show(document, clearHistory: false, anchor);
    }

    public HelpPaneContent? NavigateBack()
    {
        if (_backStack.Count == 0)
        {
            return null;
        }

        var previous = _backStack.Pop();
        return Show(previous, clearHistory: false);
    }

    public void Clear()
    {
        _backStack.Clear();
        CurrentDocument = null;
        CurrentView = null;
    }

    private HelpPaneContent Show(HelpDocumentInfo document, bool clearHistory, string? anchor = null)
    {
        if (clearHistory)
        {
            _backStack.Clear();
        }

        CurrentDocument = document;
        var view = new MetalOculusMarkdownDocumentHost(document.Markdown, anchor)
        {
            IsEditable = false
        };
        view.NavigationRequested += (_, args) => NavigationRequested?.Invoke(this, args);
        CurrentView = view;
        return new HelpPaneContent(document, view);
    }
}

public sealed record HelpPaneContent(HelpDocumentInfo Document, MetalOculusMarkdownDocumentHost View);
