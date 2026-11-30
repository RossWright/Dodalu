# Specs

A spec is a Markdown document attached to a card. Use one when a short card summary is not enough—for requirements, meeting notes, a checklist, research, or links related to the work.

Specs are real `.md` files, usually stored under `docs/dodalu/cards/`. This keeps longer documentation useful outside Dodalu and lets it live with a folder project. You can change that folder under board Settings → Cards → **Spec documents folder**.

## Add or open a spec

In the card editor, choose **Add a spec for this card** to create a default document from the title and summary. **…** lets you select or create another Markdown file in the project. **×** (**Clear spec**) unlinks or deletes that file.

Open the document from the spec icon on the card, **View Spec** on the card menu, or **Open Spec** on an expanded card. The document pane starts in preview mode. Use the pencil to switch to source editing when you want to change the Markdown, and press **Ctrl+S** to save (the editor also autosaves). Click the pane title to open the file in your configured external editor. **Back** in the pane returns to the previous spec you opened. **F1** while the editor is focused opens Markdown syntax help for the spec, not the board help page.

## Images and files in the editor

In **edit** mode, the left pane is the Markdown source:

- **Ctrl+V** — when the clipboard holds an image or files, Dodalu attaches them to the card (same copy/link rules as [Attachments](attachments.md)) and inserts a Markdown reference at the caret. Images use `![label](relative-path)`; other files use `[label](relative-path)`.
- **Drag** an attachment thumbnail from the card editor into the spec source to insert that reference.
- **Drag** files from your file manager into the editor to attach and insert.

The **preview** pane on the right renders local relative images from the project. Click file links in preview to navigate within Dodalu when the target is a project document.

Plain text paste still works when the clipboard is not an image or file payload.

## Unlink or delete

**Clear spec** gives you two different choices:

- **Dissociate** removes the link from the card but leaves the file on disk.
- **Delete file** removes both the link and the Markdown file.

A deletion performed through Dodalu can be undone with **Ctrl+Z**; Dodalu restores the card link and recreates the saved file contents.

Attachment files in the card folder follow the [Attachments](attachments.md) remove rules—they are not deleted when you clear or delete only the spec link.

[← Help index](index.md)
