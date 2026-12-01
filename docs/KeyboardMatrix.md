# Keyboard vs mouse action matrix

How to do each user-visible action with the mouse, and with the keyboard only.
Keys use Windows/Linux **Ctrl**; on macOS use **⌘** in place of Ctrl unless noted.

**Focus:** yellow ring on the active control. **Tab** / **Shift+Tab** walk Tab order.
**Arrows** move among nearby focus targets (on the board, among cards and stage
headers). **Space** / **Enter** activate. **Esc** closes the top popup, then the
focused pane.

---

## Boards page

| Action | Mouse | Keyboard only |
|--------|--------|----------------|
| Move among tiles and chrome | Click | Tab / arrows |
| Open board in this window | Click tile | Focus tile, Space/Enter |
| Open board in a new window | Click ⧉→ on tile, or Ctrl+click tile | Tab to ⧉→, Space/Enter |
| Remove tile from catalog | Click × | Tab to ×, Space/Enter |
| Open project folder | Click path link | Tab to path, Space/Enter |
| Reorder tiles | Drag tile (locks As Arranged) | Focus tile, **Ctrl+←/→** (±1) or **Ctrl+↑/↓** (by row) |
| Quick Board | Click Quick Board | Tab to Quick Board, Space/Enter; type name, Enter |
| Project Folder | Click Project Folder | Tab to Project Folder, Space/Enter; folder picker |
| Sort catalog | Click sort, pick a mode | Tab to sort, Space/Enter, Tab/arrows in popup, Space/Enter |
| Settings (theme/updates) | Click gear | Tab to gear, Space/Enter |
| Agents (machine MCP) | Click Agents | Tab to Agents, Space/Enter |
| Help | Click ? | Tab to ?, or **F1** / **Ctrl+/** |
| MCP install / dismiss | Click Install / × | Tab to those buttons |
| Dismiss Quick Board / settings popup | Click outside | **Esc** |

---

## Board header / chrome

| Action | Mouse | Keyboard only |
|--------|--------|----------------|
| Back to Boards | Click Back | Tab to Back, Space/Enter |
| Open Boards in a new window | Ctrl+click Back | — |
| Rename project | Click title (board-edit on) | Board-edit on, Tab to title, Space/Enter; type, Enter (Esc cancels) |
| Undo / Redo | Click buttons (right of title) | **Ctrl+Z** / **Ctrl+Shift+Z** |
| Filter board by tags | Click tag button (left of Search) | Tab to tag button, Space/Enter; Tab/Space chips; Esc |
| Search cards | Type in search box; Search / Enter | Tab to search, type; Enter applies; × clears |
| Include specs in search | Toggle switch | Tab to switch, Space |
| Edit board (structure + right Board panel) | Click edit-board | Tab to edit-board, Space/Enter; toggle again to close (no float/close chrome) |
| Agents (project MCP) | Click Agents | Tab to Agents, Space/Enter |
| Help | Click ? | Tab to ?, or **F1** |
| Open project folder | Click path under title | Tab to path, Space/Enter |
| UI zoom | Status slider / + / − / wheel | Tab to zoom controls; **Ctrl++** / **Ctrl+-** / **Ctrl+0** |

---

## Board surface

| Action | Mouse | Keyboard only |
|--------|--------|----------------|
| Focus a card | Click card | Tab / arrows among cards and stage headers |
| Clear keyboard focus (hide Tab-pinned stage actions) | Click empty board / column body | **Esc** (after popups / open bucket) |
| Edit card | Click / double-click card | Focus card, Space/Enter |
| Multi-select cards | Ctrl-click toggle; Shift-click range | Focus card, **Ctrl+Space** or **Ctrl+Enter** to toggle. Shift-range still mouse-only |
| Reorder card among siblings | Drag card | Focus card, **Ctrl+↑/↓** (same stage or bucket) |
| Open card menu (move, archive, tags, copy #) | Right-click card | Focus card, **Shift+F10** or Menu |
| Copy card number | Click number | Tab to number, or card menu |
| Open spec / docs pane | Click doc icon | Tab to doc icon, or card menu View Spec |
| Add card | Hover/focus stage or open bucket, click dotted + card at end | Focus stage/bucket so ghost + appears, Tab to it, Space/Enter; or stage menu |
| Add bucket | Stage menu **Add Bucket** | Focus header, **Shift+F10**, Add Bucket |
| Put selected cards in a bucket | Card menu **Put In Bucket** | Multi-select, **Shift+F10**, Put In Bucket |
| Open / close a bucket | Click count + arrow row | Focus bucket, Tab to the arrow row, Space/Enter; **Esc** closes the split |
| Edit a bucket | Click the bucket face | Focus bucket, Space/Enter |
| Add card inside an open bucket | Hover/focus bucket pane, click dotted + card | Tab to ghost +, Space/Enter |
| Collapse / expand stage | Click header / collapsed strip | Focus header or strip, Space/Enter |
| Filter stage | Click filter on header | Focus header (reveals filter), Tab to filter |
| Stage menu | Right-click stage | Focus header, **Shift+F10** / Menu |
| Edit stage | Click edit (board-edit) or menu | Board-edit: Tab to edit; or stage menu |
| Move stage left/right | Click chevrons (board-edit) | Board-edit: Tab to chevrons |
| Drag-reorder stage | Drag grip | Chevrons (same result) |
| Stage width 1–3 | Drag splitter | Edit Stage → Width combo |
| Show Archived | Click Archived strip on the right | Tab to Archived strip, Space/Enter |
| Hide Archived | Click Archived title | Tab to Archived title, Space/Enter |
| Delete all archived | Hover Archived, click trash | Archived expanded: Tab to header then to trash, Space/Enter |
| Focus / restore archived card | Click card | Tab/arrows onto archived cards; menu / drag-to-stage to restore |

---

## Card edit popup

| Action | Mouse | Keyboard only |
|--------|--------|----------------|
| Title / summary | Click field | Tab; Tab/Shift+Tab leave summary (**Ctrl+I** inserts a tab) |
| Change stage | Click stage dropdown | Tab to stage, Space/Enter, pick a stage |
| Add / remove tags | Click chips / + Add | Tab to chips; Space/Enter add or remove; Delete/Backspace removes |
| Board tags | Click gear in add-tag popup (opens Board → Tags) | Tab to gear |
| Browse / clear spec | Click … / × | Tab to those buttons |
| Archive / delete | Click trash | Tab to trash |
| Markdown help | Click ? | **F1** while summary focused |
| Close | Click outside | **Esc** (nested popups first); **Enter** from title |

---

## Panes (Help, Card Document) and Board panel

| Action | Mouse | Keyboard only |
|--------|--------|----------------|
| Open Help | Click ? / F1 | **F1** or Tab to ? |
| Open / close Board panel | Edit-board toggle | Tab to edit-board, Space/Enter (fixed right dock; no float) |
| Open Card Document | Spec icon / menu | Tab to spec icon or menu |
| Move into pane | Click in pane | Focus moves in on open; Tab inside |
| External editor (spec) | Click pane title | Tab to underlined title, Space/Enter |
| Dock / float / close (Help, Card Document) | Title-bar buttons | Tab to those buttons; **Esc** closes pane (after popups) |
| Resize Help / Card Document dock | Drag splitter | No keyboard twin (float + window size, or leave default) |
| Help back | Click back | Tab to back |
| Save spec source | — | **Ctrl+S** in source editor |

---

## Board appearance pane

| Action | Mouse | Keyboard only |
|--------|--------|----------------|
| System Theme, opacity, wallpaper mode | Click controls | Tab / arrows, Space/Enter, sliders keep arrows when focused |
| Center stage titles (Settings) | Click switch | Tab to switch, Space |
| Board / card / bucket / selection colors | Expand section, click swatch | Tab to expander, Space/Enter, then Tab to swatches |
| Change color of selected cards | Click switch | Tab to switch, Space |
| Reset a color to theme default | Click the Theme swatch | Tab to Theme, Space/Enter |
| Share appearance in project folder | Click switch | Tab to switch, Space |
| Load preset look theme | Click button, pick template, Apply | Tab to button, Space/Enter; Tab list / Apply; Esc cancels |
| Save as template | Click button, set options, Save | Tab to button, Space/Enter; Tab fields; Esc cancels |
| Move to Folder (Settings, Quick Board) | Click button | Tab to button, Space/Enter |
| Wallpaper thumb / None / + | Click thumb | Tab to thumb, Space/Enter |

---

## Dialogs & flyouts

| Action | Mouse | Keyboard only |
|--------|--------|----------------|
| Confirm / cancel | Click buttons | Tab, Space/Enter; **Esc** cancels (confirm dialogs) |
| Color swatch / custom | Click swatch | Tab, Space/Enter |
| Tags tab add/rename | Type + click | Type, Enter to add; Tab among rows |
| Reorder tags | Drag grip | Focus grip, **Ctrl+↑/↓** |
| Git ignore prompt | Click Yes / No / Ask | Tab + activate; Esc = Ask next time |

---

## Intentionally mouse-only (or weaker keyboard)

| Action | Why |
|--------|-----|
| Shift-click range select | Ctrl+Space toggles one card; range is still mouse |
| Drag cards onto a header (insert first) | Move to… then reorder; no prepend chord yet |
| Dock splitter width | Use float, or accept default dock width |
[← Keyboard shortcuts card](dodalu/cards/keyboard-shortcuts.md)
