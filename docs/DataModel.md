# Data Model

## Authority (content/look/shell split — card #00042)

Board state is split into three layers with different sync/undo rules. See
[dodalu/cards/00042.md](dodalu/cards/00042.md) for the design rationale.

| Path | Role | Sync | Undo |
|------|------|------|------|
| `dodalu.json` (project root) | **Content** — identity, stages, cards, tags, behavioral policy (`useCardArchive`, `useEffort`, `allowMcpEffortWrites`, `effortSuffix`) | Always shareable (commit it) | Yes |
| `dodalu.work.json` (project root) | **Work log** — per-card initial estimate + work entries | Always shareable (commit it) | Yes |
| `dodalu.ui.json` (project root, or AppData shadow when look is not shared) | **Look** — colors, wallpaper file name, theme, cosmetic flags, shared-look bookkeeping | Runtime look; commit when sharing UI | Yes |
| `dodalu.wp.*` (project root, optional) | Published copy of a user wallpaper when sharing look | Opt-in shareable | No (the look file’s wallpaper name is undoable; the image file is not deleted) |
| `shell.json` (AppData, or beside content for quick boards) | **Shell** — open doc, docs back stack, collapsed stages, card-doc pane geometry, agent client prefs | Never shared (gitignore) | Yes |
| `%LocalAppData%\Dodalu\wallpapers\` | One copy of each user-added wallpaper (content hash) | Machine-local | No |
| `docs/dodalu/cards/<id>.md` | Versioned Markdown backing docs | Always shareable | Spec typing uses the editor’s undo. Deleting a card snapshots that card’s spec onto the undo step |
| `docs/dodalu/cards/<id>.notes.json` | Timestamped card notes (sidecar; ignored by older apps) | Always shareable | First notes slice is not on the window undo stack |
| `%LOCALAPPDATA%\Dodalu\project-catalog.json` | Multi-instance open-project discovery for MCP | N/A | N/A |
| App settings (`settings.json`) | Zoom, main-window placement, Help pane, board-edit pane | Machine-local | Yes (same window history) |

Undo/redo is one stack for the window (max 100), not one stack per board. Leaving a board does not clear it. A step stores only the surfaces that gesture changed. Continuous drags share one step; clicks stay separate. A change written outside this window (MCP, another Dodalu window, another machine) on content, look, work, or shell asks before undo.

`dodalu.json` is the live board authority and the unit meant to be committed/synced
(git, Dropbox, etc.) — see
[dodalu/cards/file-based-collaboration.md](dodalu/cards/file-based-collaboration.md).
The project-root `dodalu.ui.json` is the runtime look (commit it to share UI).
Publishing copies a user wallpaper into `dodalu.wp.*` when the image is not already
in the project tree. The built-in default tile is never copied to disk.

Project-tree surface Dodalu maintains: `dodalu.json`, optional `dodalu.work.json`,
optional `dodalu.ui.json`, optional `dodalu.wp.*`, optional per-card
`*.notes.json` sidecars next to specs. Dodalu does **not** create
`.dodalu/`. Specs and other project files must not live under that reserved name.

## `dodalu.json` (content)

Schema version: **7**

### Content vs. look field split

`DodaluState` (the in-memory/runtime shape the UI, undo, and MCP tools work with) is
composed from `dodalu.json` (content) + `dodalu.ui.json` (look) at load time
(`DodaluBoardComposition.Compose`), and split back into the two files on save
(`DodaluBoardComposition.Split`). Stage/tag **identity** (id, title, order) and
**cards** live in content; stage/tag **color/width** and cosmetic display flags live
in look — see field tables below.

### Effort tracking (content + look)

**Content** (board meaning):

```json
{
  "useEffort": false,
  "allowMcpEffortWrites": false,
  "effortSuffix": "pts"
}
```

**Look** (presentation of effort data):

```json
{
  "hideEmptyEffortBubbles": false,
  "showRemainingEffort": true,
  "showSpentEffort": false
}
```

Defaults: effort UI off; MCP effort/work writes off; empty effort bubbles shown
(as `0`) when effort is on. When `hideEmptyEffortBubbles` is true, cards/stages/
buckets with no initial estimate and no work entries omit the bubble. Remaining
effort defaults on; spent defaults off. When both are on, one round bubble shows
amounts like `N pts M pts` with hourglass icons (sand on top = remaining,
sand on bottom = spent); collapsed stages stack those as two bubbles. Work
history lives in `dodalu.work.json` (see below). Suffix defaults to `pts` and
appends to displayed effort numbers when set (clear the field to omit a unit).

Older `dodalu.json` files may still contain the three display flags; on load they
migrate into look and are dropped from content on the next save.

### `useCardArchive` (content — board-meaning flag)

```json
{ "useCardArchive": true }
```

Defaults to `true` when omitted. When `false`, card remove permanently deletes
instead of soft-archiving. This changes board *meaning* (what "removed" means), so —
unlike the rest of the feature flags below — it lives in `dodalu.json`, not look.
Stages are always deleted (never archived).

## `dodalu.work.json` (work log)

Schema version: **1**. Shareable; commit with the board when effort is used.

```json
{
  "schemaVersion": 1,
  "cards": {
    "00022": {
      "initialEstimate": 5,
      "entries": [
        {
          "id": "…",
          "date": "2026-08-20",
          "time": "14:30",
          "spent": 2,
          "remaining": 3
        }
      ]
    }
  }
}
```

`time` may be `null`/omitted when the user did not provide a time. Entries are
independent snapshots (editing an older remaining does not rewrite later rows).
Remaining on the card face is the latest entry by date then time (null time sorts
as start-of-day); with no entries it is `initialEstimate` (else 0).

### Cosmetic display flags (look — AppData `look.json`, optional `dodalu.ui.json` seed)

```json
{
  "useNumbers": true,
  "showTagsOnCards": true,
  "showAttachmentCount": true,
  "showTagFilters": true,
  "showBoardTagFilter": true,
  "useSpecs": true,
  "showStageBucketCardCounts": true,
  "useColumnHeaderCardOps": true,
  "stageTitleOnOwnRow": true,
  "confirmAttachmentCopies": true,
  "hideEmptyEffortBubbles": false,
  "showRemainingEffort": true,
  "showSpentEffort": false,
  "showProjectPath": true,
  "showUndoRedo": true,
  "searchChrome": "toggleSpecs",
  "searchIncludeSpecs": false,
  "archiveChrome": "column"
}
```

Flags default to `true` when omitted. Turning a flag off hides related display UI only;
card data (numbers/tags/specs) is kept. Tag/spec edit and context-menu actions stay available.
`confirmAttachmentCopies` is a project UI (look) preference: when off, attaching files from
outside the project copies them without a confirmation dialog.

| Flag | When off |
|------|----------|
| `useNumbers` | Hide card numbers on card faces (copy menus stay) |
| `showTagsOnCards` | Hide tag chips on card faces |
| `showAttachmentCount` | Hide attachment count chip under card summaries |
| `showTagFilters` | Hide the stage-header tag filter button (“Show Stage Tag Filter Button”) |
| `showBoardTagFilter` | Hide the board tag filter button left of search (“Show Board Tag Filter Button”). Seeded from `showTagFilters` for boards written before the split |
| `useSpecs` | Hide spec document icons on card faces (edit + View Spec stay) |
| `showStageBucketCardCounts` | Hide work-card count bubbles on stage headers and buckets |
| `useColumnHeaderCardOps` | Hide move-all / archive-or-delete-all icons on stage headers (context menu keeps them) |
| `stageTitleOnOwnRow` | Put header action buttons on the title line; long titles truncate instead of overlapping |
| `confirmAttachmentCopies` | Skip the “Save a copy…” prompt when attaching files from outside the project |
| `hideEmptyEffortBubbles` | When effort is on, hide bubbles with no estimate/work |
| `showRemainingEffort` | When effort is on, hide remaining amounts |
| `showSpentEffort` | When effort is on, hide spent amounts |
| `showProjectPath` | Hide the project folder path under the board title (folder boards only; quick boards never show a path) |
| `showUndoRedo` | Hide header Undo/Redo buttons (Ctrl+Z / Ctrl+Shift+Z stay) |

`searchChrome` is a string (unknown values normalize to `toggleSpecs`):

| Value | Meaning |
|-------|---------|
| `toggleSpecs` | Search box plus the Include specs switch (default) |
| `alwaysIncludeSpecs` | Search box only; queries always scan Spec Markdown |
| `neverIncludeSpecs` | Search box only; queries never scan Spec Markdown |
| `hidden` | Hide the search box and Include specs switch. The board tag-filter button stays if `showBoardTagFilter` is on |

`searchIncludeSpecs` (default `false`) is the sticky state of the header Include specs
switch, so the choice survives app restarts. It is only read in `toggleSpecs` mode; the
forced modes ignore it without erasing it. The Board panel never edits this value — the
header switch writes it.

`archiveChrome` is a string (unknown values normalize to `column`). It only applies when content `useCardArchive` is on:

| Value | Meaning |
|-------|---------|
| `column` | Docked Archived column / collapsed strip (default) |
| `icon` | Trash icon at the top-right of the board canvas; click expands the archive column; collapse returns to the icon. Drop a card on the icon to archive |
| `hidden` | No archive chrome. Cards still archive via menus; they are not visible until chrome is shown again |

### Card preferences

| Field | Layer | Default | Notes |
|-------|-------|---------|-------|
| `specDocumentsDirectory` | content | `docs/dodalu/cards` | Project-relative folder for newly created card specs |
| `summaryDisplayLength` | look | `160` | Max plain-text characters of summary shown on card faces (20–2000). Stored summary is unbounded and may include Markdown |

### Appearance (look — AppData `look.json`, optional `dodalu.ui.json` seed)

```json
{
  "backgroundColor": "#1b1f24",
  "cardBackgroundColor": "",
  "cardForegroundColor": "",
  "bucketColor": "",
  "bucketForegroundColor": "",
  "changeSelectedCardColors": false,
  "selectionColor": "#fec33d",
  "selectionForegroundColor": "",
  "wallpaperFile": "bg_tile.png",
  "wallpaperMode": "tile",
  "columnOpacity": 0.8
}
```

Wallpaper modes: `tile`, `center`, `fit`, `zoom`, `stretch`.

`backgroundColor` is the board plate behind wallpaper. Empty keeps the current
theme (`#1b1f24` dark, `#f5f7fa` light).

