# Agent Guidance

Dodalu can write marked guidance blocks into client instruction files so
external agents use the board MCP correctly. The desktop app offers setup
prompts and Board Settings → Agent clients to install/update registration and
refresh guidance.

## Markers

```markdown
<!-- dodalu:mcp-begin -->
... guidance ...
<!-- dodalu:mcp-end -->
```

Current guidance version: **13** (card note MCP tools + prior attachment/effort/bucket rules).

## Cursor rule frontmatter

`.cursor/rules/dodalu.mdc` is written with YAML frontmatter so Cursor applies
the rule automatically:

```markdown
---
description: Dodalu MCP board guidance
alwaysApply: true
---
```

## Content rules (summary)

- Use Dodalu MCP for board operations
- Always pass absolute `projectRoot`
- Do not hand-edit `dodalu.json`, and do not bypass MCP via Core/store/scripts
- If MCP is unavailable: stop and tell the user — do not invent workarounds
- Card docs usually live under `docs/dodalu/cards/`
- Prefer `dodalu_list_open_projects` / `dodalu_find_project` for discovery
- Use `dodalu_list_tags` plus card `tags` / `addTags` / `removeTags` (ids or titles;
  unknown titles create tags)
- Card references look like `#00042` (5-digit ids shown on each card; click to copy)
- When a user wants to "work on" a referenced card, infer in-progress stages from
  stage *titles* (To Do → Doing / In Progress → Done, etc.) and move with
  `dodalu_move_card` when appropriate
- Buckets are one level only (`kind` `bucket`; never nest buckets)
- MCP: create with `parent`/`kind`, list with `parent`/`includeContained`, move with
  `parent` or `stage`, `dodalu_put_cards_in_bucket`, `dodalu_delete_bucket`
- Effort/work is optional; never invent estimates or work entries; MCP writes need
  `allowMcpEffortWrites` plus an explicit user request (`dodalu_get_card_effort`,
  `dodalu_set_card_initial_estimate`, `dodalu_add_work_entry`,
  `dodalu_update_work_entry`, `dodalu_delete_work_entry`)
- Attachments are link-only via MCP (`dodalu_list_card_attachments`,
  `dodalu_add_card_attachment`, `dodalu_remove_card_attachment`); paths must exist
  on add; remove unlinks manifest only (no file delete)
- Card notes are timestamped comments in sidecar files next to specs. List with
  `dodalu_list_card_notes`; add with `dodalu_add_card_note`. Adding a note must
  not edit the card summary or spec Markdown.

## Supported clients

| Client | Project guidance file | User-level MCP config |
|--------|------------------------|------------------------|
| Codex | `AGENTS.md` | `~/.codex/config.toml` |
| Cursor | `.cursor/rules/dodalu.mdc` (+ always amend `AGENTS.md`) | `~/.cursor/mcp.json` |
| Copilot / VS Code | `.github/copilot-instructions.md` (+ always amend `AGENTS.md`) | `%APPDATA%\Code\User\mcp.json` (Linux: usually `~/.config/Code/User/mcp.json`) |
| Claude Desktop | `CLAUDE.md` (+ always amend `AGENTS.md`) | `%APPDATA%\Claude\claude_desktop_config.json` (Linux: usually under `~/.config/Claude/`) |

`AGENTS.md` is always amended when any enabled client is selected (including Codex).

## Local agent prefs (AppData shell)

Enabled agent clients are machine-local, stored in
`shell.json` beside `dodalu.json`:

```json
{
  "agentClients": {
    "enabledClients": ["codex", "cursor", "copilot", "claude"],
    "guidanceVersion": 8
  }
}
```

## DIY for other clients

Other MCP hosts can point at the published `RossWright.Dodalu.Mcp` binary beside the
desktop app (`RossWright.Dodalu.Mcp.exe` on Windows). Registration must remain
user-level. Project guidance can reuse the same marked block in whatever
instruction file that host reads.

## App prompts

- On app start: silently repair stale MCP paths; offer setup only for never-registered clients
- If MCP exe is missing: explain publish requirement (dismissible)
- On first workspace create: multi-select among clients
- On project open: repair stale MCP; prompt only when project guidance is outdated
- Agents flyout: Setup (project + MCP if needed) / Remove (project guidance only)
- Windows uninstall: unregister user-level MCP; do not edit projects
- Dev `run.bat` launches with `--leave-mcp` so bin/ builds do not rewrite the
  installed MCP registration (use the installed app to change MCP paths)
