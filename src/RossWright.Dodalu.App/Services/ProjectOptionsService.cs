using System.Collections.Concurrent;
using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Services;

public sealed class ProjectOptionsService
{
    private readonly DodaluProjectService _store;
    private readonly ConcurrentDictionary<string, ProjectOptionsEntry> _projects = new(StringComparer.OrdinalIgnoreCase);

    public ProjectOptionsService(DodaluProjectService store)
    {
        _store = store;
    }

    public async Task<DodaluProject> LoadAsync(string projectRoot)
    {
        var key = NormalizeRoot(projectRoot);
        var project = await _store.LoadProjectAsync(projectRoot);
        _projects[key] = new ProjectOptionsEntry(Clone(project));
        return Clone(project);
    }

    public async Task<DodaluProject> ReloadAsync(string projectRoot)
    {
        return await LoadAsync(projectRoot);
    }

    public async Task<DodaluProject> GetAsync(string projectRoot)
    {
        var key = NormalizeRoot(projectRoot);
        if (_projects.TryGetValue(key, out var entry))
        {
            return Clone(entry.Project);
        }

        return await LoadAsync(projectRoot);
    }

    public async Task SaveAsync(string projectRoot, DodaluProject project)
    {
        Normalize(project, projectRoot);
        var normalized = Clone(project);
        Normalize(normalized, projectRoot);

        // UI saves (display name) often hold a project clone loaded before Agents
        // flyout Setup. AgentGuidanceService writes enabledClients via
        // DodaluProjectService; stomping them here flipped Codex/Cursor from Ready
        // back to Not Setup after the next UI save.
        var disk = await _store.LoadProjectAsync(projectRoot);
        normalized.AgentClients = Clone(disk.AgentClients ?? new AgentClientSettings());

        await _store.SaveProjectAsync(projectRoot, normalized);
        _projects[NormalizeRoot(projectRoot)] = new ProjectOptionsEntry(Clone(normalized));
    }

    private static void Normalize(DodaluProject project, string projectRoot)
    {
        project.RootPath = string.IsNullOrWhiteSpace(project.RootPath) ? projectRoot : project.RootPath;
        project.DisplayName = string.IsNullOrWhiteSpace(project.DisplayName)
            ? new DirectoryInfo(projectRoot).Name
            : project.DisplayName;
    }

    private static string NormalizeRoot(string projectRoot)
    {
        return Path.GetFullPath(projectRoot);
    }

    private static DodaluProject Clone(DodaluProject project)
    {
        return new DodaluProject
        {
            SchemaVersion = project.SchemaVersion,
            ProjectId = project.ProjectId,
            DisplayName = project.DisplayName,
            RootPath = project.RootPath,
            CreatedUtc = project.CreatedUtc,
            AgentClients = Clone(project.AgentClients ?? new AgentClientSettings())
        };
    }

    private static AgentClientSettings Clone(AgentClientSettings settings)
    {
        return new AgentClientSettings
        {
            EnabledClients = settings.EnabledClients?.ToList() ?? [],
            GuidanceVersion = settings.GuidanceVersion
        };
    }

    private sealed record ProjectOptionsEntry(DodaluProject Project);
}
