using System.Text.Json.Serialization;

namespace RossWright.Dodalu.Core.Models;

/// <summary>
/// Metadata for a saved board template under
/// <c>%LocalAppData%/Dodalu/templates/&lt;id&gt;/template.json</c>.
/// </summary>
public sealed class BoardTemplateMetadata
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Folder name under the templates directory.</summary>
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public DateTimeOffset CreatedUtc { get; set; }

    public DateTimeOffset UpdatedUtc { get; set; }

    public bool HasStructure { get; set; }

    public bool HasLook { get; set; }

    /// <summary>Structure slice includes starter cards (titles/summaries/tags only).</summary>
    public bool HasStarterCards { get; set; }

    /// <summary>Optional wallpaper file name inside the template folder.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WallpaperFileName { get; set; }

    /// <summary>Shipped with Dodalu; cannot be deleted from the Themes library.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsBuiltIn { get; set; }
}

/// <summary>Which slices to capture when saving a board as a template.</summary>
public sealed class BoardTemplateSaveOptions
{
    public string Name { get; set; } = "";

    public bool IncludeStructure { get; set; } = true;

    /// <summary>Requires <see cref="IncludeStructure"/>.</summary>
    public bool IncludeStarterCards { get; set; }

    public bool IncludeLook { get; set; } = true;
}

/// <summary>Listed template for pickers.</summary>
public sealed record BoardTemplateInfo(
    string Id,
    string Name,
    bool HasStructure,
    bool HasLook,
    bool HasStarterCards,
    string DirectoryPath,
    bool IsBuiltIn = false);

/// <summary>Optional feature overrides applied when creating a board from templates.</summary>
public sealed class BoardTemplateCreateOverrides
{
    public bool? UseCardArchive { get; set; }
    public bool? UseEffort { get; set; }
    public bool? AllowMcpEffortWrites { get; set; }
    public bool? UseNumbers { get; set; }
    public bool? ShowTagsOnCards { get; set; }
    public bool? ShowAttachmentCount { get; set; }
    public bool? ConfirmAttachmentCopies { get; set; }
    public double? ConfirmAttachmentCopyOverMb { get; set; }
    public bool? UseSpecs { get; set; }
    public bool? ShowTagFilters { get; set; }
    public bool? ShowBoardTagFilter { get; set; }
    public bool? ShowStageCardCounts { get; set; }
    public bool? ShowBucketCardCounts { get; set; }
    public bool? UseColumnHeaderCardOps { get; set; }
    public bool? StageTitleOnOwnRow { get; set; }
    public bool? CenterStageTitles { get; set; }
    public bool? HideEmptyEffortBubbles { get; set; }
    public bool? ShowRemainingEffort { get; set; }
    public bool? ShowSpentEffort { get; set; }
    public bool? ShowProjectPath { get; set; }
    public bool? ShowUndoRedo { get; set; }
    public string? SearchChrome { get; set; }
    public string? ArchiveChrome { get; set; }

    public void ApplyTo(DodaluState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (UseCardArchive is { } archive)
        {
            state.Features.UseCardArchive = archive;
        }

        if (UseEffort is { } effort)
        {
            state.Features.UseEffort = effort;
        }

        if (AllowMcpEffortWrites is { } mcp)
        {
            state.Features.AllowMcpEffortWrites = mcp;
        }

        if (UseNumbers is { } numbers)
        {
            state.Features.UseNumbers = numbers;
        }

        if (ShowTagsOnCards is { } tags)
        {
            state.Features.ShowTagsOnCards = tags;
        }

        if (ShowAttachmentCount is { } attachments)
        {
            state.Features.ShowAttachmentCount = attachments;
        }

        if (ConfirmAttachmentCopies is { } confirm)
        {
            state.Features.ConfirmAttachmentCopies = confirm;
        }

        if (ConfirmAttachmentCopyOverMb is { } overMb)
        {
            state.Features.ConfirmAttachmentCopyOverMb = overMb;
        }

        if (UseSpecs is { } specs)
        {
            state.Features.UseSpecs = specs;
        }

        if (ShowTagFilters is { } filters)
        {
            state.Features.ShowTagFilters = filters;
        }

        if (ShowBoardTagFilter is { } boardFilter)
        {
            state.Features.ShowBoardTagFilter = boardFilter;
        }

        if (ShowStageCardCounts is { } stageCounts)
        {
            state.Features.ShowStageCardCounts = stageCounts;
        }

        if (ShowBucketCardCounts is { } bucketCounts)
        {
            state.Features.ShowBucketCardCounts = bucketCounts;
        }

        if (UseColumnHeaderCardOps is { } ops)
        {
            state.Features.UseColumnHeaderCardOps = ops;
        }

        if (StageTitleOnOwnRow is { } ownRow)
        {
            state.Features.StageTitleOnOwnRow = ownRow;
        }

        if (CenterStageTitles is { } centerTitles)
        {
            state.Features.CenterStageTitles = centerTitles;
        }

        if (HideEmptyEffortBubbles is { } hide)
        {
            state.Features.HideEmptyEffortBubbles = hide;
        }

        if (ShowRemainingEffort is { } remaining)
        {
            state.Features.ShowRemainingEffort = remaining;
        }

        if (ShowSpentEffort is { } spent)
        {
            state.Features.ShowSpentEffort = spent;
        }

        if (ShowProjectPath is { } projectPath)
        {
            state.Features.ShowProjectPath = projectPath;
        }

        if (ShowUndoRedo is { } undoRedo)
        {
            state.Features.ShowUndoRedo = undoRedo;
        }

        if (!string.IsNullOrWhiteSpace(SearchChrome))
        {
            state.Features.SearchChrome = BoardSearchChrome.Normalize(SearchChrome);
        }

        if (!string.IsNullOrWhiteSpace(ArchiveChrome))
        {
            state.Features.ArchiveChrome = BoardArchiveChrome.Normalize(ArchiveChrome);
        }
    }
}