`selectionColor` is selected-card chrome. Empty keeps brand yellow `#fec33d`.
`changeSelectedCardColors` (default `false`) chooses the chrome style: when
false, `selectionColor` is a 2px border and selected cards keep their card
colors; when true, `selectionColor` is the fill and
`selectionForegroundColor` is the text ink. Empty foreground in fill mode
picks contrasting ink for the fill. Boards-page tiles always use a border
outline and ignore this flag.

`cardBackgroundColor` and `cardForegroundColor` paint ordinary cards. Empty
keeps the current theme (`#1c2128` / `#f7f9fc` dark, `#ffffff` / `#18202b` light).

`bucketColor` is the fill for bucket cards and the open-bucket pane. Empty keeps
the current theme fallback (`#14191f` dark, `#e8edf3` light).
`bucketForegroundColor` is optional bucket text ink; empty keeps the card
foreground.

`columnOpacity` is stage background opacity from `0.0` (transparent) to `1.0`
(opaque). New boards default to `0.8` (80%).

`wallpaperFile` may be a project-relative path (including root-level
`dodalu.wp.<ext>`), a hash filename under AppData `wallpapers/`, or the built-in
default (`bg_tile.png`, never copied to disk). Publishing shared look copies a
user wallpaper into `dodalu.wp.<ext>` when it is not already in the project tree.

