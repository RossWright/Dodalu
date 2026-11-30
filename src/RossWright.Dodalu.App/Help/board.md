# Using a board

A board shows work moving through stages. Cards are the work; stages are the places that work sits. Most of your day can be as simple as adding a card and moving it when its status changes.

The board title appears on the left. For a folder board, the project path under the title opens that folder (hide the path under board Settings → Board). **Back** returns to the Boards page. **Ctrl+click** Back (⌘-click on macOS) opens the Boards page in a new Dodalu window and leaves this board open. The window title shows `Dodalu: [Board Title]` while a board is open.

## Useful board controls

**Undo** and **Redo** cover one window history: cards, stages, tags, appearance, work log, collapsed stages, pane placement, window zoom, and window position. A drag (opacity, zoom, pane, window) is one step; a click is its own step. **Ctrl+Z** and **Ctrl+Shift+Z** work even on the Boards page, and still work if you hide the header buttons under board Settings → Board. Spec editor text uses the editor’s own undo while that editor is focused. A change from MCP, another window, or another machine asks before undo. Undoing a wallpaper choice puts the previous file name back; it does not delete the image from the wallpaper library.

The tag button left of **Search** filters the whole board with chips (including **Untagged**, **Select all**, and **Select none**); hide the button with **Show Board Tag Filter Button** under board Settings → Board. Use the centered **Search** box to find cards by title or summary (it waits about a second while you type, or press Search / Enter). **Include specs** also scans Spec Markdown, and your choice sticks with the board across app runs. Board Settings → Board → **Card search** can instead force **Show, always include specs** or **Show, always exclude specs** (no switch), or **Hide Card Search**. While the Board panel is open for structural editing the search box stays on screen but is disabled — that way you can see the Card search setting take effect as you change it — and it becomes usable again when you close the panel. A [bucket](buckets.md) stays visible when it or any card inside it matches. Clear with the × in the search box.

Copy, cut, and paste selected cards with **Ctrl/Cmd+C / X / V**, the card menu, or **Copy to…**. Drag cards onto another Dodalu window to copy them. Details are under [Cards](cards.md).

**Archived** appearance is a look setting (Settings → Board) when **Archive removed cards** is on: the default **Archive column** docks on the right (collapsed strip; click to expand; click the title to collapse). **Trash icon** puts a trash control at the top-right of the board canvas — click it to expand the column, or drop a card on it to archive; collapsing the column returns to the icon. **Hide archive** removes that chrome; cards still archive from menus, but you cannot browse them until you show chrome again.

## Board panel

Select the edit-board control (gear) to open the **Board** panel docked on the right, under the board header, and enable structural editing. From there you can rename the board, adjust its look (including **Load preset look theme…** and **Save as template…**), and add, edit, remove, or reorder stages. Tabs are **Appearance**, **Tags**, and **Settings**.

- **Tags** manages the board’s tag catalog (create, rename, recolor, reorder, and hide a tag’s chip with the eye without filtering those cards).
- **Settings** controls board chrome (project path, Undo/Redo, search, archive appearance), stage and bucket counts, tag chips/filters, card numbers, attachment count, **Cover Image Position**, summary length, specs, **Archive removed cards**, and **Effort Tracking**. Quick boards also show **Move to Folder**.

Select the edit-board control again when you are finished — that is how you dismiss the panel (there is no separate close button).

## Agents on a board

The robot button opens the **Agents** side panel for this project’s agent guidance (MCP registration for the board’s folder). Close it with **Done**, or open board editing (which closes Agents). This is different from the robot on the Boards page, which handles machine-wide MCP client setup. See [Agents & MCP](agents-mcp.md).

The status bar shows board stats and **UI zoom** (− / slider / +). **Ctrl++**, **Ctrl+-**, **Ctrl+0**, and **Ctrl+wheel** zoom the same way.

Press **F1** or **Ctrl+/** to open this board help page. Press **Esc** to close the top popup first, then an open bucket, then the card selection and board keyboard focus. See [Cards](cards.md) for select-all and multi-select.

[← Help index](index.md)
