# Keyboard

Dodalu follows a consistent keyboard pattern: move focus, activate what is focused, and press **Esc** when you want to back out.

- **Tab** and **Shift+Tab** move through controls.
- **Arrow keys** move among nearby boards, cards, and stage headers.
- **Space** or **Enter** activates the focused control.
- **Esc** closes the top popup first, then a focused pane, then card selection and board keyboard focus.

## Boards and cards

On the Boards page, focus a tile and press **Ctrl+arrow keys** to reorder it. Left and right move one position; up and down move by a row.

On a board, focus a card and press **Ctrl+Space** or **Ctrl+Enter** to toggle its selection. **Shift+click** selects a range among siblings. Click empty space in a stage (or Tab to its header) to focus that stage, then **Ctrl+A** selects every visible top-level card in it; **Ctrl+Shift+A** adds those cards to the selection. **Ctrl+↑/↓** reorders the focused card among siblings in the same stage or bucket. Use **Shift+F10** or the Menu key to open a focused card, bucket, stage, or bucket pane menu. When adding or editing a card or bucket, **Enter** in the title box closes the popup. In the summary field, **Tab** leaves the field and **Ctrl+I** inserts a tab. **Esc** closes an open bucket split after popups, then clears the card selection and board keyboard focus (so Tab-pinned stage action buttons hide). Click empty board space (outside a stage) to clear selection and focus the same way. Click a card number to copy `#00048`.

## Common shortcuts

- **Ctrl+Z** — undo board content (also undoes **Load preset look theme**)
- **Ctrl+Shift+Z** — redo
- **Ctrl++**, **Ctrl+-**, **Ctrl+0** — zoom in, out, or reset
- **Ctrl+S** — save while editing spec source
- **Esc** — after popups and an open bucket: clear the card selection and board keyboard focus
- **Ctrl+A** — select every visible top-level card in the focused stage (click empty column space or Tab to the header first)
- **Ctrl+Shift+A** — add that stage’s visible top-level cards to the current selection
- **Ctrl+C / X / V** — with cards selected (and focus not in a text field): copy, cut, or paste cards, including across boards. While a title, summary, spec, or search box is focused, these shortcuts copy and paste text. Without a card selection, **Ctrl+V** in the card popout pastes files or images as attachments; in spec **edit** mode, paste attaches and inserts Markdown at the caret
- **F1** or **Ctrl+/** — open contextual help for the current screen

On the Boards page, contextual help opens the Boards topic. On an open board, it opens the board topic. When a Markdown editor or its Help button has focus, Help may open Markdown guidance for that editor instead.

[← Help index](index.md)
