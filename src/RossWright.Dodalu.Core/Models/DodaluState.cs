namespace RossWright.Dodalu.Core.Models;

public sealed class DodaluState
{
    public const int CurrentSchemaVersion = 5;
    public const int MaxTitleLength = 80;
    /// <summary>Default max plain-text characters shown on the board card face.</summary>
    public const int DefaultSummaryDisplayLength = 160;
    public const int MinSummaryDisplayLength = 20;
    public const int MaxSummaryDisplayLength = 2000;
    public const string DefaultSpecDocumentsDirectory = "docs/dodalu/cards";
    public const int MaxTagTitleLength = 24;
    public const int MaxTagsPerCard = 12;

    public StateComment Comment { get; set; } = StateComment.CreateDefault();
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>
    /// Stable project id from <see cref="DodaluContent.ProjectId"/>.
    /// </summary>
    public string ProjectId { get; set; } = "";

    /// <summary>Board title from content (<see cref="DodaluContent.DisplayName"/>).</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>Board creation time from content (<see cref="DodaluContent.CreatedUtc"/>).</summary>
    public DateTimeOffset CreatedUtc { get; set; }

    public BoardAppearance Appearance { get; set; } = BoardAppearance.CreateDefault();
    public BoardFeatures Features { get; set; } = BoardFeatures.CreateDefault();

    /// <summary>
    /// Look-file bookkeeping. Kept on the runtime board so a save round-trip does not
    /// drop theme, shared-look, or seed fields and look like a change.
    /// </summary>
    public string ThemeMode { get; set; } = "system";

    public bool UseSharedLook { get; set; }

    public string? SeedHash { get; set; }

    public DateTimeOffset? SeedUpdatedUtc { get; set; }

    /// <summary>
    /// Project-relative folder where newly created card spec Markdown files are written.
    /// </summary>
    public string SpecDocumentsDirectory { get; set; } = DefaultSpecDocumentsDirectory;

    /// <summary>Optional suffix shown after effort numbers (e.g. pts, hrs). Content.</summary>
    public string EffortSuffix { get; set; } = "pts";

    /// <summary>
    /// Max plain-text characters of the summary shown on card faces (stored summary is unbounded).
    /// </summary>
    public int SummaryDisplayLength { get; set; } = DefaultSummaryDisplayLength;

    public List<StageDefinition> Stages { get; set; } = [];
    public List<TagDefinition> Tags { get; set; } = [];
    public List<CardRecord> Cards { get; set; } = [];

    /// <summary>
    /// Next numeric card id to assign (<see cref="CardIds"/>). Advanced atomically with each create.
    /// </summary>
    public int NextCardNumber { get; set; } = 1;

    public static DodaluState CreateDefault()
    {
        return new DodaluState
        {
            Comment = StateComment.CreateDefault(),
            SchemaVersion = CurrentSchemaVersion,
            Appearance = BoardAppearance.CreateDefault(),
            Features = BoardFeatures.CreateDefault(),
            NextCardNumber = 1,
            Stages =
            [
                new StageDefinition { Id = "to-do", Title = "To Do", Index = 10, BackgroundColor = "#2b3340" },
                new StageDefinition { Id = "doing", Title = "Doing", Index = 20, BackgroundColor = "#314235" },
                new StageDefinition { Id = "done", Title = "Done", Index = 30, BackgroundColor = "#3a3140" }
            ],
            Tags = []
        };
    }
}

public sealed class BoardFeatures
{
    /// <summary>
    /// When true, card remove soft-archives (<see cref="CardRecord.IsArchived"/>).
    /// When false, card remove permanently deletes.
    /// Null / omitted JSON defaults to true after normalize.
    /// </summary>
    public bool? UseCardArchive { get; set; } = true;

    /// <summary>Show card numbers on card faces only. Data is kept when off.</summary>
    public bool? UseNumbers { get; set; } = true;

    /// <summary>Show tag chips on card faces. Data/edit/menus always available.</summary>
    public bool? ShowTagsOnCards { get; set; }

    /// <summary>Show attachment count under the card summary. Default on.</summary>
    public bool? ShowAttachmentCount { get; set; }

    /// <summary>
    /// Legacy: when false, never confirm attachment copies. Prefer
    /// <see cref="ConfirmAttachmentCopyOverMb"/>. Kept for older JSON.
    /// </summary>
    public bool? ConfirmAttachmentCopies { get; set; }

