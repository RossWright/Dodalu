namespace RossWright.Dodalu.Core.Models;

/// <summary>
/// The opt-in-share cosmetic layer for a board: colors, wallpaper, cosmetic display
/// flags, and <see cref="SummaryDisplayLength"/>. Runtime authority is project-root
/// <c>dodalu.ui.json</c> beside <c>dodalu.json</c>. Publishing shared look may also
/// write a <c>dodalu.wp.*</c> sidecar. Look changes share the window undo history.
/// Undoing a wallpaper choice restores the file name only; the library image stays.
/// </summary>
public sealed class DodaluLook
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Matches the owning board's <see cref="DodaluContent.ProjectId"/>.</summary>
    public string ProjectId { get; set; } = "";

    public BoardAppearance Appearance { get; set; } = BoardAppearance.CreateDefault();

    /// <summary>Max plain-text characters of the summary shown on card faces.</summary>
    public int SummaryDisplayLength { get; set; } = DodaluState.DefaultSummaryDisplayLength;

    public LookFeatures Features { get; set; } = LookFeatures.CreateDefault();

    public List<StageLook> Stages { get; set; } = [];
    public List<TagLook> Tags { get; set; } = [];

    /// <summary>
    /// Project chrome theme (system/light/dark) — a look concern, not shell/content.
    /// Stored as a plain string here (Core has no UI theme enum); the App layer
    /// normalizes it via <c>ProjectThemeModes</c>.
    /// </summary>
    public string ThemeMode { get; set; } = "system";

    /// <summary>
    /// When true, a newer/different project <c>dodalu.ui.json</c> seed prompts
    /// "Update?" on open. When false, seeds are ignored until the user opts back in.
    /// First open with no AppData look still adopts a present seed (and turns this on);
    /// uncheck later to diverge from the shared look.
    /// </summary>
    public bool UseSharedLook { get; set; }

    /// <summary>Hash of the seed this AppData shadow last adopted (skip re-prompting the same seed).</summary>
    public string? SeedHash { get; set; }

    /// <summary>When this AppData shadow was last published to / adopted from a project seed.</summary>
    public DateTimeOffset? SeedUpdatedUtc { get; set; }

    public static DodaluLook CreateDefault(string? projectId = null)
    {
        return new DodaluLook
        {
            SchemaVersion = CurrentSchemaVersion,
            ProjectId = projectId?.Trim() ?? "",
            Appearance = BoardAppearance.CreateDefault(),
            SummaryDisplayLength = DodaluState.DefaultSummaryDisplayLength,
            Features = LookFeatures.CreateDefault(),
            Stages = [],
            Tags = [],
            ThemeMode = "system",
            UseSharedLook = false
        };
    }
}

/// <summary>Stage color/width — look. Id/title/order live in <see cref="ContentStage"/>.</summary>
public sealed class StageLook
{
    public string Id { get; set; } = "";
    public string BackgroundColor { get; set; } = "#2b3340";
    public int Width { get; set; } = StageDefinition.MinWidth;
}

/// <summary>Tag color and card-face visibility — look. Id/title live in <see cref="ContentTag"/>.</summary>
public sealed class TagLook
{
    public string Id { get; set; } = "";
    public string Color { get; set; } = TagColorPalette.Default;

    /// <summary>
    /// When false, hide this tag’s chip on card faces. The tag stays on cards for
    /// filters, menus, and edit. Null / omitted means show (default).
    /// </summary>
    public bool? ShowOnCards { get; set; }
}

/// <summary>
/// Cosmetic board display flags — look. <see cref="DodaluContent.UseCardArchive"/> is the
/// one board-meaning flag and lives in content instead.
/// </summary>
public sealed class LookFeatures
{
    /// <summary>Show card numbers on card faces only. Data is kept when off.</summary>
    public bool? UseNumbers { get; set; } = true;

    /// <summary>Show tag chips on card faces. Data/edit/menus always available.</summary>
    public bool? ShowTagsOnCards { get; set; } = true;

    /// <summary>Show attachment count under the card summary. Default on.</summary>
    public bool? ShowAttachmentCount { get; set; } = true;

    /// <summary>
    /// Legacy boolean confirm. Prefer <see cref="ConfirmAttachmentCopyOverMb"/>.
    /// </summary>
    public bool? ConfirmAttachmentCopies { get; set; } = true;

    /// <summary>
    /// Confirm before copying attachment files when total size ≥ this many MB. Default 25.
    /// </summary>
    public double? ConfirmAttachmentCopyOverMb { get; set; } = 25;

