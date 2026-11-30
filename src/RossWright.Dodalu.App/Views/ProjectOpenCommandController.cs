namespace RossWright.Dodalu.App.Views;

public sealed class ProjectOpenCommandController
{
    private readonly ProjectShellController _projectShell;

    public ProjectOpenCommandController(ProjectShellController projectShell)
    {
        _projectShell = projectShell;
    }

    public async Task<IReadOnlyList<string>> LoadKnownBoardsAsync()
    {
        return await _projectShell.LoadKnownBoardsAsync();
    }

    public async Task RemoveKnownBoardAsync(string projectRoot)
    {
        await _projectShell.RemoveKnownBoardAsync(projectRoot);
    }

    public async Task<ProjectOpenCommandResult> OpenProjectAsync(
        string projectRoot,
        Func<string, Task<bool>> confirmAddWorkspaceAsync)
    {
        var isNewWorkspace = !_projectShell.HasWorkspace(projectRoot);
        if (isNewWorkspace && !await confirmAddWorkspaceAsync(projectRoot))
        {
            return ProjectOpenCommandResult.Cancelled(projectRoot);
        }

        try
        {
            return ProjectOpenCommandResult.Opened(
                await _projectShell.OpenProjectAsync(projectRoot, isNewWorkspace));
        }
        catch (Exception ex)
        {
            return ProjectOpenCommandResult.Failed(projectRoot, ex.Message);
        }
    }

    public async Task<ProjectOpenCommandResult> OpenRecentProjectAsync(string projectRoot)
    {
        try
        {
            var result = await _projectShell.OpenRecentProjectAsync(projectRoot);
            if (result.IsMissing)
            {
                return ProjectOpenCommandResult.MissingRecent(projectRoot);
            }

            return ProjectOpenCommandResult.Opened(result.OpenedProject
                ?? throw new InvalidOperationException("Known board open result did not include project state."));
        }
        catch (Exception ex)
        {
            return ProjectOpenCommandResult.Failed(projectRoot, ex.Message);
        }
    }
}

public sealed record ProjectOpenCommandResult(
    string ProjectRoot,
    ProjectOpenCommandOutcome Outcome,
    ProjectOpenResult? OpenedProject,
    string? ErrorMessage)
{
    public static ProjectOpenCommandResult Opened(ProjectOpenResult openedProject)
    {
        return new ProjectOpenCommandResult(
            openedProject.ProjectRoot,
            ProjectOpenCommandOutcome.Opened,
            openedProject,
            ErrorMessage: null);
    }

    public static ProjectOpenCommandResult Cancelled(string projectRoot)
    {
        return new ProjectOpenCommandResult(
            projectRoot,
            ProjectOpenCommandOutcome.Cancelled,
            OpenedProject: null,
            ErrorMessage: null);
    }

    public static ProjectOpenCommandResult MissingRecent(string projectRoot)
    {
        return new ProjectOpenCommandResult(
            projectRoot,
            ProjectOpenCommandOutcome.MissingRecent,
            OpenedProject: null,
            ErrorMessage: null);
    }

    public static ProjectOpenCommandResult Failed(string projectRoot, string errorMessage)
    {
        return new ProjectOpenCommandResult(
            projectRoot,
            ProjectOpenCommandOutcome.Failed,
            OpenedProject: null,
            errorMessage);
    }
}

public enum ProjectOpenCommandOutcome
{
    Opened,
    Cancelled,
    MissingRecent,
    Failed
}
