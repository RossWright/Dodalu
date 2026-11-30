# Interactive new board wizard

Phase 2 of #00088. Guided create that uses saved templates (#00043).

## Steps

1. **Destination**
   - Quick local board (AppData)
   - New project folder
   - Existing project folder — if `dodalu.json` already exists, open it and stop
2. **Name** (when creating)
3. **Structure template** — templates with a structure slice (stages ± starter
   cards). Ship with the current default To Do / Doing / Done as a baked-in
   structure template.
4. **Look / theme** — templates with a look slice. If the chosen structure
   template also has look, preselect it as **recommended**; user may pick another.
5. **Board settings** — defaults from the chosen slices:
   - Structure settings ← structure template
   - Look settings ← look template
   User can tweak before create.

Frankenstein mixes (structure A + look B) are allowed; defaults guide toward
coherent pairs.

## Starter cards

If the structure template includes cards: copy title, summary, tags, kind,
parent/index only. **No** specs or attachments.

## Create

Write `dodalu.json` + look (`dodalu.ui.json` / shadow rules as today) by copying
template files and remapping ids. Open the new board (board-edit mode for quick
boards, same as today).

## Related

- Phase 1 save UI: #00043
- Phase 3: curate bake-in templates from real Dodalu boards
- Phase 0: effort display flags live in look (not content)