    /// <summary>
    /// Confirm before copying attachment files when total copy size is at or above
    /// this many megabytes. Default 25. Set very high to effectively never prompt.
    /// </summary>
    public double? ConfirmAttachmentCopyOverMb { get; set; }

    /// <summary>Show the tag filter button on stage headers.</summary>
    public bool? ShowTagFilters { get; set; }

    /// <summary>
    /// Show the board-wide tag filter button in the header. Older boards only had
    /// <see cref="ShowTagFilters"/>; normalization seeds this from it.
    /// </summary>
    public bool? ShowBoardTagFilter { get; set; }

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

    /// <summary>
    /// Show move-all / archive-or-delete-all icons on stage headers.
    /// Stage context menu keeps those actions when this is off.
    /// </summary>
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

    /// <summary>When true, show effort tracking UI. Default off (null/false).</summary>
    public bool? UseEffort { get; set; }

    /// <summary>When true, MCP may mutate effort/work. Default off.</summary>
    public bool? AllowMcpEffortWrites { get; set; }

    /// <summary>
    /// When true, hide effort bubbles where no estimate/work is set. Default off.
    /// </summary>
    public bool? HideEmptyEffortBubbles { get; set; }

    /// <summary>
    /// When true (and effort is on), show remaining effort. Default on.
    /// </summary>
    public bool? ShowRemainingEffort { get; set; }

    /// <summary>
    /// When true (and effort is on), show spent effort. Default off.
    /// </summary>
    public bool? ShowSpentEffort { get; set; }

    /// <summary>Show the project folder path under the board title. Folder boards only.</summary>
    public bool? ShowProjectPath { get; set; } = true;

    /// <summary>Show header Undo/Redo buttons. Keyboard shortcuts stay available when off.</summary>
    public bool? ShowUndoRedo { get; set; } = true;

    /// <summary>
    /// Card search chrome: <see cref="BoardSearchChrome.ToggleSpecs"/> (default),
    /// <see cref="BoardSearchChrome.Hidden"/>, <see cref="BoardSearchChrome.AlwaysIncludeSpecs"/>,
    /// or <see cref="BoardSearchChrome.NeverIncludeSpecs"/>.
    /// </summary>
    public string? SearchChrome { get; set; } = BoardSearchChrome.ToggleSpecs;

    /// <summary>
    /// Last state of the header <c>Include specs</c> switch, so the choice sticks across
    /// runs. Ignored when <see cref="SearchChrome"/> forces specs on or off.
    /// </summary>
    public bool? SearchIncludeSpecs { get; set; }

    /// <summary>
    /// Archive chrome when card archive is on: <see cref="BoardArchiveChrome.Column"/> (default),
    /// <see cref="BoardArchiveChrome.Icon"/>, or <see cref="BoardArchiveChrome.Hidden"/>.
    /// </summary>
    public string? ArchiveChrome { get; set; } = BoardArchiveChrome.Column;

    /// <summary>
    /// Where the pinned cover image appears on work cards. See <see cref="BoardCoverImagePosition"/>.
    /// Default <see cref="BoardCoverImagePosition.BetweenTitleAndSummary"/>.
    /// </summary>
    public string? CoverImagePosition { get; set; } = BoardCoverImagePosition.BetweenTitleAndSummary;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesCardArchive => UseCardArchive != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesNumbers => UseNumbers != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsTagsOnCards => ShowTagsOnCards != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsAttachmentCount => ShowAttachmentCount != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ConfirmsAttachmentCopies => ConfirmAttachmentCopies != false;

    /// <summary>Megabytes threshold for attachment copy confirmation (default 25).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public double AttachmentCopyConfirmThresholdMb =>
        ConfirmAttachmentCopyOverMb ?? (ConfirmAttachmentCopies == false ? double.MaxValue : 25);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsStageTagFilters => ShowTagFilters != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsBoardTagFilter => ShowBoardTagFilter != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesSpecs => UseSpecs != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsStageBucketCardCounts => ShowsStageCardCounts && ShowsBucketCardCounts;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsStageCardCounts => ShowStageCardCounts != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsBucketCardCounts => ShowBucketCardCounts != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesColumnHeaderCardOps => UseColumnHeaderCardOps != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool PutsStageTitleOnOwnRow => StageTitleOnOwnRow != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool CentersStageTitles => CenterStageTitles == true;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesEffort => UseEffort == true;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool AllowsMcpEffortWrites => AllowMcpEffortWrites == true;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HidesEmptyEffortBubbles => HideEmptyEffortBubbles == true;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsRemainingEffort => ShowRemainingEffort != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsSpentEffort => ShowSpentEffort == true;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsProjectPath => ShowProjectPath != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsUndoRedo => ShowUndoRedo != false;

