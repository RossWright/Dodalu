# Effort budgeting mode

Sub-mode of #00022 progress / effort tracking. Ships after the base work-log
slice; does not replace remaining-effort bubbles — it reframes the initial
estimate as a **budget** and adds projected / status signaling.

## Mode switch

- Board feature (or sub-flag under effort) enables **effort budgeting**.
- When off: keep today’s labels and lock behavior from #00022
  (“Initial effort estimate”, locked once work exists).
- When on: UI and aggregates below apply. Runaway settings UI only appears when
  budgeting is on.

## Effort budget (card)

- Label the field **Effort Budget** (not “Initial effort estimate”).
- Budget stays editable after work is logged — **no lock**.
- Same numeric rules as #00022 (`>= 0`, up to 2 decimal places, display /
  suffix formatting unchanged).

## Card metrics

- **Spent** — sum of work-entry spent (unchanged).
- **Remaining** — latest remaining from the work log (unchanged).
- **Projected effort** — `spent + remaining`.
- **Status** (exactly one):

| Status | Condition |
|--------|-----------|
| *(no status / hidden)* | No budget set **and** no work logged → no effort bubble |
| **off budget** | No budget set **and** spent &gt; 0 |
| **on-budget** | Budget set **and** projected ≤ budget |
| **over-budget** | Budget set **and** projected &gt; budget **and** projected ≤ budget × runaway factor |
| **runaway** | Budget set **and** projected &gt; budget × runaway factor |

## Runaway factor

- Board setting: **runaway factor** (multiplier), default **2**.
- Only shown in board settings when effort budgeting is enabled.
- Example: budget `6`, factor `2` → over-budget until projected &gt; `12`, then
  runaway.

## Bubbles (cards)

Color-code the effort bubble by status:

| Status | Color |
|--------|--------|
| hidden | no bubble |
| off budget | orange |
| on-budget | green |
| over-budget | yellow |
| runaway | red |

Bubble value remains **remaining** (or confirm at implement time if projected
is clearer — prefer remaining unless product says otherwise). Hover / tooltip
should surface budget, spent, remaining, projected, and status.

## Stages and buckets

- **Budget (sum)** — sum of child card budgets (and nested cards in a bucket;
  stage sums top-level cards + cards inside buckets in that stage).
- **Projected (sum)** — sum of child `spent + remaining`.
- Status uses the same rules against those sums (including off-budget when
  sum of budgets is 0/unset but spent exists; runaway uses the board factor).
- Stage / bucket effort chrome (existing remaining-style bubbles) is
  **color-coded by that aggregate status**.

## Out of scope here

- Burndown chart → #00072
- New-board wizard defaults → #00073
- Changing the work-entry model itself (date/time/spent/remaining)

## Open questions

- Exact feature flag shape (`useEffortBudgeting` vs enum mode on `useEffort`).
- Whether stage/bucket bubble shows remaining sum, projected sum, or both.
- Empty budget vs explicit `0` budget (treat both as “no budget” for status?).
