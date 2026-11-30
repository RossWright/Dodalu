# Boards page

The Boards page is your home base. It remembers the boards you use so you can return to them without hunting through folders.

## Create a board

The dashed **+** tile opens the new-board wizard:

1. Choose where the board lives (on this computer, a new folder, an existing folder,
   or **Import Trello board from JSON** for a one-step quick board).
2. Name it (template flow only).
3. Pick a **structure** template (stages, tags, and optional starter cards). The preview
   lists stages and tags; stages that include starter cards show **(with *n* cards)**.
4. Pick a **look** template (colors, wallpaper, display flags). When the structure
   template also saved a look, that look is recommended.
5. Tweak board settings, then create.

Dodalu ships with built-in structure templates (such as Default, Todo, and Goals) and
seasonal look themes (such as Spring, Summer, Autumn, Winter, Christmas, and Halloween),
plus any custom templates you save on this computer.

**Trello import** skips the template steps. Pick **Import Trello board from JSON**
on the first screen, choose your export file, then **Create**. Dodalu builds a quick
board using the Trello board name, open lists as stages, open cards (with descriptions,
checklists, and card labels), background colors, and wallpaper when present. To export
from Trello, open your board while logged in and add `.json` to the end of the browser
URL. Unused Trello label colors are not imported — only labels attached to imported
cards become tags (color-only labels are supported).

If you pick an existing folder that already has `dodalu.json`, Dodalu opens that
board instead of creating another.

Save a board you like as a template from the Board panel’s Appearance tab
(**Save as template…**). Templates live on this computer and can include structure,
look, or both. Starter cards copy titles, summaries, and tags only — not specs or
attachments. On an existing board, **Load preset look theme…** applies a saved look
(preview first; undoable). Remove custom templates you no longer need from Boards
**Settings → Custom Themes**.

A Quick Board does not have to stay temporary. Open board editing → **Settings**
and choose **Move to Folder** when you are ready to place it in a project folder.

## Open and arrange boards

Click a tile to open it in the current window. **Ctrl+click** (⌘-click on macOS) opens it in another Dodalu window instead — same as the launch button on the tile. With the keyboard, use **Tab** or the arrow keys to reach a tile, then press **Space** or **Enter**.

Sort from the toolbar: **As Arranged**, **By Name**, **By Last Access**, **By Last Update**, or **By Creation**. Choose **As Arranged** when you want your own order, then drag tiles or press **Ctrl+arrow keys** on a focused tile. Reordering an automatically sorted list switches it to **As Arranged**. Choose the same name or date sort again to flip ↑ / ↓.

The **×** removes a tile from this catalog. It does not delete the board’s files.

## Toolbar

Left to right: **sort**, **settings** (gear), **agents** (robot), then **help**.

- The gear toggles the app **Settings** side panel (theme, updates, custom themes). See [Settings](settings.md).
- The robot manages machine-wide MCP setup for external AI clients. A first-run Agents banner can be dismissed until the next launch. See [Agents & MCP](agents-mcp.md).
- **F1**, **Ctrl+/**, or **?** opens this Boards help page.

[← Help index](index.md)
