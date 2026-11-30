using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>Shortens / classifies local Dodalu AppData board paths for UI display.</summary>
public static class ProjectPathDisplay
{
    /// <summary>
    /// True when <paramref name="path"/> is under
    /// <c>%LocalAppData%\Dodalu\boards</c> (boards created in-app).
    /// </summary>
    public static bool IsAppDataBoard(string? path) =>
        DodaluLocalState.IsAppDataBoard(path);

    /// <summary>
    /// If <paramref name="path"/> is under
    /// <c>%LocalAppData%\Dodalu\boards</c>, returns the relative suffix
    /// (board folder name / nested path). Otherwise returns the full path.
    /// </summary>
    public static string Format(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        string full;
        try
        {
            full = Path.GetFullPath(path.Trim());
        }
        catch
        {
            return path.Trim();
        }

        if (!IsAppDataBoard(full))
        {
            return full;
        }

        string boardsRoot;
        try
        {
            boardsRoot = Path.GetFullPath(DodaluLocalState.BoardsDirectory);
        }
        catch
        {
            return full;
        }

        var prefix = boardsRoot.TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);
        if (full.Length <= prefix.Length)
        {
            return string.Empty;
        }

        return full[(prefix.Length + 1)..];
    }
}
