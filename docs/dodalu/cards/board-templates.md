# Board templates (save from board)

Phase 1 of the New Board Wizard work (#00088). Users save a board they like as a
named template, then pick it when creating boards (#00073).

## Out of scope for starter cards

Templates may include **starter cards** (title, summary, tags, kind/parent/index).
They do **not** include:

- Spec / backing Markdown files
- Attachments (manifest or files)

Keep templates simple; card docs and attachments are created after the board exists.

## AppData layout

```
%LocalAppData%/Dodalu/templates/<template-id>/
  template.json          # name, slices, timestamps
  dodalu.json            # structure slice (when hasStructure)
  dodalu.ui.json         # look slice (when hasLook)
  wallpaper.<ext>        # optional copy of user wallpaper
```

Baked-in install templates use the same shape (Phase 3). Sharing later can zip a
template folder; not required for v1.

## Save dialog (Phase 1)

From an open board (board edit / boards chrome):

1. Name the template
2. Choose slices to include:
   - **Structure** — stages (id/title/order), tags (id/title), optional starter cards
     (no specs/attachments), structure settings (`useCardArchive`, `useEffort`,
     `allowMcpEffortWrites`, `effortSuffix`, `specDocumentsDirectory`)
   - **Look** — appearance, theme, stage colors/widths, tag colors, look feature
     flags (including effort *display* flags), wallpaper copy when applicable
3. Write under AppData `templates/<id>/`

A template that saved both slices appears in both wizard pickers. Structure’s look
is the recommended default when creating a board.

## Apply (see #00073)

Copy selected structure + look into the new board destination. Mint new
`projectId` / `createdUtc` / card ids. Never copy `shell.json` or `dodalu.work.json`.
