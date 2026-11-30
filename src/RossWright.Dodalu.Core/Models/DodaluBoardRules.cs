using System.Text.RegularExpressions;

namespace RossWright.Dodalu.Core.Models;

public static class DodaluBoardRules
{
    private static readonly Regex KebabId = new(
        @"^[a-z0-9]+(?:-[a-z0-9]+)*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex HexColor = new(
        @"^#(?:[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static DodaluState Normalize(DodaluState? state)
    {
        state ??= DodaluState.CreateDefault();
        state.Stages ??= [];
        state.Tags ??= [];
        state.Cards ??= [];
        state.Appearance ??= BoardAppearance.CreateDefault();
        state.Features ??= BoardFeatures.CreateDefault();
        state.ProjectId = state.ProjectId?.Trim() ?? "";
        state.SpecDocumentsDirectory = NormalizeSpecDocumentsDirectory(state.SpecDocumentsDirectory);
        state.SummaryDisplayLength = NormalizeSummaryDisplayLength(state.SummaryDisplayLength);
        // Omitted feature flags (null) default on; explicit false opts out.
        state.Features.UseCardArchive ??= true;
        state.Features.UseNumbers ??= true;
        state.Features.UseSpecs ??= true;
        state.Features.UseColumnHeaderCardOps ??= true;
        state.Features.ShowTagsOnCards ??= true;
        state.Features.ShowAttachmentCount ??= true;
        state.Features.ConfirmAttachmentCopies ??= true;
        if (state.Features.ConfirmAttachmentCopyOverMb is null)
        {
            state.Features.ConfirmAttachmentCopyOverMb =
                state.Features.ConfirmAttachmentCopies == false ? 1_000_000 : 25;
        }
        else if (state.Features.ConfirmAttachmentCopyOverMb < 0)
        {
            state.Features.ConfirmAttachmentCopyOverMb = 25;
        }

        // Boards written before the split only had the combined tag-filter flag.
        state.Features.ShowBoardTagFilter ??= state.Features.ShowTagFilters ?? true;
        state.Features.ShowTagFilters ??= true;
        // Migrate legacy combined count flag into stage/bucket-specific flags.
        if (state.Features.ShowStageCardCounts is null)
        {
            state.Features.ShowStageCardCounts = state.Features.ShowStageBucketCardCounts ?? true;
        }

        if (state.Features.ShowBucketCardCounts is null)
        {
            state.Features.ShowBucketCardCounts = state.Features.ShowStageBucketCardCounts ?? true;
        }

        state.Features.ShowStageBucketCardCounts =
            state.Features.ShowStageCardCounts != false
            && state.Features.ShowBucketCardCounts != false;
        state.Features.StageTitleOnOwnRow ??= true;
        state.Features.CenterStageTitles ??= false;
        // Effort defaults off when omitted.
        state.Features.UseEffort ??= false;
        state.Features.AllowMcpEffortWrites ??= false;
        state.Features.HideEmptyEffortBubbles ??= false;
        state.Features.ShowRemainingEffort ??= true;
        state.Features.ShowSpentEffort ??= false;
        state.Features.ShowProjectPath ??= true;
        state.Features.ShowUndoRedo ??= true;
        state.Features.SearchChrome = BoardSearchChrome.Normalize(state.Features.SearchChrome);
        state.Features.SearchIncludeSpecs ??= false;
        state.Features.ArchiveChrome = BoardArchiveChrome.Normalize(state.Features.ArchiveChrome);
        state.Features.CoverImagePosition =
            BoardCoverImagePosition.Normalize(state.Features.CoverImagePosition);
        state.EffortSuffix = state.EffortSuffix?.Trim() ?? "";
        state.SchemaVersion = DodaluState.CurrentSchemaVersion;

        if (state.Stages.Count == 0)
        {
            state.Stages = DodaluState.CreateDefault().Stages;
        }

        foreach (var stage in state.Stages)
        {
            stage.Id = NormalizeStageId(stage.Id, stage.Title);
            stage.Title = stage.Title?.Trim() ?? "";
            stage.BackgroundColor = NormalizeColor(stage.BackgroundColor, "#2b3340");
            stage.Width = NormalizeStageWidth(stage.Width);
        }

        DeduplicateStageIds(state.Stages);

        foreach (var tag in state.Tags)
        {
            tag.Id = NormalizeTagId(tag.Id, tag.Title);
            tag.Title = Truncate(tag.Title?.Trim() ?? "", DodaluState.MaxTagTitleLength);
            tag.Color = NormalizeColor(tag.Color, TagColorPalette.Default);
        }

        DeduplicateTagIds(state.Tags);

        state.Appearance.BackgroundColor = NormalizeOptionalColor(state.Appearance.BackgroundColor);
        state.Appearance.CardBackgroundColor = NormalizeOptionalColor(state.Appearance.CardBackgroundColor);
        state.Appearance.CardForegroundColor = NormalizeOptionalColor(state.Appearance.CardForegroundColor);
        state.Appearance.SelectionColor = NormalizeOptionalColor(state.Appearance.SelectionColor);
        state.Appearance.SelectionForegroundColor = NormalizeOptionalColor(
            state.Appearance.SelectionForegroundColor);
        state.Appearance.BucketColor = NormalizeOptionalColor(state.Appearance.BucketColor);
        state.Appearance.BucketForegroundColor = NormalizeOptionalColor(
            state.Appearance.BucketForegroundColor);
        state.Appearance.BucketCardColor = NormalizeOptionalColor(state.Appearance.BucketCardColor);
        state.Appearance.BucketCardForegroundColor = NormalizeOptionalColor(
            state.Appearance.BucketCardForegroundColor);
        state.Appearance.WallpaperMode = WallpaperModes.Normalize(state.Appearance.WallpaperMode);
        state.Appearance.ColumnOpacity = BoardAppearance.NormalizeColumnOpacity(state.Appearance.ColumnOpacity);
        if (string.IsNullOrWhiteSpace(state.Appearance.WallpaperFile))
        {
            state.Appearance.WallpaperFile = null;
        }
        else
        {
            state.Appearance.WallpaperFile = state.Appearance.WallpaperFile.Trim().Replace('\\', '/');
        }

        var defaultStage = state.Stages
            .OrderBy(stage => stage.Index)
            .Select(stage => stage.Id)
            .FirstOrDefault() ?? "to-do";
        var tagIds = state.Tags
            .Select(tag => tag.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var canonicalTagIds = state.Tags.ToDictionary(
            tag => tag.Id,
            tag => tag.Id,
            StringComparer.OrdinalIgnoreCase);

        var cardsById = state.Cards
            .Where(card => !string.IsNullOrWhiteSpace(card.Id))
            .GroupBy(card => card.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        var referencedBucketIds = state.Cards
            .Select(card => card.Parent)
            .Where(parent =>
                parent is not null
                && string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(parent.Id))
            .Select(parent => parent!.Id.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var card in state.Cards)
        {
            card.Tags ??= [];
            card.Title = Truncate(card.Title?.Trim() ?? "", DodaluState.MaxTitleLength);
            if (referencedBucketIds.Contains(card.Id))
            {
                card.Kind = CardKinds.Bucket;
            }

            card.Kind = NormalizeKind(card.Kind);
            card.Parent = MigrateParent(card, defaultStage, cardsById);
            card.Stage = null;
            if (IsBucket(card))
            {
                card.Summary = null;
                card.BackingDoc = null;
                card.Attachments = null;
            }
            else
            {
                card.Summary = string.IsNullOrWhiteSpace(card.Summary)
                    ? null
                    : card.Summary.Trim();
                card.Attachments = NormalizeAttachments(card.Attachments);
            }

            card.Tags = NormalizeCardTagIds(card.Tags, tagIds, canonicalTagIds);
        }

        CardIds.EnsureCounter(state);
        state.Comment = StateComment.CreateDefault();
        return state;
    }

    public static List<string> Validate(DodaluState state)
    {
        state = Normalize(state);
        var findings = new List<string>();
        var stageIds = state.Stages.Select(stage => stage.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var stage in state.Stages)
        {
            if (string.IsNullOrWhiteSpace(stage.Id))
            {
                findings.Add("A stage is missing id.");
            }
            else if (!KebabId.IsMatch(stage.Id))
            {
                findings.Add($"Stage id '{stage.Id}' must be kebab-case.");
            }

            if (!HexColor.IsMatch(stage.BackgroundColor))
            {
                findings.Add($"Stage '{stage.Id}' has invalid background color '{stage.BackgroundColor}'.");
            }
        }

        foreach (var tag in state.Tags)
        {
            if (string.IsNullOrWhiteSpace(tag.Id))
            {
                findings.Add("A tag is missing id.");
            }
            else             if (!KebabId.IsMatch(tag.Id))
            {
                findings.Add($"Tag id '{tag.Id}' must be kebab-case.");
            }

            if (!HexColor.IsMatch(tag.Color))
            {
                findings.Add($"Tag '{tag.Id}' has invalid color '{tag.Color}'.");
            }
        }

        AddOptionalColorFinding(findings, "background", state.Appearance.BackgroundColor);
        AddOptionalColorFinding(findings, "card background", state.Appearance.CardBackgroundColor);
        AddOptionalColorFinding(findings, "card foreground", state.Appearance.CardForegroundColor);
        AddOptionalColorFinding(findings, "selection", state.Appearance.SelectionColor);

        AddOptionalColorFinding(findings, "selection foreground", state.Appearance.SelectionForegroundColor);
        AddOptionalColorFinding(findings, "open bucket background", state.Appearance.BucketColor);
        AddOptionalColorFinding(findings, "open bucket foreground", state.Appearance.BucketForegroundColor);
        AddOptionalColorFinding(findings, "bucket card background", state.Appearance.BucketCardColor);
        AddOptionalColorFinding(findings, "bucket card foreground", state.Appearance.BucketCardForegroundColor);

        if (!WallpaperModes.IsValid(state.Appearance.WallpaperMode))
        {
            findings.Add($"Wallpaper mode '{state.Appearance.WallpaperMode}' is invalid.");
        }

        var cardsById = state.Cards
            .Where(card => !string.IsNullOrWhiteSpace(card.Id))
            .GroupBy(card => card.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var card in state.Cards)
        {
            if (string.IsNullOrWhiteSpace(card.Id))
            {
                findings.Add("A card is missing id.");
                continue;
            }

            if (!seen.Add(card.Id))
            {
                findings.Add($"Duplicate card id '{card.Id}'.");
            }

            if (string.IsNullOrWhiteSpace(card.Title))
            {
                findings.Add($"Card '{card.Id}' is missing title.");
            }
            else if (card.Title.Length > DodaluState.MaxTitleLength)
            {
                findings.Add($"Card '{card.Id}' title exceeds {DodaluState.MaxTitleLength} characters.");
            }

            ValidateParent(card, stageIds, cardsById, findings);
        }

        return findings;
    }

    public static void EnsureStageExists(DodaluState state, string stage)
    {
        state = Normalize(state);
        if (!state.Stages.Any(item => string.Equals(item.Id, stage, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"Unknown stage '{stage}'.");
        }
    }

    public static CardRecord FindCard(DodaluState state, string id)
    {
        return Normalize(state).Cards.FirstOrDefault(card => string.Equals(card.Id, id, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Card '{id}' was not found.");
    }

    public static bool IsBucket(CardRecord card) =>
        string.Equals(card.Kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase);

    public static bool IsTopLevelInStage(CardRecord card, string stageId) =>
        !card.IsArchived && card.Parent?.IsStage(stageId) == true;

    public static string GetParentStageId(DodaluState state, CardRecord card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (card.Parent?.Type is null || string.IsNullOrWhiteSpace(card.Parent.Id))
        {
            return state.Stages.OrderBy(stage => stage.Index).Select(stage => stage.Id).FirstOrDefault()
                ?? "to-do";
        }

        if (string.Equals(card.Parent.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase))
        {
            return card.Parent.Id;
        }

        var bucket = state.Cards.FirstOrDefault(item =>
            string.Equals(item.Id, card.Parent.Id, StringComparison.OrdinalIgnoreCase));
        if (bucket?.Parent is { } parent
            && string.Equals(parent.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(parent.Id))
        {
            return parent.Id;
        }

        return state.Stages.OrderBy(stage => stage.Index).Select(stage => stage.Id).FirstOrDefault()
            ?? "to-do";
    }

    public static IEnumerable<CardRecord> TopLevelInStage(DodaluState state, string stageId) =>
        Normalize(state).Cards
            .Where(card => IsTopLevelInStage(card, stageId));

    public static IEnumerable<CardRecord> ActiveChildren(DodaluState state, string bucketId) =>
        Normalize(state).Cards
            .Where(card =>
                !card.IsArchived
                && card.Parent?.IsBucket(bucketId) == true);

    public static int ActiveChildCount(DodaluState state, string bucketId) =>
        ActiveChildren(state, bucketId).Count();

    public static void SetParentStage(CardRecord card, string stageId)
    {
        ArgumentNullException.ThrowIfNull(card);
        card.Parent = CardParent.ForStage(stageId);
        card.Stage = null;
    }

    public static void SetParentBucket(CardRecord card, string bucketId)
    {
        ArgumentNullException.ThrowIfNull(card);
        card.Parent = CardParent.ForBucket(bucketId);
        card.Stage = null;
    }

    public static int NextOrder(DodaluState state, string stage) =>
        NextOrder(state, CardParent.ForStage(stage));

    public static int NextOrder(DodaluState state, CardParent parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        return Normalize(state).Cards
            .Where(card =>
                !card.IsArchived
                && card.Parent?.EqualsParent(parent) == true)
            .Select(card => card.Index)
            .DefaultIfEmpty(0)
            .Max() + 10;
    }

    public static IEnumerable<CardRecord> ActiveCards(DodaluState state)
    {
        return Normalize(state).Cards.Where(card => !card.IsArchived);
    }

    public static IEnumerable<CardRecord> ArchivedCards(DodaluState state)
    {
        return Normalize(state).Cards.Where(card => card.IsArchived);
    }

    /// <summary>
    /// Moves <paramref name="card"/> into <paramref name="targetStage"/> at a specific index,
    /// then renumbers that stage's cards to 10, 20, 30, …
    /// </summary>
    /// <param name="beforeCardId">
    /// Insert before this card id in the target stage. Null appends at the end.
    /// </param>
    /// <returns>False when stage and relative position are unchanged.</returns>
    public static bool MoveCardBefore(
        DodaluState state,
        CardRecord card,
        string targetStage,
        string? beforeCardId)
    {
        ArgumentNullException.ThrowIfNull(card);
        return MoveCardsBefore(state, [card.Id], targetStage, beforeCardId);
    }

    /// <summary>
    /// Moves cards into <paramref name="targetStage"/> as one block, preserving
    /// <paramref name="cardIdsInOrder"/>, inserted before <paramref name="beforeCardId"/>
    /// (null appends). Renumbers the target stage to 10, 20, 30, …
    /// </summary>
    public static bool MoveCardsBefore(
        DodaluState state,
        IReadOnlyList<string> cardIdsInOrder,
        string targetStage,
        string? beforeCardId)
    {
        EnsureStageExists(state, targetStage);
        return MoveCardsBefore(state, cardIdsInOrder, CardParent.ForStage(targetStage), beforeCardId);
    }

    /// <summary>
    /// Moves cards to <paramref name="targetParent"/> as one block, preserving
    /// <paramref name="cardIdsInOrder"/>, inserted before <paramref name="beforeCardId"/>
    /// (null appends). Renumbers siblings to 10, 20, 30, …
    /// </summary>
    public static bool MoveCardsBefore(
        DodaluState state,
        IReadOnlyList<string> cardIdsInOrder,
        CardParent targetParent,
        string? beforeCardId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(cardIdsInOrder);
        ArgumentNullException.ThrowIfNull(targetParent);
        EnsureParentExists(state, targetParent);

        var byId = state.Cards.ToDictionary(
            card => card.Id,
            StringComparer.OrdinalIgnoreCase);
        var cardsToMove = new List<CardRecord>();
        var movedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawId in cardIdsInOrder)
        {
            if (string.IsNullOrWhiteSpace(rawId))
            {
                continue;
            }

            if (!byId.TryGetValue(rawId.Trim(), out var card) || !movedIds.Add(card.Id))
            {
                continue;
            }

            cardsToMove.Add(card);
        }

        if (cardsToMove.Count == 0)
        {
            return false;
        }

        if (string.Equals(targetParent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase)
            && cardsToMove.Any(IsBucket))
        {
            throw new InvalidOperationException("Buckets cannot be placed inside buckets.");
        }

        var currentIds = state.Cards
            .Where(card =>
                !card.IsArchived
                && card.Parent?.EqualsParent(targetParent) == true)
            .OrderBy(card => card.Index)
            .ThenBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(card => card.Id, StringComparer.OrdinalIgnoreCase)
            .Select(card => card.Id)
            .ToList();

        var resolvedBefore = ResolveBeforeCardIdExcluding(
            currentIds,
            beforeCardId,
            movedIds);
        var others = currentIds
            .Where(id => !movedIds.Contains(id))
            .ToList();
        var insertAt = others.Count;
        if (!string.IsNullOrWhiteSpace(resolvedBefore))
        {
            var beforeIndex = others.FindIndex(id =>
                string.Equals(id, resolvedBefore, StringComparison.OrdinalIgnoreCase));
            if (beforeIndex >= 0)
            {
                insertAt = beforeIndex;
            }
        }

        var expectedIds = others.ToList();
        expectedIds.InsertRange(insertAt, cardsToMove.Select(card => card.Id));
        var alreadyInPlace = cardsToMove.All(card =>
                !card.IsArchived
                && card.Parent?.EqualsParent(targetParent) == true)
            && currentIds.Count == expectedIds.Count
            && currentIds.Zip(expectedIds, (left, right) =>
                    string.Equals(left, right, StringComparison.OrdinalIgnoreCase))
                .All(same => same);
        if (alreadyInPlace)
        {
            return false;
        }

        var othersCards = others
            .Select(id => byId[id])
            .ToList();
        for (var offset = 0; offset < cardsToMove.Count; offset++)
        {
            var card = cardsToMove[offset];
            if (IsBucket(card)
                && string.Equals(targetParent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Buckets cannot be placed inside buckets.");
            }

            card.Parent = targetParent.Clone();
            card.Stage = null;
            card.IsArchived = false;
            card.ArchivedAtUtc = null;
            othersCards.Insert(insertAt + offset, card);
        }

        for (var index = 0; index < othersCards.Count; index++)
        {
            othersCards[index].Index = (index + 1) * 10;
        }

        return true;
    }

    private static string? ResolveBeforeCardIdExcluding(
        IReadOnlyList<string> stageCardIdsInOrder,
        string? beforeCardId,
        ISet<string> excludeIds)
    {
        if (string.IsNullOrWhiteSpace(beforeCardId))
        {
            return null;
        }

        if (!excludeIds.Contains(beforeCardId))
        {
            return beforeCardId;
        }

        var index = -1;
        for (var i = 0; i < stageCardIdsInOrder.Count; i++)
        {
            if (string.Equals(stageCardIdsInOrder[i], beforeCardId, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return null;
        }

        for (var i = index + 1; i < stageCardIdsInOrder.Count; i++)
        {
            if (!excludeIds.Contains(stageCardIdsInOrder[i]))
            {
                return stageCardIdsInOrder[i];
            }
        }

        return null;
    }

    public static string? FindNextCardIdInStage(DodaluState state, string stage, string cardId) =>
        FindNextCardIdAmongSiblings(state, CardParent.ForStage(stage), cardId);

    public static string? FindNextCardIdAmongSiblings(
        DodaluState state,
        CardParent parent,
        string cardId)
    {
        var ordered = Normalize(state).Cards
            .Where(card =>
                !card.IsArchived
                && card.Parent?.EqualsParent(parent) == true)
            .OrderBy(card => card.Index)
            .ThenBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(card => card.Id, StringComparer.OrdinalIgnoreCase)
            .Select(card => card.Id)
            .ToList();

        var index = ordered.FindIndex(id => string.Equals(id, cardId, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || index >= ordered.Count - 1)
        {
            return null;
        }

        return ordered[index + 1];
    }

    public static string NormalizeSpecDocumentsDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return DodaluState.DefaultSpecDocumentsDirectory;
        }

        var normalized = path.Trim().Replace('\\', '/').Trim('/');
        if (string.IsNullOrWhiteSpace(normalized)
            || normalized.StartsWith(DodaluBoardStore.ReservedWorkspaceDirectoryName, StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("..", StringComparison.Ordinal)
            || Path.IsPathRooted(normalized)
            || normalized.Contains(':', StringComparison.Ordinal))
        {
            return DodaluState.DefaultSpecDocumentsDirectory;
        }

        return normalized;
    }

    public static int NormalizeSummaryDisplayLength(int length)
    {
        if (length <= 0)
        {
            return DodaluState.DefaultSummaryDisplayLength;
        }

        return Math.Clamp(
            length,
            DodaluState.MinSummaryDisplayLength,
            DodaluState.MaxSummaryDisplayLength);
    }

    /// <summary>
    /// Derives a stable-ish project id from a folder name (kebab-case). Used when minting
    /// a brand-new <c>dodalu.json</c>.
    /// </summary>
    public static string CreateProjectId(string projectRoot)
    {
        var name = new DirectoryInfo(projectRoot).Name.Trim().ToLowerInvariant();
        var chars = name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray();
        var kebab = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrWhiteSpace(kebab) ? "project" : kebab;
    }

    /// <summary>Kebab-case file stem from a card title (no extension).</summary>
    public static string KebabFileName(string? title, string fallback = "card")
    {
        var source = string.IsNullOrWhiteSpace(title) ? fallback : title;
        var chars = source.Trim().ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray();
        var kebab = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrWhiteSpace(kebab) ? fallback : kebab;
    }

    public static string NormalizeStageId(string? id, string? title)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            var trimmed = id.Trim().ToLowerInvariant();
            if (KebabId.IsMatch(trimmed))
            {
                return trimmed;
            }
        }

        var source = string.IsNullOrWhiteSpace(title) ? "stage" : title;
        var chars = source.Trim().ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray();
        var kebab = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrWhiteSpace(kebab) ? "stage" : kebab;
    }

    public static string NormalizeTagId(string? id, string? title)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            var trimmed = id.Trim().ToLowerInvariant();
            if (KebabId.IsMatch(trimmed))
            {
                return trimmed;
            }
        }

        var source = string.IsNullOrWhiteSpace(title) ? "tag" : title;
        var chars = source.Trim().ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray();
        var kebab = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrWhiteSpace(kebab) ? "tag" : kebab;
    }

    public static string PickUniqueTagColor(IEnumerable<string?> usedColors)
    {
        var used = usedColors
            .Where(color => !string.IsNullOrWhiteSpace(color))
            .Select(color => color!.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var swatch in TagColorPalette.Swatches)
        {
            if (!used.Contains(swatch))
            {
                return swatch;
            }
        }

        return TagColorPalette.Swatches[used.Count % TagColorPalette.Swatches.Length];
    }

    /// <summary>Returns null when there are no valid attachments (keeps board JSON quiet).</summary>
    public static List<CardAttachment>? NormalizeAttachments(IEnumerable<CardAttachment>? attachments)
    {
        if (attachments is null)
        {
            return null;
        }

        var result = new List<CardAttachment>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var attachment in attachments)
        {
            if (attachment is null || string.IsNullOrWhiteSpace(attachment.Path))
            {
                continue;
            }

            var path = BackingDocumentConventions.NormalizePath(attachment.Path);
            if (path.StartsWith("../", StringComparison.Ordinal)
                || path.Contains("/../", StringComparison.Ordinal)
                || Path.IsPathRooted(path)
                || path.StartsWith($"{DodaluBoardStore.ReservedWorkspaceDirectoryName}/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!seen.Add(path))
            {
                continue;
            }

            var source = string.IsNullOrWhiteSpace(attachment.Source)
                ? null
                : attachment.Source.Trim().ToLowerInvariant();
            if (source is not null
                && source is not (
                    CardAttachmentSources.Paste
                    or CardAttachmentSources.Drop
                    or CardAttachmentSources.Browse
                    or CardAttachmentSources.Link))
            {
                source = CardAttachmentSources.Drop;
            }

            result.Add(new CardAttachment
            {
                Path = path,
                Source = source,
                AddedUtc = attachment.AddedUtc,
                ShowOnFace = attachment.ShowOnFace && IsAttachmentImagePath(path)
            });
        }

        // At most one face image per card.
        var facePinned = false;
        foreach (var item in result)
        {
            if (!item.ShowOnFace)
            {
                continue;
            }

            if (facePinned)
            {
                item.ShowOnFace = false;
            }
            else
            {
                facePinned = true;
            }
        }

        return result.Count == 0 ? null : result;
    }

    private static readonly HashSet<string> AttachmentImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp"
    };

    private static bool IsAttachmentImagePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        return AttachmentImageExtensions.Contains(Path.GetExtension(path));
    }

    public static List<string> NormalizeCardTagIds(
        IEnumerable<string>? tagIds,
        IReadOnlyCollection<string> knownTagIds,
        IReadOnlyDictionary<string, string>? canonicalIds = null)
    {
        var known = knownTagIds as HashSet<string>
            ?? knownTagIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalized = new List<string>();
        foreach (var raw in tagIds ?? [])
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var id = raw.Trim();
            if (!known.Contains(id) || !seen.Add(id))
            {
                continue;
            }

            if (canonicalIds is not null && canonicalIds.TryGetValue(id, out var canonical))
            {
                normalized.Add(canonical);
            }
            else
            {
                normalized.Add(id);
            }

            if (normalized.Count >= DodaluState.MaxTagsPerCard)
            {
                break;
            }
        }

        return normalized;
    }

    public static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value[..maxLength];
    }

    public static string NormalizeColor(string? color, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(color) && HexColor.IsMatch(color.Trim()))
        {
            return color.Trim();
        }

        return fallback;
    }

    public static string NormalizeOptionalColor(string? color) =>
        string.IsNullOrWhiteSpace(color) ? "" : NormalizeColor(color, "");

    private static void AddOptionalColorFinding(List<string> findings, string label, string? color)
    {
        if (!string.IsNullOrWhiteSpace(color) && !HexColor.IsMatch(color))
        {
            findings.Add($"Board {label} color '{color}' is invalid.");
        }
    }

    public static int NormalizeStageWidth(int width)
    {
        return width is >= StageDefinition.MinWidth and <= StageDefinition.MaxWidth
            ? width
            : StageDefinition.MinWidth;
    }

    private static void DeduplicateStageIds(List<StageDefinition> stages)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var stage in stages)
        {
            var baseId = stage.Id;
            var candidate = baseId;
            var suffix = 2;
            while (!seen.Add(candidate))
            {
                candidate = $"{baseId}-{suffix}";
                suffix++;
            }

            stage.Id = candidate;
        }
    }

    private static void DeduplicateTagIds(List<TagDefinition> tags)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in tags)
        {
            var baseId = tag.Id;
            var candidate = baseId;
            var suffix = 2;
            while (!seen.Add(candidate))
            {
                candidate = $"{baseId}-{suffix}";
                suffix++;
            }

            tag.Id = candidate;
        }
    }

    public static CardRecord PutCardsInBucket(
        DodaluState state,
        IReadOnlyList<string> cardIds,
        string title,
        IReadOnlyList<string>? tags)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(cardIds);
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new InvalidOperationException("Bucket title is required.");
        }

        var byId = state.Cards.ToDictionary(card => card.Id, StringComparer.OrdinalIgnoreCase);
        var selected = new List<CardRecord>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawId in cardIds)
        {
            if (string.IsNullOrWhiteSpace(rawId) || !byId.TryGetValue(rawId.Trim(), out var card) || !seen.Add(card.Id))
            {
                continue;
            }

            if (IsBucket(card))
            {
                throw new InvalidOperationException("Put In Bucket cannot include a bucket.");
            }

            selected.Add(card);
        }

        if (selected.Count == 0)
        {
            throw new InvalidOperationException("Put In Bucket requires at least one card.");
        }

        var first = selected[0];
        var stageId = GetParentStageId(state, first);
        EnsureStageExists(state, stageId);
        var insertIndex = first.Parent?.IsStage(stageId) == true
            ? first.Index
            : byId.TryGetValue(first.Parent?.Id ?? "", out var containingBucket)
                ? containingBucket.Index
                : first.Index;

        var bucket = new CardRecord
        {
            Id = CardIds.AllocateNextId(state),
            Title = Truncate(title.Trim(), DodaluState.MaxTitleLength),
            Kind = CardKinds.Bucket,
            Parent = CardParent.ForStage(stageId),
            Index = insertIndex
        };
        TagAssignment.ApplyToCard(state, bucket, tags, addTags: null, removeTags: null);
        state.Cards.Add(bucket);

        for (var i = 0; i < selected.Count; i++)
        {
            SetParentBucket(selected[i], bucket.Id);
            selected[i].Index = (i + 1) * 10;
            selected[i].IsArchived = false;
            selected[i].ArchivedAtUtc = null;
        }

        RenumberSiblings(state, CardParent.ForStage(stageId));
        return bucket;
    }

    public static void DeleteBucket(
        DodaluState state,
        string bucketId,
        BucketChildDisposition disposition,
        string? targetStageId)
    {
        ArgumentNullException.ThrowIfNull(state);
        var bucket = FindCard(state, bucketId);
        if (!IsBucket(bucket))
        {
            throw new InvalidOperationException($"Card '{bucketId}' is not a bucket.");
        }

        var bucketStageId = GetParentStageId(state, bucket);
        var children = state.Cards
            .Where(card => card.Parent?.IsBucket(bucket.Id) == true)
            .ToList();
        if (children.Count > 0)
        {
            switch (disposition)
            {
                case BucketChildDisposition.MoveToStage:
                    if (string.IsNullOrWhiteSpace(targetStageId))
                    {
                        throw new InvalidOperationException("A target stage is required.");
                    }

                    EnsureStageExists(state, targetStageId);
                    foreach (var child in children)
                    {
                        SetParentStage(child, targetStageId);
                    }

                    RenumberSiblings(state, CardParent.ForStage(targetStageId));
                    break;

                case BucketChildDisposition.Archive:
                    var archivedAt = DateTimeOffset.UtcNow;
                    foreach (var child in children)
                    {
                        if (!child.IsArchived)
                        {
                            child.IsArchived = true;
                            child.ArchivedAtUtc = archivedAt;
                        }

                        SetParentStage(child, bucketStageId);
                    }

                    break;

                case BucketChildDisposition.Delete:
                    var childIds = children
                        .Select(child => child.Id)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    state.Cards.RemoveAll(card => childIds.Contains(card.Id));
                    break;

                default:
                    throw new InvalidOperationException($"Unknown bucket disposition '{disposition}'.");
            }
        }

        state.Cards.RemoveAll(card =>
            string.Equals(card.Id, bucket.Id, StringComparison.OrdinalIgnoreCase));
        RenumberSiblings(state, CardParent.ForStage(bucketStageId));
    }

    public static void RenumberSiblings(DodaluState state, CardParent parent)
    {
        var siblings = state.Cards
            .Where(card =>
                !card.IsArchived
                && card.Parent?.EqualsParent(parent) == true)
            .OrderBy(card => card.Index)
            .ThenBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(card => card.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        for (var i = 0; i < siblings.Count; i++)
        {
            siblings[i].Index = (i + 1) * 10;
        }
    }

    public static IReadOnlyList<string> ExpandBucketCascadeIds(DodaluState state, IEnumerable<string> cardIds)
    {
        var byId = state.Cards.ToDictionary(card => card.Id, StringComparer.OrdinalIgnoreCase);
        var expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawId in cardIds)
        {
            if (string.IsNullOrWhiteSpace(rawId) || !byId.TryGetValue(rawId.Trim(), out var card))
            {
                continue;
            }

            expanded.Add(card.Id);
            if (!IsBucket(card))
            {
                continue;
            }

            foreach (var child in state.Cards.Where(item => item.Parent?.IsBucket(card.Id) == true))
            {
                expanded.Add(child.Id);
            }
        }

        return expanded.ToList();
    }

    public static string NormalizeKind(string? kind)
    {
        if (string.Equals(kind, CardKinds.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            return CardKinds.Bucket;
        }

        return CardKinds.Card;
    }

    private static CardParent MigrateParent(
        CardRecord card,
        string defaultStage,
        IReadOnlyDictionary<string, CardRecord> cardsById)
    {
        if (card.Parent is { } parent
            && !string.IsNullOrWhiteSpace(parent.Type)
            && !string.IsNullOrWhiteSpace(parent.Id))
        {
            parent.Type = string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase)
                ? CardParentTypes.Bucket
                : CardParentTypes.Stage;
            parent.Id = parent.Id.Trim();
            if (IsBucket(card) && string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
            {
                var hostStage = cardsById.TryGetValue(parent.Id, out var host)
                    ? GetParentStageIdFromParent(host, defaultStage)
                    : defaultStage;
                return CardParent.ForStage(hostStage);
            }

            return parent;
        }

        var stageId = string.IsNullOrWhiteSpace(card.Stage) ? defaultStage : card.Stage.Trim();
        return CardParent.ForStage(stageId);
    }

    private static string GetParentStageIdFromParent(CardRecord card, string defaultStage)
    {
        if (card.Parent is { } parent
            && string.Equals(parent.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(parent.Id))
        {
            return parent.Id;
        }

        return string.IsNullOrWhiteSpace(card.Stage) ? defaultStage : card.Stage.Trim();
    }

    private static void EnsureParentExists(DodaluState state, CardParent parent)
    {
        if (string.Equals(parent.Type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase))
        {
            EnsureStageExists(state, parent.Id);
            return;
        }

        if (!string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(parent.Id))
        {
            throw new InvalidOperationException("A card parent must be a stage or a bucket.");
        }

        var bucket = FindCard(state, parent.Id);
        if (!IsBucket(bucket))
        {
            throw new InvalidOperationException($"Card '{parent.Id}' is not a bucket.");
        }
    }

    private static void ValidateParent(
        CardRecord card,
        HashSet<string> stageIds,
        IReadOnlyDictionary<string, CardRecord> cardsById,
        List<string> findings)
    {
        if (card.Parent is null
            || string.IsNullOrWhiteSpace(card.Parent.Type)
            || string.IsNullOrWhiteSpace(card.Parent.Id))
        {
            findings.Add($"Card '{card.Id}' is missing parent.");
            return;
        }

        var type = card.Parent.Type;
        if (IsBucket(card))
        {
            if (!string.Equals(type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase))
            {
                findings.Add($"Bucket '{card.Id}' must parent to a stage.");
                return;
            }

            if (!card.IsArchived && !stageIds.Contains(card.Parent.Id))
            {
                findings.Add($"Bucket '{card.Id}' has unknown stage '{card.Parent.Id}'.");
            }

            return;
        }

        if (string.Equals(type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase))
        {
            if (!card.IsArchived && !stageIds.Contains(card.Parent.Id))
            {
                findings.Add($"Card '{card.Id}' has unknown stage '{card.Parent.Id}'.");
            }

            return;
        }

        if (!string.Equals(type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            findings.Add($"Card '{card.Id}' has unknown parent type '{type}'.");
            return;
        }

        if (!cardsById.TryGetValue(card.Parent.Id, out var bucket) || !IsBucket(bucket))
        {
            findings.Add($"Card '{card.Id}' parents to missing bucket '{card.Parent.Id}'.");
        }
    }
}
