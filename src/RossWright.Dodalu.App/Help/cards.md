# Cards

A card is one piece of work. Give it a short title that is easy to scan, then use its summary or spec when the details need more room.

Summaries use a compact Markdown subset: italic, bold, underline, strikethrough, inline code, bullets, numbered lists, and checkboxes (`- [ ]` / `- [x]`). The **?** in the summary editor lists the syntax. Links stay as the text you typed — they are not clickable on the card.

## Create and edit

Hover or focus a stage (or an open bucket) and select the dashed **+** new-card box at the end of its list (the whole box is clickable), or use the stage menu, to add a card. The new card is selected so its expanded face is showing when the editor closes.

**Click a card to select it.** When that card is the only selection, it expands to a read-only view: the full Markdown summary (no character limit), clickable attachment thumbnails and links under the summary, and the card’s notes. A pinned **cover image** stays a cover at the board setting’s position — it is not also listed as a thumbnail. A pencil **Edit card** control appears to the left of **Open Spec** on that expanded face — use it (or **Edit...** on the card menu) to open the editor for title, summary, tags, spec, and attachments. **Open Spec** opens the Markdown pane. Multi-select keeps cards compact.

When card numbers are on, click **#00048** (or use **Copy Card Number**) to copy that reference. In the summary field, **Tab** moves to the next control; **Ctrl+I** inserts a tab character.

**Click a bucket to open it.** Clicking that stage card while the bucket is already open selects it again. When a bucket is the only selection, a pencil **Edit bucket** appears in the top-right of that face. Bucket child counts (when enabled) sit before the card number. **Space** or **Enter** on a focused card selects it the same way as a click; on a focused closed bucket, opens it.

When **Effort tracking** is on for the board, the editor also shows an initial estimate and a work log table (add, edit, or delete entries). The editor’s **stage** dropdown moves the card immediately—including out of a bucket if it was contained. Changes save while the editor is open. **Enter** in the title box closes the editor.

When effort tracking is enabled, each card shows an effort bubble after its number and before tags (unless **Hide effort if none set** and the card has no estimate or work). **Show remaining effort** (default on) and **Show spent effort** control what appears; when both are on the bubble reads like `2 pts 4 pts` with hourglass icons (sand on top = remaining, sand on bottom = spent). Values use plain decimals (`0.25`, not fractions). Buckets use the same aggregate on that meta row. Collapsed stages stack separate remaining/spent bubbles and round those numbers **up** to whole values. Click a card bubble to add work. Stage headers put the card-count bubble before the title; effort and active tag-filter chips sit on the row under the title. Optional **Effort suffix** (default `pts`) is set under board Settings → Effort Tracking.

Move a card by dragging it to another stage or position, or focus it and press **Ctrl+↑/↓** to step among siblings in the same stage or bucket. You can also open its menu and choose **Move to…**, which is handy when the destination is off-screen. To group several cards, select them and choose **Put In Bucket**. See [Buckets](buckets.md).

Drag cards onto another Dodalu window’s stage or bucket to **copy** them there (a card-shaped ghost follows the cursor). Within the same window, drag still **moves**.

## Copy, cut, paste

With one or more cards selected, use **Ctrl/Cmd+C / X / V** or the card context menu (**Cut**, **Copy**, **Paste**, **Copy to…**). Same-board cut moves cards (ids stay the same). Copy always duplicates Spec Markdown and files in the card folder; attachments that are only links to other project paths stay linked on same-board copy and are copied into the new card folder when pasting onto another board. **Copy to…** lists this board’s stages, then **Other boards…**. Context-menu **Paste** goes to the stage, card, or bucket you right-clicked; keyboard paste prefers an open bucket or the selection, then the stage under the pointer. While you are typing in a title, summary, spec, search box, or other text field, **Ctrl+C / X / V** stay with that text. Board edit mode disables these menus.

## Card menu

Right-click a card (or press **Shift+F10** / the Menu key when it is focused) for:

- **Edit...** — the same editor as the pencil
- **Copy Card Number** — `#00048` on the clipboard
- **Cut**, **Copy**, **Paste**, **Copy to…**
- **Put In Bucket** — hidden when the item is already a bucket
- **View Spec** — when the card has a spec
- **Archive** or **Delete** — matching the board’s archive setting
- **Move to…** — other stages
- **Add Tag** / **Remove Tag**

A bucket’s menu uses **Edit Bucket** and **Open Bucket** / **Close Bucket** instead of **Edit...**. See [Buckets](buckets.md).

## Attachments

Screenshots, files, and folders can be attached to a card from the editor (**browse**, **drop**, or **Ctrl+V**), including paste into the title or summary fields (those attach to the card instead of accepting file content). Drag files onto a card on the board to attach when you are not starting a move.

See [Attachments](attachments.md) for thumbnails, reorder, cover image, copy vs link policy, and using attachments in the spec editor.

## Notes

A card can keep timestamped notes for comments and updates. Notes stay separate from the summary and the spec. Select the card to see notes under the summary, or open the card editor. Type a note and choose **+** (or **Ctrl+Enter**). Hover the time for the exact date. Delete a note from the card editor. Notes are saved next to the card’s spec as `<card-id>.notes.json`.

## Select cards

**Click a card** to select it alone (that expands the read-only face). **Ctrl+click** (⌘-click on macOS), or focus a card and press **Ctrl+Space** / **Ctrl+Enter**, toggles it in the selection. **Shift+click** selects a range among siblings in the same stage or bucket.

To select a whole stage, click empty space in that column (or Tab to its header) so the stage is focused, then press **Ctrl+A**. **Ctrl+Shift+A** adds that stage’s cards to whatever is already selected. The stage menu **Select All Cards** does the same as **Ctrl+A**. Those commands take visible top-level items only: a closed bucket counts as one item; cards inside it are not selected.

A new card is selected automatically when you add it, so its expanded face is showing when the editor closes.

**Esc** (after any popup, and after closing an open bucket) clears the selection. Click empty board space outside a stage to do the same, and to clear keyboard focus. Selection is not remembered when you close the board or quit — the next open starts with nothing selected.

Selected cards are highlighted with a border or a fill, depending on **Change color of selected cards** in Appearance. You can then move the group or apply supported menu actions such as tags, archive, move, copy, or cut.

## Archive or delete

Archiving means “keep this, but take it out of active work.” When card archive is enabled, removing a card soft-archives it. How that list appears is a look setting under board Settings → Board: the default **Archive column** on the right (collapsed strip, then expand), a **Trash icon** at the top-right of the board (click or drop to archive), or **Hide archive** (no chrome — archived cards stay in the board file but are not shown).

Drag an archived card back onto a live stage to restore it. Hover an archived card for **Delete forever** when you truly want it gone.

Deleting is permanent. It removes the Spec and files in the card’s folder; links to other project paths are left alone. Soft-archive (when enabled) keeps Spec and folder files so you can restore the card.

Use archive for completed work you may want to revisit. Use delete for mistakes or information you truly no longer need.

[← Help index](index.md)