    /// <summary>Show the tag filter button on stage headers.</summary>
    public bool? ShowTagFilters { get; set; } = true;

    /// <summary>Show the board-wide tag filter button in the header.</summary>
    public bool? ShowBoardTagFilter { get; set; } = true;

    /// <summary>Show spec document icons on card faces. Edit/View Spec always available.</summary>
    public bool? UseSpecs { get; set; } = true;

    /// <summary>
    /// Legacy combined flag. Prefer <see cref="ShowStageCardCounts"/> /
    /// <see cref="ShowBucketCardCounts"/>. Kept for older JSON; normalize migrates it.
    /// </summary>
    public bool? ShowStageBucketCardCounts { get; set; }

    /// <summary>Show card-count bubbles on stage headers. Default on.</summary>
    public bool? ShowStageCardCounts { get; set; } = true;

    /// <summary>Show card-count bubbles on buckets. Default on.</summary>
    public bool? ShowBucketCardCounts { get; set; } = true;

    /// <summary>Show move-all / archive-or-delete-all icons on stage headers.</summary>
    public bool? UseColumnHeaderCardOps { get; set; } = true;

    /// <summary>
    /// When true, stage title sits alone above the metrics/actions row. When false,
    /// header action buttons share the title row (title truncates). Default on.
    /// </summary>
    public bool? StageTitleOnOwnRow { get; set; } = true;

    /// <summary>
    /// When true, center the stage title in the column. Count bubbles stay top-left.
    /// Default off.
    /// </summary>
    public bool? CenterStageTitles { get; set; }

    /// <summary>
    /// When true (and effort is on), hide effort bubbles with no estimate/work. Default off.
    /// Look — presentation only.
    /// </summary>
    public bool? HideEmptyEffortBubbles { get; set; }

    /// <summary>
    /// When true (and effort is on), show remaining effort. Default on. Look.
    /// </summary>
    public bool? ShowRemainingEffort { get; set; }

    /// <summary>
    /// When true (and effort is on), show spent effort. Default off. Look.
    /// </summary>
    public bool? ShowSpentEffort { get; set; }

    /// <summary>Show the project folder path under the board title. Folder boards only.</summary>
    public bool? ShowProjectPath { get; set; } = true;

    /// <summary>Show header Undo/Redo buttons. Keyboard shortcuts stay available when off.</summary>
    public bool? ShowUndoRedo { get; set; } = true;

    /// <summary>
    /// Card search chrome. See <see cref="BoardSearchChrome"/>. Default
    /// <see cref="BoardSearchChrome.ToggleSpecs"/>.
    /// </summary>
    public string? SearchChrome { get; set; } = BoardSearchChrome.ToggleSpecs;

    /// <summary>
    /// Sticky state of the header <c>Include specs</c> switch. Ignored when
    /// <see cref="SearchChrome"/> forces specs on or off.
    /// </summary>
    public bool? SearchIncludeSpecs { get; set; }

    /// <summary>
    /// Archive chrome when card archive is on. See <see cref="BoardArchiveChrome"/>.
    /// Default <see cref="BoardArchiveChrome.Column"/>.
    /// </summary>
    public string? ArchiveChrome { get; set; } = BoardArchiveChrome.Column;

    /// <summary>
    /// Cover image placement on work cards. See <see cref="BoardCoverImagePosition"/>.
    /// </summary>
    public string? CoverImagePosition { get; set; } = BoardCoverImagePosition.BetweenTitleAndSummary;

    public static LookFeatures CreateDefault()
    {
        return new LookFeatures
        {
            UseNumbers = true,
            ShowTagsOnCards = true,
            ShowAttachmentCount = true,
            ConfirmAttachmentCopies = true,
            ConfirmAttachmentCopyOverMb = 25,
            ShowTagFilters = true,
            ShowBoardTagFilter = true,
            UseSpecs = true,
            ShowStageCardCounts = true,
            ShowBucketCardCounts = true,
            UseColumnHeaderCardOps = true,
            StageTitleOnOwnRow = true,
            CenterStageTitles = false,
            HideEmptyEffortBubbles = false,
            ShowRemainingEffort = true,
            ShowSpentEffort = false,
            ShowProjectPath = true,
            ShowUndoRedo = true,
            SearchChrome = BoardSearchChrome.ToggleSpecs,
            SearchIncludeSpecs = false,
            ArchiveChrome = BoardArchiveChrome.Column,
            CoverImagePosition = BoardCoverImagePosition.BetweenTitleAndSummary
        };
    }
}
