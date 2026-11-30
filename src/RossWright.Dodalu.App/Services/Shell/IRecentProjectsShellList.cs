namespace RossWright.Dodalu.App.Services.Shell;

/// <summary>
/// OS shell integration for recent projects (Windows Jump List today).
/// Non-Windows implementations are no-ops until a platform equivalent is wired.
/// </summary>
public interface IRecentProjectsShellList
{
    void Publish(IReadOnlyList<string> projectRoots);
}
