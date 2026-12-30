# Project Directives

## Collaboration Roles

The human owning Dodalu product direction is the user. The assistant role in
this repository is developer/architect collaborator unless another role is
explicitly assigned.

The user owns product direction, workflow intent, and whether the result feels
useful.

## Product Boundary

Dodalu is a reusable desktop kanban app for manually managing stages and
cards. Avoid product-specific assumptions in app code. Any real repository may
be opened as a Dodalu project.

Dodalu owns the board UI, root `dodalu.json` content, AppData look/shell shadows,
card backing Markdown documents, board appearance settings, and an optional
external MCP server for board tools. It does not host agent chats, role inboxes,
or in-app agent runtimes.

## Deterministic Core

Prefer deterministic code for:

- board and card state transitions;
- stage and appearance configuration;
- Avalonia board presentation from JSON state;
- backing Markdown document ensure/open;
- validation of board schema and field limits;
- MCP board tool handlers and project catalog registration.

## Git Boundary

Git should version source, tests, assets, and durable docs. Git should not be
the live workflow database.

Shareable board content is root `dodalu.json` (commit it). Look is project-root
`dodalu.ui.json` (commit to share UI). Shell is `shell.json` beside it (do not
commit). User wallpapers live once under `%LocalAppData%\Dodalu\wallpapers\`.
Optional `dodalu.wp.*` is a published wallpaper sidecar. The Avalonia UI is the
primary board presentation. Markdown backing docs live in the project tree
(usually under `docs/dodalu/cards/`). The Avalonia docs pane previews them and
can edit source in-app; an external editor link remains available.

## External MCP

`RossWright.Dodalu.Mcp` is a slim stdio server. Board tools require `projectRoot`.
Registration is user-level only (Codex, Cursor, Copilot/VS Code, Claude Desktop).
The desktop app can register clients and write per-project guidance.
See `docs/McpToolSpec.md` and `docs/AgentGuidance.md`. Manual MCP E2E is still
outstanding (see `docs/backlog.md`).

## Implementation Style

Keep the spine small:

1. Avalonia shell and project open / known-boards catalog.
2. `dodalu.json` content load/create + AppData look/shell.
3. Board state schema (stages, cards, appearance).
4. Kanban board rendering from JSON state.
5. Card document pane (Markdown preview + optional in-app source edit + external edit link).
6. Board settings for stages, appearance, and agent clients.
7. Card create/edit/move.
8. Optional external MCP + per-project agent guidance.

Keep commits focused. Add tests for schema and transition behavior as soon as
executable code exists.

## Testing Expectations

Prefer automated tests for board schema, card moves, document ensure, settings
persistence, MCP JSON-RPC tools, project catalog behavior, and MCP client
adapters. Manual checks (including `RossWright.Dodalu.Mcp.Cli`) are for user verification
only — they should not be the first place a scenario is covered. User-visible
workflows still matter in the app: open a project, move a card, open a document,
change board settings, register MCP clients.
## Documentation

Keep product/design docs under `docs/`. Preserve design conflicts and open
questions explicitly instead of smoothing them away.

**Continuing work:** start at [`docs/CurrentState.md`](docs/CurrentState.md)
(handoff map, git reality, key files, known gaps). Installer/updates:
[`docs/Installer.md`](docs/Installer.md), IT switches
[`docs/IT.md`](docs/IT.md), signing later
[`docs/AzureTrustedSigning.md`](docs/AzureTrustedSigning.md). Then
[`docs/McpToolSpec.md`](docs/McpToolSpec.md) and
[`docs/AgentGuidance.md`](docs/AgentGuidance.md) for MCP. Use
[`docs/backlog.md`](docs/backlog.md) for priorities.

<!-- dodalu:mcp-begin -->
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

Guidance version: 13
<!-- dodalu:mcp-end -->