    [System.Text.Json.Serialization.JsonIgnore]
    public string SearchChromeMode => BoardSearchChrome.Normalize(SearchChrome);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsCardSearch => SearchChromeMode != BoardSearchChrome.Hidden;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsSearchIncludeSpecsToggle => SearchChromeMode == BoardSearchChrome.ToggleSpecs;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool? ForcedSearchIncludeSpecs => SearchChromeMode switch
    {
        BoardSearchChrome.AlwaysIncludeSpecs => true,
        BoardSearchChrome.NeverIncludeSpecs => false,
        _ => null
    };

    /// <summary>Whether a card search should scan spec Markdown right now.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SearchesSpecs => ForcedSearchIncludeSpecs ?? SearchIncludeSpecs == true;

    [System.Text.Json.Serialization.JsonIgnore]
    public string ArchiveChromeMode => BoardArchiveChrome.Normalize(ArchiveChrome);

    [System.Text.Json.Serialization.JsonIgnore]
    public string CoverImagePositionMode => BoardCoverImagePosition.Normalize(CoverImagePosition);

    public static BoardFeatures CreateDefault()
    {
        return new BoardFeatures
        {
            UseCardArchive = true,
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
            UseEffort = false,
            AllowMcpEffortWrites = false,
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

    public BoardFeatures Clone()
    {
        return new BoardFeatures
        {
            UseCardArchive = UseCardArchive,
            UseNumbers = UseNumbers,
            ShowTagsOnCards = ShowTagsOnCards,
            ShowAttachmentCount = ShowAttachmentCount,
            ConfirmAttachmentCopies = ConfirmAttachmentCopies,
            ConfirmAttachmentCopyOverMb = ConfirmAttachmentCopyOverMb,
            ShowTagFilters = ShowTagFilters,
            ShowBoardTagFilter = ShowBoardTagFilter,
            UseSpecs = UseSpecs,
            ShowStageBucketCardCounts = ShowStageBucketCardCounts,
            ShowStageCardCounts = ShowStageCardCounts,
            ShowBucketCardCounts = ShowBucketCardCounts,
            UseColumnHeaderCardOps = UseColumnHeaderCardOps,
            StageTitleOnOwnRow = StageTitleOnOwnRow,
            CenterStageTitles = CenterStageTitles,
            UseEffort = UseEffort,
            AllowMcpEffortWrites = AllowMcpEffortWrites,
            HideEmptyEffortBubbles = HideEmptyEffortBubbles,
            ShowRemainingEffort = ShowRemainingEffort,
            ShowSpentEffort = ShowSpentEffort,
            ShowProjectPath = ShowProjectPath,
            ShowUndoRedo = ShowUndoRedo,
            SearchChrome = SearchChrome,
            SearchIncludeSpecs = SearchIncludeSpecs,
            ArchiveChrome = ArchiveChrome,
            CoverImagePosition = CoverImagePosition
        };
    }
}

public sealed class BoardAppearance
{
    public const string DefaultWallpaperFile = "bg_tile.png";
    public const double DefaultColumnOpacity = 0.8;
    /// <summary>Brand yellow (<c>#fec33d</c>) used for selected-card border or fill.</summary>
    public const string DefaultSelectionColor = "#fec33d";
    public const string DefaultBackgroundColorDark = "#1b1f24";
    public const string DefaultBackgroundColorLight = "#f5f7fa";
    public const string DefaultBucketColorDark = "#14191f";
    public const string DefaultBucketColorLight = "#e8edf3";
    public const string DefaultCardBackgroundDark = "#1c2128";
    public const string DefaultCardBackgroundLight = "#ffffff";
    public const string DefaultCardForegroundDark = "#f7f9fc";
    public const string DefaultCardForegroundLight = "#18202b";

    public string BackgroundColor { get; set; } = DefaultBackgroundColorDark;
    public string CardBackgroundColor { get; set; } = "";
    public string CardForegroundColor { get; set; } = "";
    /// <summary>
    /// Selected-card chrome. When <see cref="ChangeSelectedCardColors"/> is false this is
    /// the border; when true it is the fill.
    /// </summary>
    public string SelectionColor { get; set; } = DefaultSelectionColor;
    public string SelectionForegroundColor { get; set; } = "";
    /// <summary>
    /// When true, selected cards use selection background and foreground colors.
    /// When false, selected cards keep their card colors and use a selection border.
    /// </summary>
    public bool ChangeSelectedCardColors { get; set; }
    /// <summary>Open-bucket pane / column background. Empty = theme default.</summary>
    public string BucketColor { get; set; } = "";
    /// <summary>Open-bucket pane title/chrome foreground. Empty = theme default.</summary>
    public string BucketForegroundColor { get; set; } = "";
    /// <summary>Closed bucket-card face background. Empty falls back to open-bucket then card.</summary>
    public string BucketCardColor { get; set; } = "";
    /// <summary>Closed bucket-card title/ink. Empty falls back to open-bucket then card.</summary>
    public string BucketCardForegroundColor { get; set; } = "";
    public string? WallpaperFile { get; set; }
    public string WallpaperMode { get; set; } = WallpaperModes.Fit;

    /// <summary>Column background opacity from 0.0 (transparent) to 1.0 (opaque).</summary>
    public double ColumnOpacity { get; set; } = 1.0;

    public static BoardAppearance CreateDefault()
    {
        return new BoardAppearance
        {
            WallpaperFile = DefaultWallpaperFile,
            WallpaperMode = WallpaperModes.Tile,
            ColumnOpacity = DefaultColumnOpacity,
            SelectionColor = DefaultSelectionColor
        };
    }

    public BoardAppearance Clone()
    {
        return new BoardAppearance
        {
            BackgroundColor = BackgroundColor,
            CardBackgroundColor = CardBackgroundColor,
            CardForegroundColor = CardForegroundColor,
            SelectionColor = SelectionColor,
            SelectionForegroundColor = SelectionForegroundColor,
            ChangeSelectedCardColors = ChangeSelectedCardColors,
            BucketColor = BucketColor,
            BucketForegroundColor = BucketForegroundColor,
            BucketCardColor = BucketCardColor,
            BucketCardForegroundColor = BucketCardForegroundColor,
            WallpaperFile = WallpaperFile,
            WallpaperMode = WallpaperMode,
            ColumnOpacity = ColumnOpacity
        };
    }

    public static double NormalizeColumnOpacity(double? opacity)
    {
        if (opacity is null || double.IsNaN(opacity.Value) || double.IsInfinity(opacity.Value))
        {
            return 1.0;
        }

        return Math.Clamp(opacity.Value, 0.0, 1.0);
    }
}

public static class WallpaperModes
{
    public const string Tile = "tile";
    public const string Center = "center";
    public const string Fit = "fit";
    public const string Zoom = "zoom";
    public const string Stretch = "stretch";

    public static readonly string[] All =
    [
        Tile,
        Center,
        Fit,
        Zoom,
        Stretch
    ];

    public static bool IsValid(string? mode)
    {
        return !string.IsNullOrWhiteSpace(mode)
            && All.Contains(mode.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    public static string Normalize(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return Fit;
        }

        var match = All.FirstOrDefault(candidate =>
            string.Equals(candidate, mode.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? Fit;
    }
}

/// <summary>How the card search box and Include-specs switch appear in the board header.</summary>
public static class BoardSearchChrome
{
    public const string ToggleSpecs = "toggleSpecs";
    public const string Hidden = "hidden";
    public const string AlwaysIncludeSpecs = "alwaysIncludeSpecs";
    public const string NeverIncludeSpecs = "neverIncludeSpecs";

    /// <summary>Settings order: the three visible modes first, then hidden.</summary>
    public static readonly string[] All =
    [
        ToggleSpecs,
        AlwaysIncludeSpecs,
        NeverIncludeSpecs,
        Hidden
    ];

    public static string Normalize(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return ToggleSpecs;
        }

        var match = All.FirstOrDefault(candidate =>
            string.Equals(candidate, mode.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? ToggleSpecs;
    }
}

/// <summary>How archive appears on the board when card archive is enabled.</summary>
public static class BoardArchiveChrome
{
    public const string Column = "column";
    public const string Icon = "icon";
    public const string Hidden = "hidden";

    public static readonly string[] All =
    [
        Column,
        Icon,
        Hidden
    ];

    public static string Normalize(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return Column;
        }

        var match = All.FirstOrDefault(candidate =>
            string.Equals(candidate, mode.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? Column;
    }
}

/// <summary>Vertical placement of the pinned cover image on work card faces.</summary>
public static class BoardCoverImagePosition
{
    public const string AboveTitle = "aboveTitle";
    public const string BetweenTitleAndSummary = "betweenTitleAndSummary";
    public const string BelowSummary = "belowSummary";

    public static readonly string[] All =
    [
        AboveTitle,
        BetweenTitleAndSummary,
        BelowSummary
    ];

    public static string Normalize(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return BetweenTitleAndSummary;
        }

        var match = All.FirstOrDefault(candidate =>
            string.Equals(candidate, mode.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? BetweenTitleAndSummary;
    }
}

public sealed class StateComment
{
    public string WhatThisIs { get; set; } = "";
    public string HowDodaluUsesIt { get; set; } = "";
    public string CardStorage { get; set; } = "";
    public Dictionary<string, string> CardRecordFields { get; set; } = [];

    public static StateComment CreateDefault()
    {
        return new StateComment
        {
            WhatThisIs = "Dodalu board live state for this project. Dodalu owns this file and renders the kanban board from it.",
            HowDodaluUsesIt = "Dodalu reads stages, cards, tags, and board appearance from this JSON file, watches it for changes, and may rewrite it to keep the schema comment and required defaults current.",
            CardStorage = "Cards live in the top-level cards array. Each item is a card or a bucket with exactly one parent (a stage or a bucket). New items need a unique numeric id (00001), title, kind, parent, and order among siblings. Cards may have summary and backingDoc. Buckets contain cards (never buckets). Optional tags[] references tags[].id. Optional isArchived hides the item from normal stages (soft-archive). nextCardNumber advances with each create. features.useCardArchive controls whether remove soft-archives or permanently deletes.",
            CardRecordFields = new Dictionary<string, string>
            {
                ["id"] = "Stable numeric card id, zero-padded to at least 5 digits (00001), assigned from nextCardNumber.",
                ["title"] = $"Short card title shown on the board (max {DodaluState.MaxTitleLength} characters).",
                ["kind"] = "card (work item with summary/spec) or bucket (container that holds cards).",
                ["parent"] = "Exactly one parent: { type: stage, id } or { type: bucket, id }. Buckets parent only to stages. Cards in a bucket do not store a stage.",
                ["index"] = "Sort order among siblings that share the same parent. Lower numbers appear earlier.",
                ["summary"] = "Optional summary (Markdown supported). The board card face shows a truncated rendered preview (summaryDisplayLength). Unused on buckets.",
                ["tags"] = "Optional list of tag ids from tags[].id shown as chips on the card.",
                ["backingDoc"] = "Canonical versioned Markdown backing document, usually docs/dodalu/cards/<card-id>.md. Unused on buckets.",
                ["isArchived"] = "When true, the card is soft-archived: hidden from normal stages and shown only in Archived.",
                ["archivedAtUtc"] = "UTC timestamp set when the card was soft-archived; cleared on restore. Archived sorts newest first.",
                ["attachments"] = "Optional list of project-relative file/folder paths. In-project drops are links; outside-project drops/pastes are copied under docs/dodalu/cards/<card-id>/. Each entry has path, optional source (paste|drop|browse|link), optional addedUtc, and optional showOnFace (images only; at most one per card). Unused on buckets."
            }
        };
    }
}

public sealed class TagDefinition
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Color { get; set; } = TagColorPalette.Default;

    /// <summary>
    /// Look: when false, hide this tag’s chip on card faces. Null / omitted means show.
    /// Does not remove the tag from cards or filters.
    /// </summary>
    public bool? ShowOnCards { get; set; }

    public bool ShowsOnCards => ShowOnCards != false;
}

public sealed class StageDefinition
{
    public const int MinWidth = 1;
    public const int MaxWidth = 3;

    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public int Index { get; set; }
    public string BackgroundColor { get; set; } = "#2b3340";

    /// <summary>
    /// Column width in card stacks (1-3). Cards pack into the shortest stack.
    /// </summary>
    public int Width { get; set; } = MinWidth;
}

public static class CardKinds
{
    public const string Card = "card";
    public const string Bucket = "bucket";
}

public static class CardParentTypes
{
    public const string Stage = "stage";
    public const string Bucket = "bucket";
}

public enum BucketChildDisposition
{
    MoveToStage,
    Archive,
    Delete
}

public sealed class CardParent
{
    public string Type { get; set; } = CardParentTypes.Stage;
    public string Id { get; set; } = "";

    public static CardParent ForStage(string stageId) =>
        new() { Type = CardParentTypes.Stage, Id = stageId?.Trim() ?? "" };

    public static CardParent ForBucket(string bucketId) =>
        new() { Type = CardParentTypes.Bucket, Id = bucketId?.Trim() ?? "" };

    public CardParent Clone() => new() { Type = Type, Id = Id };

    public bool IsStage(string? stageId) =>
        string.Equals(Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Id, stageId, StringComparison.OrdinalIgnoreCase);

    public bool IsBucket(string? bucketId) =>
        string.Equals(Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Id, bucketId, StringComparison.OrdinalIgnoreCase);

    public bool EqualsParent(CardParent? other) =>
        other is not null
        && string.Equals(Type, other.Type, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Id, other.Id, StringComparison.OrdinalIgnoreCase);
}

public sealed class CardRecord
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Kind { get; set; } = CardKinds.Card;
    public CardParent? Parent { get; set; }

    /// <summary>
    /// Stage id when this item's parent is a stage. Empty for cards inside a bucket.
    /// Prefers leftover <see cref="Stage"/> before migration.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string StageId =>
        Parent is not null
        && string.Equals(Parent.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(Parent.Id)
            ? Parent.Id
            : Stage ?? "";

    /// <summary>
    /// Schema 5 leftover. Read on load, migrated to <see cref="Parent"/>, never written.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Stage { get; set; }

    public int Index { get; set; }
    public string? Summary { get; set; }
    public List<string> Tags { get; set; } = [];
    public string? BackingDoc { get; set; }

    /// <summary>
    /// Soft-archive flag. Archived cards remain in <see cref="DodaluState.Cards"/> but are
    /// hidden from normal stages until restored.
    /// </summary>
    public bool IsArchived { get; set; }

    /// <summary>
    /// When the card was soft-archived (UTC). Cleared on restore. Used to sort the
    /// Archived list (newest first). Null for legacy archived cards.
    /// </summary>
    public DateTimeOffset? ArchivedAtUtc { get; set; }

    /// <summary>
    /// Files copied into the card attachments folder. Unused on buckets.
    /// Null/omitted when empty so board JSON stays quiet.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<CardAttachment>? Attachments { get; set; }
}

public static class CardAttachmentSources
{
    public const string Paste = "paste";
    public const string Drop = "drop";
    public const string Browse = "browse";
    public const string Link = "link";
}

public sealed class CardAttachment
{
    /// <summary>Project-relative path to the copied file.</summary>
    public string Path { get; set; } = "";

    /// <summary><see cref="CardAttachmentSources"/> value, when known.</summary>
    public string? Source { get; set; }

    public DateTimeOffset? AddedUtc { get; set; }

    /// <summary>
    /// When true, this image is shown on the card face (at most one per card).
    /// Omitted/false when not pinned.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ShowOnFace { get; set; }

    public CardAttachment Clone() =>
        new()
        {
            Path = Path,
            Source = Source,
            AddedUtc = AddedUtc,
            ShowOnFace = ShowOnFace
        };
}

/// <summary>Bright swatches for tag chips; distinct from dark stage background colors.</summary>
public static class TagColorPalette
{
    public const string Default = "#64b5f6";

    public static readonly string[] Swatches =
    [
        "#ef5350", "#e57373", "#ff8a65", "#ffb74d",
        "#ffd54f", "#aed581", "#81c784", "#4db6ac",
        "#4fc3f7", "#64b5f6", "#7986cb", "#9575cd",
        "#ba68c8", "#f06292", "#a1887f", "#90a4ae"
    ];
}
