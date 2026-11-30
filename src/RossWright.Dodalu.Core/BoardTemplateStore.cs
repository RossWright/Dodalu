using System.Text.Json;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

/// <summary>
/// Saves and loads board templates under <see cref="DodaluLocalState.TemplatesDirectory"/>.
/// Starter cards never include specs or attachments.
/// </summary>
public sealed class BoardTemplateStore
{
    public const string MetadataFileName = "template.json";
    public const string ContentFileName = DodaluBoardStore.ContentFileName;
    public const string LookFileName = DodaluLookStore.LookFileName;

    private readonly JsonSerializerOptions _json = DodaluJsonOptions.Create(indented: true);
    private readonly string _templatesRoot;

    public BoardTemplateStore()
        : this(DodaluLocalState.TemplatesDirectory)
    {
    }

    public BoardTemplateStore(string templatesRoot)
    {
        _templatesRoot = Path.GetFullPath(
            string.IsNullOrWhiteSpace(templatesRoot)
                ? DodaluLocalState.TemplatesDirectory
                : templatesRoot);
    }

    public string TemplatesRoot => _templatesRoot;

    public async Task<IReadOnlyList<BoardTemplateInfo>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureBuiltInTemplates();
        if (!Directory.Exists(_templatesRoot))
        {
            return [];
        }

        var results = new List<BoardTemplateInfo>();
        foreach (var dir in Directory.EnumerateDirectories(_templatesRoot))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var meta = await TryReadMetadataAsync(dir, cancellationToken);
            if (meta is null || string.IsNullOrWhiteSpace(meta.Name))
            {
                continue;
            }

