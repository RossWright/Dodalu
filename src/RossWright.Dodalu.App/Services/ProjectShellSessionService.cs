using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Loads/saves <see cref="ProjectShellSession"/> as <c>shell.json</c>. In-app boards
/// keep it beside <c>dodalu.json</c>. Folder projects keep it under AppData
/// <c>boards/{projectId}/</c> — never in the git tree.
/// </summary>
public sealed class ProjectShellSessionService
{
    public const string FileName = "shell.json";

    private readonly string _boardsRoot;

    public Action<string, byte[], string?>? BeforeSave { get; set; }

    public ProjectShellSessionService()
        : this(DodaluLocalState.BoardsDirectory)
    {
    }

    public ProjectShellSessionService(string boardsRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(boardsRoot);
        _boardsRoot = boardsRoot;
    }

    public async Task<ProjectShellSession> LoadAsync(string projectRoot, string? projectId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        var path = GetPath(projectRoot, projectId);
        if (!File.Exists(path))
        {
            return new ProjectShellSession { ProjectId = projectId?.Trim() ?? "" };
        }

        try
        {
            var session = await JsonFile.ReadAsync<ProjectShellSession>(path)
                ?? new ProjectShellSession();
            session.ProjectId = string.IsNullOrWhiteSpace(session.ProjectId)
                ? projectId?.Trim() ?? ""
                : session.ProjectId.Trim();
            session.SelectedCardIds = [];
            session.LastSelectedCardId = null;
            session.DocumentBackStack ??= [];
            session.CollapsedStageIds ??= [];
            session.CardDocument ??= new CardDocumentShellLayout();
            session.AgentClients ??= new AgentClientSettings();
            session.AgentClients.EnabledClients ??= [];
            return session;
        }
        catch
        {
            return new ProjectShellSession { ProjectId = projectId?.Trim() ?? "" };
        }
    }

    public async Task SaveAsync(
        string projectRoot,
        ProjectShellSession session,
        string? undoCoalesceKey = null,
        bool recordUndo = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        ArgumentNullException.ThrowIfNull(session);
        session.ProjectId = session.ProjectId?.Trim() ?? "";
        session.SelectedCardIds = [];
        session.LastSelectedCardId = null;
        session.DocumentBackStack = (session.DocumentBackStack ?? [])
            .Where(entry => entry is not null && !string.IsNullOrWhiteSpace(entry.RelativePath))
            .Select(CloneDoc)
            .ToList();
        session.CollapsedStageIds = (session.CollapsedStageIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        session.CardDocument ??= new CardDocumentShellLayout();
        session.AgentClients ??= new AgentClientSettings();
        session.AgentClients.EnabledClients = (session.AgentClients.EnabledClients ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (session.CurrentDocument is not null
            && string.IsNullOrWhiteSpace(session.CurrentDocument.RelativePath))
        {
            session.CurrentDocument = null;
            session.DocsPaneOpen = false;
        }
        else if (session.CurrentDocument is not null)
        {
            session.CurrentDocument = CloneDoc(session.CurrentDocument);
        }

        var path = GetPath(projectRoot, session.ProjectId);
        byte[]? existing = File.Exists(path) ? await File.ReadAllBytesAsync(path) : null;
        var wrote = await JsonFile.WriteIfChangedAsync(path, session);
        if (recordUndo && wrote && existing is { Length: > 0 } && BeforeSave is not null)
        {
            BeforeSave(projectRoot, existing, undoCoalesceKey);
        }
    }

    public string GetPath(string projectRoot, string? projectId = null)
    {
        if (DodaluLocalState.IsUnderDirectory(projectRoot, _boardsRoot))
        {
            return Path.Combine(projectRoot, FileName);
        }

        var id = string.IsNullOrWhiteSpace(projectId)
            ? new DirectoryInfo(projectRoot).Name
            : projectId;
        return Path.Combine(_boardsRoot, DodaluLocalState.SanitizeProjectId(id), FileName);
    }

    public static string GetPath(string projectRoot) =>
        new ProjectShellSessionService().GetPath(projectRoot);

    private static ProjectShellDocumentRef CloneDoc(ProjectShellDocumentRef entry) =>
        new()
        {
            CardId = string.IsNullOrWhiteSpace(entry.CardId) ? null : entry.CardId.Trim(),
            RelativePath = entry.RelativePath.Trim().Replace('\\', '/'),
            Anchor = string.IsNullOrWhiteSpace(entry.Anchor) ? null : entry.Anchor.Trim()
        };
}
