# Attachments

Attach screenshots, files, and folders to a card when the work needs more than a title, summary, or spec. Attachments live in your project tree (usually under `docs/dodalu/cards/<card-id>/`) and are listed on the card in `dodalu.json`.

## Add attachments

Open a card’s editor (**Edit card** on the expanded face, or **Edit...** on the card menu) and scroll to **Attachments** under the spec area.

- **Browse (+)** — pick one or more files or folders from your computer.
- **Drag and drop** — onto the attachments area, or onto a card on the board (when that does not start a card move).
- **Paste** — with the card editor open, press **Ctrl+V** when the clipboard holds files or an image. If you are editing the title or summary, paste still attaches to the card instead of putting a path into those fields.

### Copy vs link

- Files **already inside the project** (outside this card’s folder) are **linked** by path (no duplicate copy).
- Files **outside the project** are **copied** into the card’s folder.
- Pasted screenshots are always saved under the card folder.
- Files in the card folder are part of the card: they **copy** with the card (including same-board copy), and are **deleted** when the card is permanently deleted. Soft-archive keeps them. Cross-board copy also copies linked (out-of-folder) paths into the destination card folder.

## Thumbnails and files

Image attachments show as thumbnails. Other files show a short label (for example `PDF`). Folders show a folder icon.

- **Click** a tile to open the file in your OS, or reveal a folder in the file manager.
- **Drag** a thumbnail to reorder attachments in the list.
- **Cover image** (image only) — one image per card can show on the board. Use **Use as cover image** on the thumbnail (or **Hide cover image** to unpin it). Board Settings → Cards → **Cover Image Position** chooses **Over Title**, **Under Title**, or **Under Summary**.
- **Remove (×)** — drops the link from the card. For files Dodalu copied into the card folder, you can choose **Remove link** or **Delete file**. For project-internal links, Dodalu only removes the manifest entry.

If a linked file is missing on disk, the tile shows an error glyph. Removing that link does not ask to delete a file.

On the board, a sole-selected card still shows the cover as a cover. Other attachments appear as clickable thumbnails and links under the summary.

## Spec editor

While editing a spec’s Markdown source:

- **Ctrl+V** — paste an image or file from the clipboard. Dodalu saves or links the file, registers the attachment, and inserts Markdown at the caret (`![name](path)` for images, `[name](path)` for other files).
- **Drag** an attachment thumbnail from the card editor into the spec source — inserts the same Markdown reference at the drop point.
- **Drag** from your file manager into the editor — same rules as paste (copy external files, link in-project paths).

The preview pane renders **local relative image paths** in the spec. File links open when you click them in preview.

Saving the spec is separate from attachments: removing Markdown text does not delete the file; removing an attachment from the list does not edit the spec.

## Board and search

When **Show attachment count** is enabled (board Settings → Cards), cards with attachments other than the cover image show a small count under the summary. A card that only has a cover image does not show the count. Search does not scan attachment file contents—only card title, summary, and optionally spec Markdown when **Include specs** is on (or when board Settings → Board sets card search to **Show, always include specs**).

## Agents (MCP)

External AI clients can list attachment links, add links to existing project paths, and remove links without deleting files. They cannot copy arbitrary external files through MCP—use the Dodalu app for browse, paste, and drop. See [Agents & MCP](agents-mcp.md).

[← Help index](index.md)