            results.Add(ToInfo(meta, dir));
        }

        return results
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<BoardTemplateInfo> SaveFromBoardAsync(
        DodaluState state,
        DodaluLook look,
        BoardTemplateSaveOptions options,
        string? sourceWallpaperAbsolutePath = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(look);
        ArgumentNullException.ThrowIfNull(options);

        var name = options.Name?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Template name is required.");
        }

        if (!options.IncludeStructure && !options.IncludeLook)
        {
            throw new InvalidOperationException("Select at least structure or look.");
        }

        if (options.IncludeStarterCards && !options.IncludeStructure)
        {
            throw new InvalidOperationException("Starter cards require the structure slice.");
        }

        Directory.CreateDirectory(_templatesRoot);
        var id = MakeUniqueTemplateId(name);
        var dir = Path.Combine(_templatesRoot, id);
        Directory.CreateDirectory(dir);

        var (content, lookSlice) = DodaluBoardComposition.Split(state);
        // Prefer the caller's look (may include themeMode / wallpaper not yet on state).
        lookSlice = CloneLook(look);
        lookSlice.ProjectId = content.ProjectId;

        string? wallpaperFileName = null;
        if (options.IncludeLook)
        {
            wallpaperFileName = await CopyWallpaperAsync(
                dir,
                lookSlice,
                sourceWallpaperAbsolutePath,
                cancellationToken);
            lookSlice.UseSharedLook = false;
            lookSlice.SeedHash = null;
            lookSlice.SeedUpdatedUtc = null;
            await File.WriteAllTextAsync(
                Path.Combine(dir, LookFileName),
                JsonSerializer.Serialize(lookSlice, _json),
                cancellationToken);
        }

        if (options.IncludeStructure)
        {
            var structure = BuildStructureContent(
                content,
                includeStarterCards: options.IncludeStarterCards);
            await File.WriteAllTextAsync(
                Path.Combine(dir, ContentFileName),
                JsonSerializer.Serialize(structure, _json),
                cancellationToken);
        }

        var now = DateTimeOffset.UtcNow;
        var meta = new BoardTemplateMetadata
        {
            SchemaVersion = BoardTemplateMetadata.CurrentSchemaVersion,
            Id = id,
            Name = name,
            CreatedUtc = now,
            UpdatedUtc = now,
            HasStructure = options.IncludeStructure,
            HasLook = options.IncludeLook,
            HasStarterCards = options.IncludeStructure && options.IncludeStarterCards,
            WallpaperFileName = wallpaperFileName
        };
        await File.WriteAllTextAsync(
            Path.Combine(dir, MetadataFileName),
            JsonSerializer.Serialize(meta, _json),
            cancellationToken);

        return ToInfo(meta, dir);
    }

    public async Task<(DodaluContent? Content, DodaluLook? Look, BoardTemplateMetadata Meta)> LoadAsync(
        string templateId,
        CancellationToken cancellationToken = default)
    {
        var dir = ResolveTemplateDirectory(templateId);
        var meta = await TryReadMetadataAsync(dir, cancellationToken)
            ?? throw new InvalidOperationException($"Template '{templateId}' was not found.");

        DodaluContent? content = null;
        DodaluLook? look = null;
        if (meta.HasStructure)
        {
            var text = await File.ReadAllTextAsync(Path.Combine(dir, ContentFileName), cancellationToken);
            content = JsonSerializer.Deserialize<DodaluContent>(text, _json)
                ?? throw new InvalidOperationException("Template content is invalid.");
        }

        if (meta.HasLook)
        {
            var text = await File.ReadAllTextAsync(Path.Combine(dir, LookFileName), cancellationToken);
            look = JsonSerializer.Deserialize<DodaluLook>(text, _json)
                ?? throw new InvalidOperationException("Template look is invalid.");
        }

        return (content, look, meta);
    }

    /// <summary>
    /// Builds a new board state from structure + look templates (either may be null
    /// when the other supplies defaults). Starter cards are remapped to new ids.
    /// </summary>
    public DodaluState BuildBoardFromTemplates(
        string displayName,
        DodaluContent? structureTemplate,
        DodaluLook? lookTemplate)
    {
        var projectId = Guid.NewGuid().ToString("N");
        var content = structureTemplate is null
            ? DodaluContent.CreateDefault(projectId)
            : CloneContentForNewBoard(structureTemplate, projectId, displayName);

        content.DisplayName = displayName.Trim();
        content.CreatedUtc = DateTimeOffset.UtcNow;
        content.ProjectId = projectId;

        var look = lookTemplate is null
            ? DodaluLook.CreateDefault(projectId)
            : CloneLook(lookTemplate);
        look.ProjectId = projectId;
        look.UseSharedLook = false;
        look.SeedHash = null;
        look.SeedUpdatedUtc = null;

        // Drop wallpaper file names that are template-local; caller copies wallpaper.
        if (!string.IsNullOrWhiteSpace(look.Appearance.WallpaperFile)
            && !string.Equals(
                look.Appearance.WallpaperFile,
                BoardAppearance.DefaultWallpaperFile,
                StringComparison.OrdinalIgnoreCase)
            && !Path.IsPathRooted(look.Appearance.WallpaperFile))
        {
            // Keep relative name; apply path remaps when installing into destination.
        }

        return DodaluBoardComposition.Compose(content, look);
    }

    public string GetTemplateDirectory(string templateId) =>
        ResolveTemplateDirectory(templateId);

    /// <summary>
    /// Deletes a user template. Built-in packs (and ids under <c>builtin-</c>) cannot be removed.
    /// </summary>
    public async Task DeleteAsync(string templateId, CancellationToken cancellationToken = default)
    {
        var dir = ResolveTemplateDirectory(templateId);
        var meta = await TryReadMetadataAsync(dir, cancellationToken)
            ?? throw new InvalidOperationException($"Template '{templateId}' was not found.");
        if (IsBuiltInTemplate(meta))
        {
            throw new InvalidOperationException($"Built-in template '{meta.Name}' cannot be deleted.");
        }

        Directory.Delete(dir, recursive: true);
    }

    /// <summary>
    /// Seeds missing built-in packs from <paramref name="packRoot"/> (shipped
    /// <c>BuiltInTemplates</c> beside the app). Falls back to the legacy Classic
    /// kanban seed when no pack root is available.
    /// </summary>
    public void EnsureBuiltInTemplates(string? packRoot = null)
    {
        Directory.CreateDirectory(_templatesRoot);
        packRoot ??= ResolveDefaultBuiltInPackRoot();
        if (!string.IsNullOrWhiteSpace(packRoot) && Directory.Exists(packRoot))
        {
            foreach (var sourceDir in Directory.EnumerateDirectories(packRoot))
            {
                var id = Path.GetFileName(sourceDir);
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                var destDir = Path.Combine(_templatesRoot, id);
                var destMeta = Path.Combine(destDir, MetadataFileName);
                if (File.Exists(destMeta))
                {
                    continue;
                }

                CopyTemplateDirectory(sourceDir, destDir);
            }

            return;
        }

        EnsureLegacyClassicKanban();
    }

    /// <summary>Back-compat alias used by older call sites.</summary>
    public void EnsureBuiltInDefaultAsync() => EnsureBuiltInTemplates();

    private static string? ResolveDefaultBuiltInPackRoot()
    {
        var besideApp = Path.Combine(AppContext.BaseDirectory, "BuiltInTemplates");
        if (Directory.Exists(besideApp))
        {
            return besideApp;
        }

        // Repo checkout: art/templates relative to the app project when running from bin/.
        var probe = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && !string.IsNullOrWhiteSpace(probe); i++)
        {
            var art = Path.Combine(probe, "art", "templates");
            if (Directory.Exists(art))
            {
                return art;
            }

            probe = Directory.GetParent(probe)?.FullName ?? "";
        }

        return null;
    }

    private static void CopyTemplateDirectory(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            var name = Path.GetFileName(file);
            File.Copy(file, Path.Combine(destDir, name), overwrite: false);
        }
    }

    private void EnsureLegacyClassicKanban()
    {
        var id = "builtin-classic-kanban";
        var dir = Path.Combine(_templatesRoot, id);
        var metaPath = Path.Combine(dir, MetadataFileName);
        if (File.Exists(metaPath))
        {
            return;
        }

        Directory.CreateDirectory(dir);
        var content = DodaluContent.CreateDefault("builtin");
        content.DisplayName = "Classic kanban";
        File.WriteAllText(Path.Combine(dir, ContentFileName), JsonSerializer.Serialize(content, _json));

        var look = DodaluLook.CreateDefault("builtin");
        look.Stages =
        [
            new StageLook { Id = "to-do", BackgroundColor = "#2b3340", Width = 1 },
            new StageLook { Id = "doing", BackgroundColor = "#314235", Width = 1 },
            new StageLook { Id = "done", BackgroundColor = "#3a3140", Width = 1 }
        ];
        File.WriteAllText(Path.Combine(dir, LookFileName), JsonSerializer.Serialize(look, _json));

        var now = DateTimeOffset.UtcNow;
        var meta = new BoardTemplateMetadata
        {
            Id = id,
            Name = "Classic kanban",
            CreatedUtc = now,
            UpdatedUtc = now,
            HasStructure = true,
            HasLook = true,
            HasStarterCards = false,
            IsBuiltIn = true
        };
        File.WriteAllText(metaPath, JsonSerializer.Serialize(meta, _json));
    }

    private static bool IsBuiltInTemplate(BoardTemplateMetadata meta) =>
        meta.IsBuiltIn
        || meta.Id.StartsWith("builtin-", StringComparison.OrdinalIgnoreCase);

    private static BoardTemplateInfo ToInfo(BoardTemplateMetadata meta, string directory) =>
        new(
            meta.Id,
            meta.Name,
            meta.HasStructure,
            meta.HasLook,
            meta.HasStarterCards,
            directory,
            IsBuiltInTemplate(meta));

    private static DodaluLook CloneLook(DodaluLook look)
    {
        var json = JsonSerializer.Serialize(look);
        return JsonSerializer.Deserialize<DodaluLook>(json) ?? DodaluLook.CreateDefault(look.ProjectId);
    }

    private static DodaluContent BuildStructureContent(DodaluContent source, bool includeStarterCards)
    {
        var content = new DodaluContent
        {
            Comment = source.Comment,
            SchemaVersion = DodaluContent.CurrentSchemaVersion,
            ProjectId = "template",
            DisplayName = source.DisplayName,
            CreatedUtc = default,
            SpecDocumentsDirectory = source.SpecDocumentsDirectory,
            UseCardArchive = source.UseCardArchive,
            UseEffort = source.UseEffort,
            AllowMcpEffortWrites = source.AllowMcpEffortWrites,
            EffortSuffix = source.EffortSuffix,
            NextCardNumber = 1,
            Stages = source.Stages
                .Select(stage => new ContentStage
                {
                    Id = stage.Id,
                    Title = stage.Title,
                    Index = stage.Index
                })
                .ToList(),
            Tags = source.Tags
                .Select(tag => new ContentTag { Id = tag.Id, Title = tag.Title })
                .ToList(),
            Cards = []
        };

        if (!includeStarterCards)
        {
            return content;
        }

        var oldToNew = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var next = 1;
        foreach (var card in source.Cards.Where(c => !c.IsArchived).OrderBy(c => c.Index).ThenBy(c => c.Id))
        {
            oldToNew[card.Id] = next.ToString("D5");
            next++;
        }

        var cards = new List<CardRecord>();
        foreach (var card in source.Cards.Where(c => !c.IsArchived).OrderBy(c => c.Index).ThenBy(c => c.Id))
        {
            var newId = oldToNew[card.Id];
            CardParent? parent = null;
            if (card.Parent is { } p)
            {
                if (string.Equals(p.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase))
                {
                    parent = CardParent.ForStage(p.Id);
                }
                else if (string.Equals(p.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase)
                    && oldToNew.TryGetValue(p.Id, out var newBucketId))
                {
                    parent = CardParent.ForBucket(newBucketId);
                }
                else
                {
                    continue;
                }
            }

            cards.Add(new CardRecord
            {
                Id = newId,
                Title = card.Title,
                Kind = card.Kind,
                Parent = parent,
                Index = card.Index,
                Summary = DodaluBoardRules.IsBucket(card) ? null : card.Summary,
                Tags = card.Tags?.ToList() ?? [],
                BackingDoc = null,
                Attachments = null
            });
        }

        content.Cards = cards;
        content.NextCardNumber = next;
        return content;
    }

    private static DodaluContent CloneContentForNewBoard(
        DodaluContent template,
        string projectId,
        string displayName)
    {
        var content = new DodaluContent
        {
            Comment = template.Comment,
            SchemaVersion = DodaluContent.CurrentSchemaVersion,
            ProjectId = projectId,
            DisplayName = displayName.Trim(),
            CreatedUtc = DateTimeOffset.UtcNow,
            SpecDocumentsDirectory = template.SpecDocumentsDirectory,
            UseCardArchive = template.UseCardArchive,
            UseEffort = template.UseEffort,
            AllowMcpEffortWrites = template.AllowMcpEffortWrites,
            EffortSuffix = template.EffortSuffix,
            Stages = template.Stages
                .Select(s => new ContentStage { Id = s.Id, Title = s.Title, Index = s.Index })
                .ToList(),
            Tags = template.Tags
                .Select(t => new ContentTag { Id = t.Id, Title = t.Title })
                .ToList(),
            Cards = [],
            NextCardNumber = 1
        };

        if (template.Cards.Count == 0)
        {
            return content;
        }

        // Remap ids again so each apply gets fresh numbers starting at 00001.
        var oldToNew = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var next = 1;
        foreach (var card in template.Cards.OrderBy(c => c.Index).ThenBy(c => c.Id))
        {
            oldToNew[card.Id] = next.ToString("D5");
            next++;
        }

        foreach (var card in template.Cards.OrderBy(c => c.Index).ThenBy(c => c.Id))
        {
            CardParent? parent = null;
            if (card.Parent is { } p)
            {
                if (string.Equals(p.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase))
                {
                    parent = CardParent.ForStage(p.Id);
                }
                else if (oldToNew.TryGetValue(p.Id, out var bucketId))
                {
                    parent = CardParent.ForBucket(bucketId);
                }
                else
                {
                    continue;
                }
            }

            content.Cards.Add(new CardRecord
            {
                Id = oldToNew[card.Id],
                Title = card.Title,
                Kind = card.Kind,
                Parent = parent,
                Index = card.Index,
                Summary = card.Summary,
                Tags = card.Tags?.ToList() ?? [],
                BackingDoc = null,
                Attachments = null
            });
        }

        content.NextCardNumber = next;
        return content;
    }

    private async Task<string?> CopyWallpaperAsync(
        string templateDir,
        DodaluLook look,
        string? sourceWallpaperAbsolutePath,
        CancellationToken cancellationToken)
    {
        var wallpaper = look.Appearance.WallpaperFile?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(wallpaper)
            || string.Equals(wallpaper, BoardAppearance.DefaultWallpaperFile, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string? source = null;
        if (!string.IsNullOrWhiteSpace(sourceWallpaperAbsolutePath)
            && File.Exists(sourceWallpaperAbsolutePath))
        {
            source = sourceWallpaperAbsolutePath;
        }
        else if (Path.IsPathRooted(wallpaper) && File.Exists(wallpaper))
        {
            source = wallpaper;
        }
        else
        {
            var underWallpapers = Path.Combine(DodaluLocalState.WallpapersDirectory, wallpaper);
            if (File.Exists(underWallpapers))
            {
                source = underWallpapers;
            }
        }

        if (source is null)
        {
            look.Appearance.WallpaperFile = BoardAppearance.DefaultWallpaperFile;
            return null;
        }

        var ext = Path.GetExtension(source);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = ".png";
        }

        var fileName = "wallpaper" + ext.ToLowerInvariant();
        var dest = Path.Combine(templateDir, fileName);
        await using (var input = File.OpenRead(source))
        await using (var output = File.Create(dest))
        {
            await input.CopyToAsync(output, cancellationToken);
        }

        look.Appearance.WallpaperFile = fileName;
        return fileName;
    }

    private string MakeUniqueTemplateId(string name)
    {
        var slug = DodaluLocalState.SanitizeProjectId(name);
        if (string.IsNullOrWhiteSpace(slug))
        {
            slug = "template";
        }

        var id = slug;
        var n = 2;
        while (Directory.Exists(Path.Combine(_templatesRoot, id)))
        {
            id = $"{slug}-{n}";
            n++;
        }

        return id;
    }

    private string ResolveTemplateDirectory(string templateId)
    {
        var id = DodaluLocalState.SanitizeProjectId(templateId);
        var dir = Path.Combine(_templatesRoot, id);
        if (!Directory.Exists(dir))
        {
            throw new InvalidOperationException($"Template '{templateId}' was not found.");
        }

        return dir;
    }

    private async Task<BoardTemplateMetadata?> TryReadMetadataAsync(
        string directory,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, MetadataFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var text = await File.ReadAllTextAsync(path, cancellationToken);
            return JsonSerializer.Deserialize<BoardTemplateMetadata>(text, _json);
        }
        catch
        {
            return null;
        }
    }
}
