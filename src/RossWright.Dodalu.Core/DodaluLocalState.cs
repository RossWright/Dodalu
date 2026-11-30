namespace RossWright.Dodalu.Core;

/// <summary>
/// Local machine state for Dodalu (catalog, logs, instance registry).
/// Lives at <c>%LocalAppData%\Dodalu</c>. The Windows Velopack install root is
/// <c>%LocalAppData%\Dodalu.App</c> (<c>packId</c>) so Setup/uninstall do not
/// collide with this data.
/// </summary>
public static class DodaluLocalState
{
    public const string StateFolderName = "Dodalu";

    private static string? _rootOverride;

    /// <summary>
    /// Redirects <see cref="Root"/> (and derived paths). Used by automated tests so
    /// they do not write GUID board shadows into the user's real local state.
    /// </summary>
    public static void SetRootOverride(string? root)
    {
        _rootOverride = string.IsNullOrWhiteSpace(root) ? null : Path.GetFullPath(root.Trim());
    }

    /// <summary>
    /// Root for durable local state: <c>%LocalAppData%\Dodalu</c>.
    /// </summary>
    public static string Root =>
        _rootOverride ?? Path.Combine(LocalAppDataRoot, StateFolderName);

    public static string ProjectCatalogPath => Path.Combine(Root, "project-catalog.json");

    public static string LogsDirectory => Path.Combine(Root, "logs");

    public static string LiveRegistryPath => Path.Combine(Root, "live.json");

    /// <summary>Local boards created from the Boards page (not repo folders).</summary>
    public static string BoardsDirectory => Path.Combine(Root, "boards");

    /// <summary>User-saved board templates (<c>templates/&lt;id&gt;/</c>).</summary>
    public static string TemplatesDirectory => Path.Combine(Root, "templates");

    /// <summary>AppData folder for a board's machine-local look/shell when the project is not an in-app board.</summary>
    public static string GetBoardShadowDirectory(string projectId) =>
        Path.Combine(BoardsDirectory, SanitizeProjectId(projectId));

    public static bool IsAppDataBoard(string? path) =>
        IsUnderDirectory(path, BoardsDirectory);

    public static string SanitizeProjectId(string? projectId)
    {
        var trimmed = projectId?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            trimmed = "unknown";
        }

        var chars = trimmed.Select(ch =>
            char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.' ? ch : '-').ToArray();
        var name = new string(chars).Trim('-');
        return string.IsNullOrWhiteSpace(name) ? "unknown" : name;
    }

    public static bool IsUnderDirectory(string? path, string? root)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(root))
        {
            return false;
        }

        try
        {
            var full = Path.GetFullPath(path.Trim());
            var prefix = Path.GetFullPath(root).TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            if (full.Length < prefix.Length
                || !full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (full.Length == prefix.Length)
            {
                return true;
            }

            var boundary = full[prefix.Length];
            return boundary == Path.DirectorySeparatorChar
                || boundary == Path.AltDirectorySeparatorChar;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>One copy of each user-added wallpaper, keyed by content hash.</summary>
    public static string WallpapersDirectory => Path.Combine(Root, "wallpapers");

    /// <summary>
    /// Ensures <see cref="Root"/> exists and returns its filesystem creation/birth time
    /// (first appearance of this machine-local state folder). Survives Velopack updates.
    /// </summary>
    public static DateTimeOffset EnsureRootBirthUtc()
    {
        Directory.CreateDirectory(Root);
        try
        {
            var created = Directory.GetCreationTimeUtc(Root);
            if (created.Year >= 2000)
            {
                return new DateTimeOffset(DateTime.SpecifyKind(created, DateTimeKind.Utc));
            }
        }
        catch
        {
            // Fall through.
        }

        return DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Best-effort rewrite of <see cref="Root"/> creation time (test helpers). Not all
    /// filesystems expose a mutable birth time.
    /// </summary>
    public static bool TrySetRootBirthUtc(DateTimeOffset utc)
    {
        try
        {
            Directory.CreateDirectory(Root);
            Directory.SetCreationTimeUtc(Root, utc.UtcDateTime);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string LocalAppDataRoot =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>
    /// True when <paramref name="directory"/> looks like a Velopack install tree
    /// (stub exe / Update.exe / current/), not mere app data.
    /// </summary>
    public static bool LooksLikeVelopackInstall(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return false;
        }

        if (Directory.Exists(Path.Combine(directory, "current")))
        {
            return true;
        }

        if (File.Exists(Path.Combine(directory, "Update.exe")))
        {
            return true;
        }

        // Velopack places a stub next to Update.exe / packages.
        foreach (var exe in Directory.EnumerateFiles(directory, "*.exe", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(exe);
            if (name.Equals("Update.exe", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return true;
        }

        return false;
    }
}
