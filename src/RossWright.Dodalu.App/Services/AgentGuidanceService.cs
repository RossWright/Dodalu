using System.Text;
using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Services;

public sealed class AgentGuidanceService
{
    public const int CurrentGuidanceVersion = 13;
    public const string BeginMarker = "<!-- dodalu:mcp-begin -->";
    public const string EndMarker = "<!-- dodalu:mcp-end -->";
    public const string CursorFrontmatter = """
        ---
        description: Dodalu MCP board guidance
        alwaysApply: true
        ---
        """;

    public string BuildGuidanceBlock()
    {
        return $$"""
            {{BeginMarker}}
            ## Dodalu MCP

            Use the Dodalu MCP server for board operations in this project.

            - Always pass `projectRoot` as the absolute path to this repository root.
            - Board mutations go only through Dodalu MCP tools (`dodalu_*`) or the Dodalu
              desktop app. Do not hand-edit `dodalu.json`. Do not call Dodalu Core
              / store / handlers, scripts, or other APIs that write board JSON outside MCP.
            - If Dodalu MCP is missing, disconnected, authenticating, or failing: stop and
              tell the user. Do not invent a workaround that writes board state another way.
            - Card backing docs live under `docs/dodalu/cards/` (or the path on each card).
            - Discover open Dodalu windows with `dodalu_list_open_projects` when helpful.
            - Locate a project from a nested path with `dodalu_find_project`.
            - Cards include `tags` (tag ids). List the catalog with `dodalu_list_tags`.
            - Assign tags via `dodalu_create_card` / `dodalu_update_card` using `tags`,
              `addTags`, or `removeTags`. Values may be tag ids or titles; unknown titles
              create project tags with an unused color.
            - Users may paste card references like `#00042` (zero-padded 5-digit board card
              ids shown on each card; click the number or use Copy reference). Resolve
              `#id` via `dodalu_list_cards` / `dodalu_get_board` and operate on that card.
              Create does not accept a client-chosen id.
            - When a user says they want to work on a card (e.g. "work on #00042 next"),
              read the board stage titles and infer a sensible workflow progression
              (examples: To Do / Backlog → Doing / In Progress → Review / Test → Done).
              If there is an in-progress style stage, move the card there with
              `dodalu_move_card` unless the user asks otherwise. Prefer stage *titles*
              over ids when judging intent.
            - A bucket groups cards one level deep (`stage → bucket → card`). Create with
              `kind` `bucket` (parent/stage must be a stage). Create cards inside a bucket with
              `parent: { type: "bucket", id }`. List children with `dodalu_list_cards` `parent`,
              or use `includeContained` with a stage. Move with `dodalu_move_card` `parent` or
              `stage` (never both). Group existing cards with `dodalu_put_cards_in_bucket`.
              Remove a bucket with `dodalu_delete_bucket` (`disposition`: move/archive/delete).
              Do not nest buckets.
            - Effort/work (`dodalu.work.json`) is optional per board (`features.useEffort`).
              Never invent estimates or work entries. Read with `dodalu_get_card_effort`.
              Mutations (`dodalu_set_card_initial_estimate`, `dodalu_add_work_entry`,
              `dodalu_update_work_entry`, `dodalu_delete_work_entry`) require the board's
              `allowMcpEffortWrites` switch (default off) **and** an explicit user request.
            - Cards may include `attachments` (project-relative paths). List with
              `dodalu_list_card_attachments`. Link existing project files with
              `dodalu_add_card_attachment` (no copy/delete). Remove links with
              `dodalu_remove_card_attachment` (manifest only; does not delete files).
              Reject phantom paths on add; missing files show as broken in the UI.
            - Card notes are timestamped comments stored beside specs
              (`docs/dodalu/cards/<id>.notes.json` by default). List with
              `dodalu_list_card_notes`. Add with `dodalu_add_card_note`. Do not
              put note text into the card summary or spec Markdown.

            Guidance version: {{CurrentGuidanceVersion}}
            {{EndMarker}}
            """;
    }