### Theme (look)

`themeMode` (`system` / `light` / `dark`) lives on `dodalu.ui.json`, not content.

### Stages (`stages`) — split across content + look

| Field | Layer | Notes |
|-------|-------|-------|
| `id` | content | Stable kebab-case id |
| `title` | content | Display title |
| `index` | content | Stage order |
| `backgroundColor` | look | Hex `#RRGGBB` or `#RRGGBBAA` |
| `width` | look | Card-stack width: `1`, `2`, or `3` (default `1`). Cards pack into the shortest stack so uneven heights stay balanced |

Default new-project stages: **To Do**, **Doing**, **Done**.

### Tags — split across content + look

Project-level catalog in `tags[]`:

| Field | Layer | Notes |
|-------|-------|-------|
| `id` | content | Stable kebab-case id |
| `title` | content | Display label (max 24 characters) |
| `color` | look | Hex `#RRGGBB` or `#RRGGBBAA` used for board chips |
| `showOnCards` | look | When `false`, hide this tag’s chip on card faces. Null / omitted means show. Does not remove the tag from cards, filters, or menus |

Array order in `tags[]` is the catalog display order (filters, pickers, Tags
tab, and chips on cards). Drag rows on the Tags tab (or Ctrl+↑/↓ on the grip)
to reorder. A card’s `tags` list is membership only; chip order follows the
catalog. Use the eye toggle on each Tags-tab row to hide that tag’s chip on
cards without filtering those cards out.

Manage the tag catalog on the Board panel **Tags** tab (or via the gear on the
tag filter / card tag picker). Deleting a tag removes it from every card.
Creating a tag in the card edit dialog auto-picks an unused swatch color; the
Tags tab is where colors can be changed (including duplicates).

