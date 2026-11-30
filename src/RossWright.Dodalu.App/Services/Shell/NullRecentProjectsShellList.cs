namespace RossWright.Dodalu.App.Services.Shell;

public sealed class NullRecentProjectsShellList : IRecentProjectsShellList
{
    public void Publish(IReadOnlyList<string> projectRoots)
    {
        // Linux/macOS: no built-in dynamic jump list API like Windows.
        // Closest Linux shape is freedesktop Desktop Actions on a .desktop file
        // (static or rewritten at runtime); leave that for packaging work later.
    }
}
