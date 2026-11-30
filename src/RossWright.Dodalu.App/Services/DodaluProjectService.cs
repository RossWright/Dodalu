using Microsoft.Extensions.DependencyInjection;
using RossWright.MetalChain;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Services;

public sealed class DodaluProjectService
{
    private const string ContentFileDisplayName = DodaluBoardStore.ContentFileName;

    private readonly DodaluBoardStore _boards;
    private readonly ProjectShellSessionService _shellSessions;
    private readonly DodaluLookSeedService _lookSeeds;
    private readonly IMediator? _mediator;

    public DodaluProjectService()
        : this(new DodaluBoardStore(), new ProjectShellSessionService(), new DodaluLookSeedService(), null)
    {
    }

    [ActivatorUtilitiesConstructor]
    public DodaluProjectService(
        DodaluBoardStore boards,
        ProjectShellSessionService shellSessions,
        DodaluLookSeedService lookSeeds,
        IMediator? mediator = null)
    {
        _boards = boards;
        _shellSessions = shellSessions;
        _lookSeeds = lookSeeds;
        _mediator = mediator;
    }

    public bool HasWorkspace(string projectRoot)
    {
        return File.Exists(_boards.GetContentPath(projectRoot));
    }

    public async Task InitializeAsync(string projectRoot)
    {
        await RepairWorkspaceAsync(projectRoot);
    }

    /// <summary>
    /// Creates a new board folder under <see cref="DodaluLocalState.BoardsDirectory"/>,
    /// seeds <c>dodalu.json</c> + AppData look, and returns the absolute project root.
    /// </summary>
    public async Task<string> CreateLocalBoardAsync(string displayName, string? themeMode = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);

        var title = displayName.Trim();
        if (title.Length > DodaluState.MaxTitleLength)
        {
            title = title[..DodaluState.MaxTitleLength];
        }

        var slug = CreateProjectId(title);
        if (string.IsNullOrWhiteSpace(slug))
        {
            slug = "board";
        }

        Directory.CreateDirectory(DodaluLocalState.BoardsDirectory);
        var root = Path.Combine(DodaluLocalState.BoardsDirectory, slug);
        var suffix = 2;
        while (Directory.Exists(root))
        {
            root = Path.Combine(DodaluLocalState.BoardsDirectory, $"{slug}-{suffix}");
            suffix++;
        }

        Directory.CreateDirectory(root);
        await InitializeAsync(root);

