# MCP Tool Spec

Dodalu ships a slim stdio MCP server (`RossWright.Dodalu.Mcp`) for external AI clients.
It exposes board tools only. There is no inbox, design gate, proposal triage, or
activity-event surface.

## Transport

Line-delimited JSON-RPC 2.0 on stdin/stdout.

Supported methods:

- `initialize`
- `tools/list`
- `tools/call`
- `ping`

Tool results return a `content` array with one `text` item whose payload is JSON.

## Multi-project model

Board tools require an absolute `projectRoot` that already contains a project-root
`dodalu.json` (see [DataModel.md](DataModel.md)). MCP never creates a workspace.
Multiple open Dodalu app instances register into a user-level catalog at
`%LOCALAPPDATA%\Dodalu\project-catalog.json`; MCP can list those projects
but does not dispatch through a single active project.

## Tools

| Tool | Required args | Notes |
|------|---------------|-------|
| `dodalu_get_board` | `projectRoot` | Full board JSON (includes `tags[]` catalog and per-card `tags`); result `boardPath` points at `dodalu.json` |
| `dodalu_list_cards` | `projectRoot` | Optional `stage` (top-level items in that stage), `parent` `{type,id}`, and/or `includeContained` (with `stage`, also list cards inside buckets). Cards include `tags` and `parent`. Do not pass `stage` and `parent` together. |
| `dodalu_list_tags` | `projectRoot` | Project tag catalog (`id`, `title`, `color`) |
| `dodalu_create_card` | `projectRoot`, `title` | Optional `stage` **or** `parent` `{type,id}` (never both), `kind` (`card` default, or `bucket`), `order`, `summary`, `backingDoc`, `tags` (ids or titles; unknown titles create tags with a unique color). Card `id` is assigned by Dodalu as a zero-padded 5-digit number (`00001`). Buckets parent only to stages; cards may parent to a stage or a bucket. |
| `dodalu_update_card` | `projectRoot`, `id` | Optional fields preserved when omitted; `kind` may be `card` or `bucket`; `tags` replaces the list; `addTags` / `removeTags` adjust without full replace (ids or titles; create on `tags`/`addTags` only). Reparent with `dodalu_move_card`. |
| `dodalu_move_card` | `projectRoot`, `id`, and `stage` **or** `parent` | Optional `order`, `placement` (`append`/`prepend`/`preserve`). Never pass `stage` and `parent` together. Buckets cannot move into buckets. |
| `dodalu_put_cards_in_bucket` | `projectRoot`, `title`, `cardIds` | Optional `tags`. Creates a bucket at the first card's stage/index and reparents those cards into it. Selection must not include buckets. |
| `dodalu_delete_bucket` | `projectRoot`, `id`, `disposition` | `disposition`: `move` (requires `targetStage`), `archive`, or `delete`. Applies to the bucket and its children. |
| `dodalu_validate_board` | `projectRoot` | Schema/limit findings |
| `dodalu_ensure_card_document` | `projectRoot`, `cardId` | Ensure + read backing Markdown |
| `dodalu_list_open_projects` | _(none)_ | Catalog discovery |
| `dodalu_find_project` | `path` | Walk up for `dodalu.json` |
| `dodalu_get_card_effort` | `projectRoot`, `cardId` | Read effort snapshot + work entries from `dodalu.work.json` (no write gate) |
| `dodalu_set_card_initial_estimate` | `projectRoot`, `cardId` | Optional `initialEstimate` (omit/null to clear). Requires `allowMcpEffortWrites`. Locked after work exists. |
| `dodalu_add_work_entry` | `projectRoot`, `cardId`, `date`, `spent`, `remaining` | Optional `time` (`HH:mm` or omit). Requires `allowMcpEffortWrites`. |
| `dodalu_update_work_entry` | `projectRoot`, `cardId`, `entryId` | Optional `date`/`time`/`spent`/`remaining`; `clearTime` clears time. Requires `allowMcpEffortWrites`. |
| `dodalu_delete_work_entry` | `projectRoot`, `cardId`, `entryId` | Requires `allowMcpEffortWrites`. |
| `dodalu_list_card_attachments` | `projectRoot`, `cardId` | Attachment links with `existsOnDisk`; buckets cannot have attachments |
| `dodalu_add_card_attachment` | `projectRoot`, `cardId`, `path` | Link-only: path must exist under the project; does not copy or delete files |
| `dodalu_remove_card_attachment` | `projectRoot`, `cardId`, `path` | Unlink manifest entry only; does not delete files on disk |
| `dodalu_list_card_notes` | `projectRoot`, `cardId` | Timestamped notes from the card sidecar (`docs/dodalu/cards/<id>.notes.json` by default). Does not read or change summary/spec |
| `dodalu_add_card_note` | `projectRoot`, `cardId`, `text` | Append a note. Does not change the card summary or spec Markdown. Buckets cannot have notes |

Board-mutation tools write **content** (`dodalu.json`) and, for effort tools,
**work** (`dodalu.work.json`). Card note tools write sidecar files next to specs
(`<card-id>.notes.json`) and leave `dodalu.json` unchanged. Colors, wallpaper, theme, cosmetic flags, and
shell/session state (`dodalu.ui.json` look seed, AppData look/shell) are out of
scope for MCP. Effort **writes** also require the board flag
`allowMcpEffortWrites` (default off). Agents must not invent estimates or work
entries unless the user explicitly asks.

## Registration

MCP registration is **user-level only** (never project `.cursor/mcp.json` or
`.vscode/mcp.json`). Supported registrars:

- Codex: `~/.codex/config.toml`
- Cursor: `~/.cursor/mcp.json` (`mcpServers`)
- Copilot / VS Code: `%APPDATA%\Code\User\mcp.json` (`servers`)
- Claude Desktop: `%APPDATA%\Claude\claude_desktop_config.json` (`mcpServers`)

See [AgentGuidance.md](AgentGuidance.md) for per-project guidance files.

## CLI smoke console

`RossWright.Dodalu.Mcp.Cli` calls the same `DodaluBoardMcpFacade` without an MCP host
(no AI tokens). Useful for smoke tests and debugging:

```powershell
dotnet run --project src\RossWright.Dodalu.Mcp.Cli
> project C:\path\to\repo
> get-board
```

## Publish / build requirement

Client registration points at `RossWright.Dodalu.Mcp` beside the desktop app
(`RossWright.Dodalu.Mcp.exe` on Windows). On Linux AppImage/`.deb` installs, registration
points at `dodalu-mcp` (runs the AppImage with `--mcp`) so chat clients work when the
Dodalu window is closed. Building `RossWright.Dodalu.App` also builds MCP and
copies it into the app output directory. `.\run.bat` always launches with
`--leave-mcp` so a bin/ preview does not silently rewrite Cursor/Codex MCP paths
away from the installed Dodalu; use the installed app (or launch without that
flag) when you want to register/repair against a local build. Self-contained
ships use `tools/publish-dodalu.ps1` (or publish App + Mcp into the same folder).

Manual end-to-end MCP verification is still outstanding ([backlog.md](backlog.md)).
