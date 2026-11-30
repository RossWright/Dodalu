# Progress tracking and effort metrics

Locked decisions for this slice. Burndown chart, new-board wizard, and
effort budgeting are separate Release Backlog cards (#00072, #00073, #00076).

## Storage

- Work history lives in project-root **`dodalu.work.json`** (next to
  `dodalu.json`). Shareable content; not look/shell.
- Board feature flags and effort display suffix live in **`dodalu.json`**
  (content).
- Effort tracking defaults **off** (`features.useEffort` or equivalent).
- MCP **write** access to effort/work is a separate `dodalu.json` switch,
  default **off**. Agents must not invent estimates or work entries unless the
  user explicitly asks; even then writes fail unless the switch is on.

## Effort values

- Non-negative only (`>= 0`). Entry allows up to **2 decimal places**.
- Display with minimal decimals: `10`, `1`, `0.5`, `0.25` (never fraction glyphs).
- Collapsed stage strips round effort **up** to whole numbers for space.
- Optional board suffix (`pts`, `hrs`, …) appends after every displayed effort
  number when set.

## Work model

- Each card’s remaining effort is the **latest** estimate from its work log
  (by date/time). No work yet → remaining is the initial estimate.
- **Initial estimate** is conceptually the first work entry at card
  `createdUtc` with **spent = 0** and remaining = that estimate. After any
  real work exists, the “initial” field on the card is locked; if all work
  entries are deleted, remaining resets to that initial and it can be edited
  again.
- Work entry fields (split date/time in data):
  - **date** required (`YYYY-MM-DD` local calendar date)
  - **time** optional (`HH:mm` or null). Preserve “no time provided” as
    `null` — do not invent midnight. When adding, default date+time to now;
    user may clear time.
  - **effort spent** required (`>= 0`; `0` allowed for estimate-only revisions)
  - **est. remaining** required
- Entries are **independent snapshots**. Editing an older entry’s remaining
  does **not** recompute later entries.
- When adding/editing: if spent is filled and remaining is blank, autofill
  `max(0, previousRemaining − spent)`.
- Ordering for “latest remaining”: by date ascending, then time. Null time
  sorts as **start of that local day** so a same-day timed entry can be later.

## UI (this slice)

- **Card face:** effort bubble before the title (same bubble style as stage /
  bucket counts) shows **remaining**. Hover: remaining, total spent, projected
  (spent + remaining), last work (relative time via MetalCore `ToRelativeTime`).
  Optional setting **Hide effort if none set** omits bubbles when there
  is no initial estimate and no work.
- **Bubble click on a card:** opens **Add work** (not burndown). No separate
  “add work” control on the face.
- **Card edit popup:** wider; work table to the right (date/time, spent,
  remaining). Totals show Spent · Remaining · Projected. Add / edit / delete
  entries. Add-work focus lands on spent; Tab to remaining; Enter submits when
  spent + remaining are filled.
- **Stages and buckets:** after the card-count bubble, a second bubble = sum of
  **remaining** for non-archived cards in that stage (including cards inside
  buckets in the stage). Buckets have no effort of their own — only the sum of
  contained cards. Missing effort counts as `0` unless hide-empty is on.

## Out of scope (follow-ups)

- Burndown chart on bubble/history (Release Backlog).
- Interactive new-board wizard including effort as a feature pick (Release
  Backlog). Until then, toggle effort in board Settings → Effort Tracking.
- Effort budgeting mode (#00076).

## MCP (this slice)

- Tools to read/manage effort and work entries when the feature is on.
- Mutations require the MCP effort-write switch (default off) **and** an
  explicit user request in agent guidance.