### Cards (content — `dodalu.json`)

| Field | Notes |
|-------|-------|
| `id` | Stable numeric id, zero-padded to at least 5 digits (`00001`), from `nextCardNumber` |
| `title` | Max 80 characters |
| `kind` | `card` (work item) or `bucket` (container that holds cards, never buckets) |
| `parent` | Exactly one parent: `{ "type": "stage", "id" }` or `{ "type": "bucket", "id" }`. Nested cards do not store a stage. |
| `summary` | Optional; card-only; no storage length limit (card face shows a short truncated preview) |
| `index` | Sort order among siblings that share the same parent |
| `tags` | Optional list of `tags[].id` (max 12); shown as chips above the title |
| `backingDoc` | Project-relative Markdown path; unused on buckets |
| `isArchived` | Soft-archive flag; hidden from normal stages when true |

Schema 5 boards migrate `stage` → `parent: { type: "stage", id }` on load and drop `stage` on write.

Board-level `nextCardNumber` (integer, default `1`) is advanced atomically with each
card create inside the same `dodalu.json` write.

Archived items keep their parent. Archived cards may retain a parent stage id from a
removed stage until restored.

## Backing documents

New cards get a plain Markdown file:

```markdown
# Card title

Optional summary text.
```

Dodalu does not inject structured section templates. The docs pane shows a
readonly MarkView preview by default; a pencil toggle opens in-app source edit
beside a live preview. The pane title link still opens the file in the
configured external editor.

## Card notes

Work cards may have timestamped notes. Notes are **not** stored in `dodalu.json`
and are **not** written into the card summary or spec Markdown. Each card’s notes
live in a sidecar next to the default spec path:

`docs/dodalu/cards/<id>.notes.json` (or the board’s spec documents folder)

```json
{
  "schemaVersion": 1,
  "cardId": "00042",
  "notes": [
    {
      "id": "…",
      "createdUtc": "2026-12-29T20:00:00.0000000Z",
      "text": "Called the vendor."
    }
  ]
}
```

Older Dodalu builds ignore these files and still open `dodalu.json`. Deleting a
card permanently also deletes its notes sidecar.

## Identity in `dodalu.json`

```json
{
  "projectId": "my-board",
  "displayName": "My Board",
  "createdUtc": "2026-01-15T12:00:00Z"
}
```

`projectId`, `displayName`, and `createdUtc` are authoritative in content.
Theme lives in `dodalu.ui.json`. Shell chrome lives in `shell.json`.

## AppData shell session (never shared)

`shell.json` beside `dodalu.json`:

```json
{
  "docsPaneOpen": true,
  "currentDocument": { "cardId": "00042", "relativePath": "docs/dodalu/cards/00042.md" },
  "documentBackStack": [],
  "collapsedStageIds": ["done"],
  "cardDocument": { "placement": "right", "leftWidth": 640, "rightWidth": 640 },
  "agentClients": {
    "enabledClients": ["codex", "cursor", "copilot", "claude"],
    "guidanceVersion": 8
  }
}
```

Everything here is **machine-local**: open docs pane path (+ card id), docs back
stack, collapsed-stage view state, card-document pane geometry
(placement/widths/floating position+size), and enabled agent clients
(guidance version). Card selection is in-memory only and is not restored on
open.

Archived visibility is session-only (not stored anywhere); each project open
starts with Archived closed.

`collapsedStageIds` is presentation-only: those stages render as a thin strip (card
count + sideways title when set) until expanded. Empty stage titles are hidden
outside board edit mode; edit mode shows a muted `(Untitled)` placeholder. Board edit
mode always shows stages expanded; exit restores the saved collapse state.

Enabled clients drive guidance refresh prompts. MCP registration itself is
user-level; see [AgentGuidance.md](AgentGuidance.md) and [McpToolSpec.md](McpToolSpec.md).
Agents read tags from `get_board` / `list_cards` / `list_tags`, and assign or
remove them with create/update card (`tags`, `addTags`, `removeTags`).

## Shared UI preferences (`dodalu.ui.json` seed)

A board can optionally publish its AppData look out to a project-root
`dodalu.ui.json` (wallpaper: project-relative path, built-in default, or
`dodalu.wp.<ext>` only for external images) so teammates can adopt the same
cosmetics. Separate from `dodalu.json` content sync. See the board-edit flyout's
"Shared UI preferences" section and [dodalu/cards/00042.md](dodalu/cards/00042.md).
