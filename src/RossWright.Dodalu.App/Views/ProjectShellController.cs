using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

public sealed class ProjectShellController
{
    private readonly AppOptionsService _appOptions;
    private readonly DodaluProjectService _projects;
    private readonly ProjectOptionsService _projectOptions;

    public ProjectShellController(
        AppOptionsService appOptions,
        DodaluProjectService projects,
        ProjectOptionsService projectOptions)
    {
        _appOptions = appOptions;
        _projects = projects;
        _projectOptions = projectOptions;
    }

    public bool HasWorkspace(string projectRoot)
    {
        return _projects.HasWorkspace(projectRoot);
    }

    public async Task<IReadOnlyList<string>> LoadKnownBoardsAsync()
    {
        await _appOptions.EnsureLoadedAsync();
        return _appOptions.Current.KnownBoards;
    }

    public async Task RemoveKnownBoardAsync(string projectRoot)
    {
        await _appOptions.RemoveKnownBoardAsync(projectRoot);
    }

    public async Task<ProjectOpenResult> OpenProjectAsync(string projectRoot, bool isNewWorkspace = false)
    {
        SnapFileAccessPolicy.Current.EnsureAllowed(projectRoot);
        await _projects.RepairWorkspaceAsync(projectRoot);
        await _projectOptions.ReloadAsync(projectRoot);
        var state = await _projects.LoadStateAsync(projectRoot);
        await _appOptions.EnrollKnownBoardAsync(projectRoot);

        return new ProjectOpenResult(projectRoot, state, isNewWorkspace);
    }

    public async Task<RecentProjectOpenResult> OpenRecentProjectAsync(string projectRoot)
    {
        SnapFileAccessPolicy.Current.EnsureAllowed(projectRoot);
        if (!Directory.Exists(projectRoot))
        {
            await _appOptions.RemoveMissingKnownBoardAsync(projectRoot);
            return RecentProjectOpenResult.Missing(projectRoot);
        }

        return RecentProjectOpenResult.Opened(await OpenProjectAsync(projectRoot));
    }
}

public sealed record ProjectOpenResult(string ProjectRoot, DodaluState State, bool IsNewWorkspace = false);

public sealed record RecentProjectOpenResult(
    string ProjectRoot,
    bool IsMissing,
    ProjectOpenResult? OpenedProject)
{
    public static RecentProjectOpenResult Missing(string projectRoot)
    {
        return new RecentProjectOpenResult(projectRoot, IsMissing: true, OpenedProject: null);
    }

    public static RecentProjectOpenResult Opened(ProjectOpenResult openedProject)
    {
        return new RecentProjectOpenResult(openedProject.ProjectRoot, IsMissing: false, openedProject);
    }
}
