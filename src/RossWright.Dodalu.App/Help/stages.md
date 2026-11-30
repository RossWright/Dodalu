# Stages

Stages describe the workflow work passes through. Names such as **Backlog**, **Doing**, and **Done** make a board useful because you can understand its state at a glance.

Select a stage header to collapse or expand it. Collapsing quiets a stage without changing any cards. Click empty space in the column (not the title) to focus the stage without collapsing it — then **Ctrl+A** / **Ctrl+Shift+A** or **Select All Cards** can target that column. Collapsed stages show a narrow strip with the title sideways, plus compact count and effort bubbles when those features are on. Effort numbers on collapsed strips round up to whole numbers.

A stage tag filter can temporarily show only matching cards; filtered-out cards are still safely on the board. While the Board panel is open the filter button stays on the header but is disabled, so the **Show Stage Tag Filter Button** setting can be seen taking effect.

Right-click a stage header (or press **Shift+F10** when it is focused) for **Add Card**, **Add Bucket**, **Paste**, **Select All Cards**, **Edit Stage**, **Move All Visible Cards**, **Archive All Visible Cards** (or delete, when archive is off), and **Filter by Tag**. **Select All Cards** (or **Ctrl+A** when the stage is focused) selects visible top-level cards in that column — a closed bucket is one item; cards inside it stay unselected unless you open the bucket. **Ctrl+Shift+A** adds that stage’s cards to the current selection. A closed bucket counts as one visible item for move-all / archive-all; cards inside it travel with the bucket. If header action buttons are enabled, move-all and archive-all also appear on the header.

## Stage header layout

On the board Settings tab (open board editing), the **Board** group controls the project path, Undo/Redo buttons, the board tag filter button, card search, and archive appearance. The **Stages** group controls:

- **Put stage title on its own row** — when on (default), the title sits above the metrics and action buttons. When off, actions share the title line and long titles truncate.
- **Center stage titles** — when on, the stage title is centered in the column. Card-count bubbles stay in the top left.
- **Show stage card counts** — count bubbles on stage headers.
- **Show bucket card counts** — count bubbles on buckets.
- **Show Stage Tag Filter Button** — the tag filter button on stage headers. The board-wide filter button has its own switch in the **Board** group.
- **Show card operations on stage headers** — move-all / archive-or-delete-all icons (context menus keep those actions when this is off).

## Change the workflow

Select the edit-board control (gear) to enter board editing. You can then:

- add, remove, or reorder stages (drag the grip under a stage header, or use the left/right chevrons);
- edit a stage’s title and color (click the title, or **Edit Stage**);
- choose a width of one, two, or three card stacks — drag the stage’s side, or set width in the stage editor.

Removing a stage does not silently abandon its contents. Dodalu asks what should happen to the cards first.

An empty stage is still a valid destination. Drag a card onto it or use **Move to…**. Empty stages can be useful—for example, an empty **Blocked** stage is often good news.

[← Help index](index.md)
