namespace RossWright.Dodalu.Core.Models;

/// <summary>
/// The always-shareable, undoable working document for a board — the project-root
/// <c>dodalu.json</c>. Holds stage/tag identity and order, cards, and board-meaning
/// policy (<see cref="UseCardArchive"/>). Never holds colors, wallpaper, cosmetic
/// display flags, theme, or shell (see <see cref="DodaluLook"/> and
/// <c>shell.json</c> for those).
/// </summary>
public sealed class DodaluContent
{
    public const int CurrentSchemaVersion = 7;

    public StateComment Comment { get; set; } = StateComment.CreateDefault();
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>
    /// Stable id for this board, minted once.
    /// </summary>
    public string ProjectId { get; set; } = "";

    /// <summary>Board title shown in the app chrome and Boards catalog.</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>When the board was first created (UTC).</summary>
    public DateTimeOffset CreatedUtc { get; set; }

    /// <summary>
    /// Project-relative folder where newly created card spec Markdown files are written.
    /// </summary>
    public string SpecDocumentsDirectory { get; set; } = DodaluState.DefaultSpecDocumentsDirectory;

    /// <summary>
    /// When true, card remove soft-archives (<see cref="CardRecord.IsArchived"/>).
    /// When false, card remove permanently deletes. This changes board *meaning*
    /// (what "removed" means), so — unlike the rest of <see cref="BoardFeatures"/> —
    /// it lives in content, not look. Null/omitted JSON defaults to true after normalize.
    /// </summary>
    public bool? UseCardArchive { get; set; } = true;

    /// <summary>When true, show effort tracking UI. Default off.</summary>
    public bool? UseEffort { get; set; }

    /// <summary>
    /// When true, MCP may mutate effort/work. Default off. Independent of <see cref="UseEffort"/>.
    /// </summary>
    public bool? AllowMcpEffortWrites { get; set; }

    /// <summary>
    /// Legacy content fields (schema ≤7). Prefer <see cref="LookFeatures"/>; kept for
    /// one-shot migrate-on-load. Never written by <see cref="DodaluBoardComposition.Split"/>.
    /// </summary>
    public bool? HideEmptyEffortBubbles { get; set; }

    /// <summary>Legacy — see <see cref="HideEmptyEffortBubbles"/>.</summary>
    public bool? ShowRemainingEffort { get; set; }

    /// <summary>Legacy — see <see cref="HideEmptyEffortBubbles"/>.</summary>
    public bool? ShowSpentEffort { get; set; }

    /// <summary>Optional suffix shown after effort numbers (e.g. pts, hrs).</summary>
    public string EffortSuffix { get; set; } = "pts";

    public List<ContentStage> Stages { get; set; } = [];
    public List<ContentTag> Tags { get; set; } = [];
    public List<CardRecord> Cards { get; set; } = [];

    /// <summary>
    /// Next numeric card id to assign (<see cref="CardIds"/>). Advanced atomically with each create.
    /// </summary>
    public int NextCardNumber { get; set; } = 1;

    public static DodaluContent CreateDefault(string? projectId = null)
    {
        return new DodaluContent
        {
            Comment = StateComment.CreateDefault(),
            SchemaVersion = CurrentSchemaVersion,
            ProjectId = projectId?.Trim() ?? "",
            DisplayName = "",
            CreatedUtc = default,
            SpecDocumentsDirectory = DodaluState.DefaultSpecDocumentsDirectory,
            UseCardArchive = true,
            UseEffort = false,
            AllowMcpEffortWrites = false,
            EffortSuffix = "pts",
            NextCardNumber = 1,
            Stages =
            [
                new ContentStage { Id = "to-do", Title = "To Do", Index = 10 },
                new ContentStage { Id = "doing", Title = "Doing", Index = 20 },
                new ContentStage { Id = "done", Title = "Done", Index = 30 }
            ],
            Tags = [],
            Cards = []
        };
    }
}

/// <summary>Stage identity/order — content. Color/width live in <see cref="StageLook"/>.</summary>
public sealed class ContentStage
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public int Index { get; set; }
}

/// <summary>Tag identity — content. Color lives in <see cref="TagLook"/>.</summary>
public sealed class ContentTag
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
}