        var project = await LoadProjectAsync(root);
        project.DisplayName = title;
        await SaveProjectAsync(root, project);
        await SetThemeModeAsync(root, themeMode);
        return root;
    }

    /// <summary>
    /// Creates a Quick Board (or folder board) from structure + look templates.
    /// </summary>
    public async Task<string> CreateBoardFromTemplatesAsync(
        string displayName,
        string? destinationRoot,
        DodaluContent? structureTemplate,
        DodaluLook? lookTemplate,
        string? lookTemplateDirectory = null,
        BoardTemplateCreateOverrides? overrides = null,
        string? fallbackThemeMode = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        var templates = new BoardTemplateStore();
        var state = templates.BuildBoardFromTemplates(displayName, structureTemplate, lookTemplate);
        overrides?.ApplyTo(state);

        string root;
        if (string.IsNullOrWhiteSpace(destinationRoot))
        {
            var slug = CreateProjectId(displayName.Trim());
            if (string.IsNullOrWhiteSpace(slug))
            {
                slug = "board";
            }

            Directory.CreateDirectory(DodaluLocalState.BoardsDirectory);
            root = Path.Combine(DodaluLocalState.BoardsDirectory, slug);
            var suffix = 2;
            while (Directory.Exists(root))
            {
                root = Path.Combine(DodaluLocalState.BoardsDirectory, $"{slug}-{suffix}");
                suffix++;
            }

            Directory.CreateDirectory(root);
        }
        else
        {
            root = Path.GetFullPath(destinationRoot);
            Directory.CreateDirectory(root);
            if (File.Exists(Path.Combine(root, DodaluBoardStore.ContentFileName)))
            {
                throw new InvalidOperationException(
                    $"{root} already contains a Dodalu board (dodalu.json).");
            }
        }

        if (!string.IsNullOrWhiteSpace(lookTemplateDirectory)
            && state.Appearance is not null
            && !string.IsNullOrWhiteSpace(state.Appearance.WallpaperFile)
            && !string.Equals(
                state.Appearance.WallpaperFile,
                BoardAppearance.DefaultWallpaperFile,
                StringComparison.OrdinalIgnoreCase))
        {
            var templateWallpaper = Path.Combine(
                lookTemplateDirectory,
                state.Appearance.WallpaperFile);
            if (File.Exists(templateWallpaper))
            {
                var imported = await _boards.LookStore.ImportWallpaperAsync(
                    templateWallpaper,
                    cancellationToken);
                state.Appearance.WallpaperFile = imported;
            }
            else
            {
                state.Appearance.WallpaperFile = BoardAppearance.DefaultWallpaperFile;
            }
        }

        await _boards.SaveStateAsync(root, state, cancellationToken);

        var theme = lookTemplate is not null && !string.IsNullOrWhiteSpace(lookTemplate.ThemeMode)
            ? lookTemplate.ThemeMode
            : fallbackThemeMode;
        if (!string.IsNullOrWhiteSpace(theme))
        {
            await SetThemeModeAsync(root, theme);
        }

        return root;
    }

    /// <summary>
    /// Creates a Quick Board from a Trello JSON import (structure, look, optional wallpaper).
    /// </summary>
    public async Task<string> CreateBoardFromTrelloImportAsync(
        TrelloBoardImportResult import,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(import);

        var displayName = import.SourceBoardName?.Trim();
        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = "Imported board";
        }

        var look = import.Look;
        if (!string.IsNullOrWhiteSpace(import.WallpaperUrl))
        {
            try
            {
                var tempPath = await DownloadWallpaperAsync(import.WallpaperUrl, cancellationToken);
                try
                {
                    look.Appearance.WallpaperFile = await _boards.LookStore.ImportWallpaperAsync(
                        tempPath,
                        cancellationToken);
                    look.Appearance.WallpaperMode = import.WallpaperTile
                        ? WallpaperModes.Tile
                        : WallpaperModes.Fit;
                }
                finally
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
            }
            catch
            {
                look.Appearance.WallpaperFile = BoardAppearance.DefaultWallpaperFile;
                look.Appearance.WallpaperMode = WallpaperModes.Tile;
            }
        }

        return await CreateBoardFromTemplatesAsync(
            displayName,
            destinationRoot: null,
            import.Content,
            look,
            lookTemplateDirectory: null,
            overrides: null,
            fallbackThemeMode: look.ThemeMode,
            cancellationToken);
    }

    private static async Task<string> DownloadWallpaperAsync(string url, CancellationToken cancellationToken)
    {
        using var client = new HttpClient();
        using var response = await client.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var extension = Path.GetExtension(new Uri(url).AbsolutePath);
        if (string.IsNullOrWhiteSpace(extension) || extension.Length > 8)
        {
            extension = ".jpg";
        }

        var tempPath = Path.Combine(Path.GetTempPath(), $"dodalu-trello-{Guid.NewGuid():N}{extension}");
        await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken);
        return tempPath;
    }

    /// <summary>
    /// Moves an in-app (AppData) board into <paramref name="destinationRoot"/>.
    /// Content and backing docs go to the folder; look and shell stay under AppData
    /// <c>boards/{projectId}/</c> (the original quick-board directory).
    /// </summary>
    public async Task MoveLocalBoardToFolderAsync(string sourceRoot, string destinationRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationRoot);

        var source = Path.GetFullPath(sourceRoot);
        var dest = Path.GetFullPath(destinationRoot);
        if (!DodaluLocalState.IsAppDataBoard(source))
        {
            throw new InvalidOperationException("Only Quick Boards (on this computer) can be moved to a folder.");
        }

        if (string.Equals(source, dest, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Choose a different folder than the current board.");
        }

        if (DodaluLocalState.IsUnderDirectory(dest, DodaluLocalState.BoardsDirectory))
        {
            throw new InvalidOperationException("Pick a project folder outside Dodalu’s local boards.");
        }

        if (DodaluLocalState.IsUnderDirectory(dest, source)
            || DodaluLocalState.IsUnderDirectory(source, dest))
        {
            throw new InvalidOperationException("The destination cannot be inside the current board folder.");
        }

        Directory.CreateDirectory(dest);
        if (File.Exists(Path.Combine(dest, DodaluBoardStore.ContentFileName)))
        {
            throw new InvalidOperationException(
                $"{dest} already contains a Dodalu board (dodalu.json). Pick an empty folder or a project without a board.");
        }

        var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            DodaluLookStore.LookFileName,
            ProjectShellSessionService.FileName
        };

        foreach (var entry in Directory.EnumerateFileSystemEntries(source))
        {
            var name = Path.GetFileName(entry);
            if (skip.Contains(name))
            {
                continue;
            }

            var target = Path.Combine(dest, name);
            if (File.Exists(target) || Directory.Exists(target))
            {
                throw new InvalidOperationException(
                    $"Cannot move “{name}”: it already exists in the destination folder.");
            }

            if (File.Exists(entry))
            {
                MoveFileAcrossVolumes(entry, target);
            }
            else
            {
                MoveDirectoryAcrossVolumes(entry, target);
            }
        }

        if (!File.Exists(Path.Combine(dest, DodaluBoardStore.ContentFileName)))
        {
            throw new InvalidOperationException("The board’s dodalu.json could not be moved to the destination.");
        }
    }

    /// <summary>
    /// <see cref="File.Move"/> / <see cref="Directory.Move"/> fail with
    /// "Invalid cross-device link" when source and dest are on different mounts
    /// (common on Linux: LocalAppData vs /tmp or another disk).
    /// </summary>
    private static void MoveFileAcrossVolumes(string source, string destination)
    {
        try
        {
            File.Move(source, destination);
        }
        catch (IOException)
        {
            File.Copy(source, destination, overwrite: false);
            File.Delete(source);
        }
    }

    private static void MoveDirectoryAcrossVolumes(string source, string destination)
    {
        try
        {
            Directory.Move(source, destination);
        }
        catch (IOException)
        {
            CopyDirectoryRecursive(source, destination);
            Directory.Delete(source, recursive: true);
        }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            File.Copy(file, Path.Combine(destinationDir, Path.GetFileName(file)), overwrite: false);
        }

        foreach (var dir in Directory.EnumerateDirectories(sourceDir))
        {
            CopyDirectoryRecursive(dir, Path.Combine(destinationDir, Path.GetFileName(dir)));
        }
    }

    public async Task<WorkspaceRepairResult> RepairWorkspaceAsync(string projectRoot)
    {
        var result = new WorkspaceRepairResult
        {
            ProjectRoot = projectRoot
        };

        await EnsureStateStoreAsync(projectRoot, result);
        return result;
    }

    /// <summary>
    /// Loads this project's AppData shell session (per-machine chrome: selection, docs
    /// history, collapsed stages, card document geometry, agent client prefs).
    /// </summary>
    public async Task<ProjectShellSession> LoadShellSessionAsync(string projectRoot)
    {
        var project = await LoadProjectAsync(projectRoot);
        return await _shellSessions.LoadAsync(projectRoot, project.ProjectId);
    }

    public Action<string, byte[], string?>? ShellBeforeSave
    {
        get => _shellSessions.BeforeSave;
        set => _shellSessions.BeforeSave = value;
    }

    public Task SaveShellSessionAsync(
        string projectRoot,
        ProjectShellSession session,
        string? undoCoalesceKey = null,
        bool recordUndo = true) =>
        _shellSessions.SaveAsync(projectRoot, session, undoCoalesceKey, recordUndo);

    /// <summary>
    /// Project chrome theme lives on the AppData look shadow (a look concern, not shell —
    /// see #00042), keyed by the same project id as <c>dodalu.json</c>.
    /// </summary>
    public async Task<string> GetThemeModeAsync(string projectRoot)
    {
        var project = await LoadProjectAsync(projectRoot);
        var look = await _boards.LookStore.LoadAsync(projectRoot, project.ProjectId);
        return ProjectThemeModes.Normalize(look.ThemeMode);
    }

    public async Task SetThemeModeAsync(string projectRoot, string? themeMode)
    {
        var project = await LoadProjectAsync(projectRoot);
        var look = await _boards.LookStore.LoadAsync(projectRoot, project.ProjectId);
        look.ThemeMode = ProjectThemeModes.Normalize(themeMode);
        await _boards.LookStore.SaveAsync(projectRoot, look);
    }

    /// <summary>Whether this board currently opts in to adopting shared <c>dodalu.ui.json</c> look updates.</summary>
    public async Task<bool> GetUseSharedLookAsync(string projectRoot)
    {
        var project = await LoadProjectAsync(projectRoot);
        var look = await _boards.LookStore.LoadAsync(projectRoot, project.ProjectId);
        return look.UseSharedLook;
    }

    /// <summary>
    /// Turns shared look on (writes <c>dodalu.ui.json</c> and wallpaper sidecar into
    /// the project folder) or off (moves them back to AppData).
    /// </summary>
    public async Task SetUseSharedLookAsync(string projectRoot, bool useSharedLook)
    {
        if (DodaluLocalState.IsAppDataBoard(projectRoot))
        {
            return;
        }

        var project = await LoadProjectAsync(projectRoot);
        if (useSharedLook)
        {
            await _lookSeeds.PublishAsync(projectRoot, project.ProjectId);
        }
        else
        {
            await _lookSeeds.UnshareAsync(projectRoot, project.ProjectId);
        }
    }

    /// <summary>
    /// True when <see cref="GetUseSharedLookAsync"/> is on and the project-root
    /// <c>dodalu.ui.json</c> seed's hash differs from what this AppData look shadow last adopted.
    /// </summary>
    public async Task<bool> ShouldPromptForSharedLookUpdateAsync(string projectRoot)
    {
        var project = await LoadProjectAsync(projectRoot);
        return await _lookSeeds.HasUpdateAsync(projectRoot, project.ProjectId);
    }

    /// <summary>Adopts the project-root <c>dodalu.ui.json</c> seed into this board's AppData look.</summary>
    public async Task<bool> AdoptSharedLookAsync(string projectRoot)
    {
        var project = await LoadProjectAsync(projectRoot);
        return await _lookSeeds.AdoptSeedAsync(projectRoot, project.ProjectId);
    }

    /// <summary>Declines the currently-available shared look update (turns sharing off for this board).</summary>
    /// <summary>Declines the currently-available shared look update (keeps the project seed, uses AppData look).</summary>
    public async Task DeclineSharedLookAsync(string projectRoot)
    {
        var project = await LoadProjectAsync(projectRoot);
        var look = await _boards.LookStore.LoadAsync(projectRoot, project.ProjectId);
        look.UseSharedLook = false;
        await _boards.LookStore.SaveAsync(projectRoot, look);
    }

    private async Task EnsureStateStoreAsync(string projectRoot, WorkspaceRepairResult? result)
    {
        var contentPath = _boards.GetContentPath(projectRoot);
        if (!File.Exists(contentPath))
        {
            var state = await _boards.LoadStateAsync(projectRoot);
            state.DisplayName = string.IsNullOrWhiteSpace(state.DisplayName)
                ? new DirectoryInfo(projectRoot).Name
                : state.DisplayName.Trim();
            state.CreatedUtc = ResolveCreatedUtc(projectRoot, state.CreatedUtc);
            await _boards.SaveStateIfChangedAsync(projectRoot, state);
            result?.MarkCreated(ContentFileDisplayName);
            return;
        }

        var existing = await LoadStateAsync(projectRoot);
        if (await _boards.SaveStateIfChangedAsync(projectRoot, existing))
        {
            result?.MarkUpdated(ContentFileDisplayName);
        }
        else
        {
            result?.MarkExisting(ContentFileDisplayName);
        }
    }

    public async Task<DodaluProject> LoadProjectAsync(string projectRoot)
    {
        var state = await _boards.LoadStateAsync(projectRoot);
        var contentDirty = false;

        if (string.IsNullOrWhiteSpace(state.ProjectId))
        {
            state.ProjectId = CreateProjectId(projectRoot);
            contentDirty = true;
        }

        if (string.IsNullOrWhiteSpace(state.DisplayName))
        {
            state.DisplayName = new DirectoryInfo(projectRoot).Name;
            contentDirty = true;
        }

        var resolvedCreated = ResolveCreatedUtc(projectRoot, state.CreatedUtc);
        if (state.CreatedUtc != resolvedCreated)
        {
            state.CreatedUtc = resolvedCreated;
            contentDirty = true;
        }

        if (contentDirty)
        {
            await _boards.SaveStateIfChangedAsync(projectRoot, state);
        }

        var shell = await _shellSessions.LoadAsync(projectRoot, state.ProjectId);
        shell.AgentClients ??= new AgentClientSettings();
        shell.AgentClients.EnabledClients ??= [];

        return new DodaluProject
        {
            ProjectId = state.ProjectId,
            DisplayName = state.DisplayName,
            RootPath = projectRoot,
            CreatedUtc = state.CreatedUtc,
            AgentClients = shell.AgentClients
        };
    }

    public async Task SaveProjectAsync(string projectRoot, DodaluProject project)
    {
        ArgumentNullException.ThrowIfNull(project);

        var state = await _boards.LoadStateAsync(projectRoot);
        project.CreatedUtc = ResolveCreatedUtc(projectRoot, project.CreatedUtc);

        var displayName = project.DisplayName?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = new DirectoryInfo(projectRoot).Name;
        }

        var contentDirty = false;
        if (!string.Equals(state.DisplayName, displayName, StringComparison.Ordinal))
        {
            state.DisplayName = displayName;
            contentDirty = true;
        }

        if (state.CreatedUtc != project.CreatedUtc)
        {
            state.CreatedUtc = project.CreatedUtc;
            contentDirty = true;
        }

        if (!string.IsNullOrWhiteSpace(project.ProjectId)
            && !string.Equals(state.ProjectId, project.ProjectId, StringComparison.Ordinal))
        {
            state.ProjectId = project.ProjectId.Trim();
            contentDirty = true;
        }

        if (contentDirty)
        {
            await _boards.SaveStateAsync(projectRoot, state);
        }

        var projectId = string.IsNullOrWhiteSpace(state.ProjectId)
            ? CreateProjectId(projectRoot)
            : state.ProjectId;
        var shell = await _shellSessions.LoadAsync(projectRoot, state.ProjectId);
        shell.AgentClients = project.AgentClients ?? new AgentClientSettings();
        shell.AgentClients.EnabledClients ??= [];
        shell.ProjectId = projectId;
        await _shellSessions.SaveAsync(projectRoot, shell);
    }

    /// <summary>
    /// Prefers a stored stamp when it is not after the project folder's birth time.
    /// Heals values rewritten to "now" when <c>createdUtc</c> was missing from JSON
    /// (property default used to be <see cref="DateTimeOffset.UtcNow"/>).
    /// </summary>
    public static DateTimeOffset ResolveCreatedUtc(string projectRoot, DateTimeOffset stored)
    {
        DateTimeOffset? folderCreated = null;
        try
        {
            if (Directory.Exists(projectRoot))
            {
                folderCreated = new DateTimeOffset(Directory.GetCreationTimeUtc(projectRoot));
            }
        }
        catch
        {
            // Fall through to stored / UtcNow.
        }

        if (stored == default && folderCreated is null)
        {
            return DateTimeOffset.UtcNow;
        }

        if (stored == default)
        {
            return folderCreated!.Value;
        }

        if (folderCreated is null)
        {
            return stored;
        }

        // Folder birth is an upper bound on true create time. A stored stamp newer than
        // the folder (typical after a rewrite that injected UtcNow) is discarded.
        return stored <= folderCreated.Value ? stored : folderCreated.Value;
    }

    public async Task<DodaluState> LoadStateAsync(string projectRoot)
    {
        return await _boards.LoadStateAsync(projectRoot);
    }

    public async Task<DodaluLook> LoadLookAsync(string projectRoot)
    {
        var project = await LoadProjectAsync(projectRoot);
        return await _boards.LookStore.LoadAsync(projectRoot, project.ProjectId);
    }

    public async Task SaveStateAsync(string projectRoot, DodaluState state)
    {
        await _boards.SaveStateAsync(projectRoot, state);
    }

    public async Task<MoveCardStageResult> MoveCardStageAsync(
        string projectRoot,
        string cardId,
        string targetStage,
        MoveCardStagePlacement placement = MoveCardStagePlacement.Append,
        string? requiredCurrentStage = null,
        int? order = null)
    {
        var request = new MoveCardStageRequest(
            projectRoot,
            cardId,
            targetStage,
            Placement: placement,
            RequiredCurrentStage: requiredCurrentStage,
            Order: order);

        if (_mediator is not null)
        {
            return await _mediator.Send(request);
        }

        return await new MoveCardStageHandler(_boards).Handle(request, CancellationToken.None);
    }

    /// <summary>
    /// Delegates to <see cref="DodaluBoardRules.CreateProjectId"/> so a brand-new project's
    /// <c>dodalu.json</c> id matches the id used for AppData look/shell folders.
    /// </summary>
    private static string CreateProjectId(string projectRoot)
    {
        return DodaluBoardRules.CreateProjectId(projectRoot);
    }
}