    /// <summary>
    /// Exact marked guidance text that will be upserted into the client guidance file
    /// (Cursor rules include YAML frontmatter).
    /// </summary>
    public string BuildGuidanceFilePreview(McpClientKind kind)
    {
        var block = BuildGuidanceBlock().Replace("\r\n", "\n").TrimEnd() + "\n";
        if (kind == McpClientKind.Cursor)
        {
            return EnsureCursorRuleDocument("", block);
        }

        return block.Replace("\n", Environment.NewLine);
    }

    public async Task ApplyGuidanceAsync(string projectRoot, IEnumerable<McpClientKind> clients)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        var kinds = clients.Distinct().ToList();
        if (kinds.Count == 0)
        {
            return;
        }

        var block = BuildGuidanceBlock().Replace("\r\n", "\n").TrimEnd() + "\n";

        // AGENTS.md is always amended when any client (including Codex) is selected.
        await UpsertMarkedBlockAsync(Path.Combine(projectRoot, "AGENTS.md"), block, cursorRule: false);

        foreach (var kind in kinds)
        {
            var path = ResolveGuidancePath(projectRoot, kind);
            if (path is null)
            {
                continue;
            }

            if (string.Equals(Path.GetFileName(path), "AGENTS.md", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await UpsertMarkedBlockAsync(path, block, cursorRule: kind == McpClientKind.Cursor);
        }
    }

    public async Task<bool> IsGuidanceCurrentAsync(string projectRoot, IEnumerable<McpClientKind> clients)
    {
        var kinds = clients.Distinct().ToList();
        if (kinds.Count == 0)
        {
            return true;
        }

        if (!await FileContainsCurrentGuidanceAsync(Path.Combine(projectRoot, "AGENTS.md"), requireCursorFrontmatter: false))
        {
            return false;
        }

        foreach (var kind in kinds)
        {
            var path = ResolveGuidancePath(projectRoot, kind);
            if (path is null || string.Equals(Path.GetFileName(path), "AGENTS.md", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!await FileContainsCurrentGuidanceAsync(path, requireCursorFrontmatter: kind == McpClientKind.Cursor))
            {
                return false;
            }
        }

        return true;
    }

    public static string? ResolveGuidancePath(string projectRoot, McpClientKind kind)
    {
        return kind switch
        {
            McpClientKind.Codex => Path.Combine(projectRoot, "AGENTS.md"),
            McpClientKind.Cursor => Path.Combine(projectRoot, ".cursor", "rules", "dodalu.mdc"),
            McpClientKind.Copilot => Path.Combine(projectRoot, ".github", "copilot-instructions.md"),
            McpClientKind.Claude => Path.Combine(projectRoot, "CLAUDE.md"),
            _ => null
        };
    }

    public async Task SaveEnabledClientsAsync(
        DodaluProjectService projects,
        string projectRoot,
        IEnumerable<McpClientKind> clients)
    {
        var project = await projects.LoadProjectAsync(projectRoot);
        project.AgentClients ??= new AgentClientSettings();
        var remaining = clients
            .Select(McpClientKindNames.ToSettingsName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        project.AgentClients.EnabledClients = remaining;
        project.AgentClients.GuidanceVersion = remaining.Count == 0 ? 0 : CurrentGuidanceVersion;
        await projects.SaveProjectAsync(projectRoot, project);
    }

    /// <summary>
    /// Removes project guidance for one client. Shared AGENTS.md is stripped only when
    /// <paramref name="remainingClients"/> is empty. Does not touch user-level MCP registration.
    /// </summary>
    public async Task RemoveClientGuidanceAsync(
        string projectRoot,
        McpClientKind kind,
        IReadOnlyList<McpClientKind> remainingClients)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        remainingClients ??= [];

        // Client-exclusive files (not AGENTS.md).
        if (kind != McpClientKind.Codex)
        {
            var path = ResolveGuidancePath(projectRoot, kind);
            if (path is not null
                && !string.Equals(Path.GetFileName(path), "AGENTS.md", StringComparison.OrdinalIgnoreCase))
            {
                await RemoveGuidanceFileOrMarkersAsync(path, cursorRule: kind == McpClientKind.Cursor);
            }
        }

        if (remainingClients.Count == 0)
        {
            await RemoveGuidanceFileOrMarkersAsync(
                Path.Combine(projectRoot, "AGENTS.md"),
                cursorRule: false);
        }
    }

    public async Task<bool> IsClientGuidancePresentAsync(string projectRoot, McpClientKind kind)
    {
        var agentsOk = await FileContainsAnyGuidanceAsync(Path.Combine(projectRoot, "AGENTS.md"));
        if (kind == McpClientKind.Codex)
        {
            return agentsOk;
        }

        var path = ResolveGuidancePath(projectRoot, kind);
        if (path is null
            || string.Equals(Path.GetFileName(path), "AGENTS.md", StringComparison.OrdinalIgnoreCase))
        {
            return agentsOk;
        }

        return agentsOk && await FileContainsAnyGuidanceAsync(path);
    }

    private static async Task RemoveGuidanceFileOrMarkersAsync(string path, bool cursorRule)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var existing = await File.ReadAllTextAsync(path);
        var stripped = RemoveMarkedBlock(existing);
        if (cursorRule)
        {
            stripped = StripYamlFrontmatter(stripped.Replace("\r\n", "\n"));
        }

        if (string.IsNullOrWhiteSpace(stripped))
        {
            File.Delete(path);
            TryDeleteEmptyParents(path);
            return;
        }

        await File.WriteAllTextAsync(
            path,
            stripped.TrimEnd() + Environment.NewLine,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static void TryDeleteEmptyParents(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        while (!string.IsNullOrWhiteSpace(dir))
        {
            if (!Directory.Exists(dir) || Directory.EnumerateFileSystemEntries(dir).Any())
            {
                return;
            }

            Directory.Delete(dir);
            dir = Path.GetDirectoryName(dir);
        }
    }

    private static async Task<bool> FileContainsAnyGuidanceAsync(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        var text = await File.ReadAllTextAsync(path);
        return text.Contains(BeginMarker, StringComparison.Ordinal)
            && text.Contains(EndMarker, StringComparison.Ordinal);
    }

    internal static string RemoveMarkedBlock(string existing)
    {
        var normalized = existing.Replace("\r\n", "\n");
        var begin = normalized.IndexOf(BeginMarker, StringComparison.Ordinal);
        var end = normalized.IndexOf(EndMarker, StringComparison.Ordinal);
        if (begin < 0 || end <= begin)
        {
            return existing;
        }

        var afterEnd = end + EndMarker.Length;
        while (afterEnd < normalized.Length && (normalized[afterEnd] == '\n' || normalized[afterEnd] == '\r'))
        {
            afterEnd++;
        }

        var before = normalized[..begin].TrimEnd('\n', '\r');
        var after = normalized[afterEnd..].TrimStart('\n', '\r');
        if (string.IsNullOrWhiteSpace(before) && string.IsNullOrWhiteSpace(after))
        {
            return "";
        }

        if (string.IsNullOrWhiteSpace(before))
        {
            return (after.TrimStart() + (after.EndsWith('\n') ? "" : "\n"))
                .Replace("\n", Environment.NewLine);
        }

        if (string.IsNullOrWhiteSpace(after))
        {
            return (before.TrimEnd() + "\n").Replace("\n", Environment.NewLine);
        }

        return (before.TrimEnd() + "\n\n" + after.TrimStart()
                + (after.EndsWith('\n') ? "" : "\n"))
            .Replace("\n", Environment.NewLine);
    }

    private async Task UpsertMarkedBlockAsync(string path, string block, bool cursorRule)
    {
        var existing = File.Exists(path)
            ? await File.ReadAllTextAsync(path)
            : "";
        var updated = cursorRule
            ? EnsureCursorRuleDocument(existing, block)
            : ReplaceMarkedBlock(existing, block);
        await File.WriteAllTextAsync(path, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private async Task<bool> FileContainsCurrentGuidanceAsync(string path, bool requireCursorFrontmatter)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        var text = await File.ReadAllTextAsync(path);
        if (!text.Contains(BeginMarker, StringComparison.Ordinal)
            || !text.Contains(EndMarker, StringComparison.Ordinal)
            || !text.Contains($"Guidance version: {CurrentGuidanceVersion}", StringComparison.Ordinal))
        {
            return false;
        }

        if (requireCursorFrontmatter
            && (!text.Contains("alwaysApply: true", StringComparison.Ordinal)
                || !HasYamlFrontmatter(text)))
        {
            return false;
        }

        return true;
    }

    internal static string EnsureCursorRuleDocument(string existing, string block)
    {
        var normalized = existing.Replace("\r\n", "\n");
        var body = StripYamlFrontmatter(normalized);
        var withBlock = ReplaceMarkedBlock(body, block).Replace("\r\n", "\n");
        var frontmatter = CursorFrontmatter.Replace("\r\n", "\n").TrimEnd() + "\n\n";
        var combined = frontmatter + withBlock.TrimStart('\n', '\r');
        if (!combined.EndsWith('\n'))
        {
            combined += "\n";
        }

        return combined.Replace("\n", Environment.NewLine);
    }

    internal static bool HasYamlFrontmatter(string text)
    {
        var normalized = text.Replace("\r\n", "\n").TrimStart();
        if (!normalized.StartsWith("---\n", StringComparison.Ordinal))
        {
            return false;
        }

        var end = normalized.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        return end >= 0;
    }

    internal static string StripYamlFrontmatter(string text)
    {
        var normalized = text.Replace("\r\n", "\n");
        if (!normalized.StartsWith("---\n", StringComparison.Ordinal))
        {
            return normalized;
        }

        var end = normalized.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        if (end < 0)
        {
            return normalized;
        }

        return normalized[(end + "\n---\n".Length)..].TrimStart('\n', '\r');
    }

    internal static string ReplaceMarkedBlock(string existing, string block)
    {
        var normalized = existing.Replace("\r\n", "\n");
        var begin = normalized.IndexOf(BeginMarker, StringComparison.Ordinal);
        var end = normalized.IndexOf(EndMarker, StringComparison.Ordinal);
        if (begin >= 0 && end > begin)
        {
            var afterEnd = end + EndMarker.Length;
            while (afterEnd < normalized.Length && (normalized[afterEnd] == '\n' || normalized[afterEnd] == '\r'))
            {
                afterEnd++;
            }

            var before = normalized[..begin].TrimEnd('\n', '\r');
            var after = normalized[afterEnd..].TrimStart('\n', '\r');
            var builder = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(before))
            {
                builder.Append(before.TrimEnd());
                builder.Append("\n\n");
            }

            builder.Append(block.TrimEnd());
            builder.Append('\n');
            if (!string.IsNullOrWhiteSpace(after))
            {
                builder.Append('\n');
                builder.Append(after.TrimStart());
                if (!after.EndsWith('\n'))
                {
                    builder.Append('\n');
                }
            }

            return builder.ToString().Replace("\n", Environment.NewLine);
        }

        if (string.IsNullOrWhiteSpace(normalized))
        {
            return block.Replace("\n", Environment.NewLine);
        }

        var combined = normalized.TrimEnd() + "\n\n" + block.TrimEnd() + "\n";
        return combined.Replace("\n", Environment.NewLine);
    }
}
