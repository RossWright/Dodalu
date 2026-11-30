# Appearance

A board is easier to use when its structure is clear and its background is comfortable. Select the edit-board control (gear) to open the docked **Board** panel, then use the **Appearance** tab.

## Appearance tab

On **Appearance** you can:

- Choose a **wallpaper** and wallpaper mode (**Tile**, **Center**, **Fit**, **Zoom**, or **Stretch**)
- Set **stage opacity** (also applies to open-bucket columns)
- Pick a **System Theme** (System, Light, or Dark) for this board’s chrome
- Set board, card, open-bucket, bucket-card, and selection **colors**
- Turn on **Share appearance in project folder** (folder boards only)
- **Load preset look theme…** — apply a saved or built-in look template (colors, wallpaper, stage/tag colors, system theme) to this board. Preview the look before applying. **Undo** / **Ctrl+Z** restores the previous look
- **Save as template…** — capture this board’s structure and/or look into a local template library for the new-board wizard. Starter cards omit specs and attachments

These choices affect presentation, not your cards or workflow. Loading a preset keeps this board’s feature switches (effort, specs, counts, and so on) as they are.

Color settings are collapsed. Each header shows the setting name and a small swatch of the current color; expand a section to pick a new one. Use the **Theme** swatch to return that color to the current theme default.

- **Board Background Color** sits behind the wallpaper. Empty (the **Theme** swatch) follows light or dark.
- **Card Background Color** and **Card Foreground Color** paint ordinary cards. Empty values follow the current theme.
- **Open Bucket** colors paint the open-bucket column and the bucket card left in the stage while it is open. **Bucket Card** colors paint closed bucket faces. Empty values follow the current theme.
- **Change color of selected cards** chooses how selection looks on the board. Boards-page tiles always use a yellow outline and ignore this setting.
  - On: selected cards fill with **Selection Background Color** and use **Selection Foreground Color** for text. Empty background keeps brand yellow; empty foreground picks contrasting ink.
  - Off: selected cards keep their card colors and use **Selection Border Color**. Empty keeps brand yellow.

## Templates library

Built-in look and structure templates ship with Dodalu. Custom templates you save live on this computer and appear in the new-board wizard and in **Load preset look theme…**. Remove custom themes from the Boards page **Settings → Custom Themes** panel. See [Settings](settings.md) and [Boards page](boards.md).

## Tags tab

The **Tags** tab is the catalog (create, rename, recolor, reorder, and hide a chip with the eye). See [Tags](tags.md).

## Settings tab

The Board panel’s **Settings** tab controls what appears on the board, cards, and headers. The **Board** group covers project path, Undo/Redo buttons, the board tag filter button, card search (including whether Specs are included), and archive column vs trash icon vs hidden. Other groups cover card numbers, tag chips, the stage tag filter button, spec icons, attachment count, **Cover Image Position**, stage actions, stage/bucket count bubbles, summary preview length, **Archive removed cards**, and **Effort Tracking** (including whether agents may change effort).

Quick boards that live only on this computer show **This board lives on this computer with Dodalu** and **Move to Folder** at the top of Settings. After you move a board into a project folder, **Share appearance in project folder** becomes available on Appearance.

## Share the board’s look

Appearance normally stays on this computer in Dodalu’s AppData. This lets each person choose a comfortable look without changing the shared board.

For a folder project, turn on **Share appearance in project folder** when the team should see the same presentation. Dodalu publishes those settings as `dodalu.ui.json` in the project and may add a `dodalu.wp.*` wallpaper sidecar when needed.

Turn the switch off to unshare the look. Dodalu moves the preferences back to this computer and removes the published UI files. If a teammate publishes a newer shared look, Dodalu may ask whether you want to use it.

[← Help index](index.md)
