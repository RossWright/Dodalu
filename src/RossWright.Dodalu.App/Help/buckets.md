# Buckets

A bucket groups related cards so you can tuck them away without adding another stage. It is not a tag (what kind of work) and not a stage (where the work sits in the workflow).

A bucket looks like a card: it has a number, a title, and optional tags. When it is the only selection, a pencil **Edit bucket** control sits in the top-right of the face, same as a work card. It does not have a summary or a spec. When **Show bucket card counts** is on, a count bubble sits at the top left before the card number.

Buckets nest only one level. A stage can hold cards and buckets. A bucket can hold cards. A bucket cannot hold another bucket.

## Create a bucket

From a stage menu, choose **Add Bucket** (directly under **Add Card**) to create an empty bucket there.

Or select one or more cards—from any stages—and choose **Put In Bucket**. Give the bucket a title and optional tags. Dodalu places the new bucket where the first selected card sat, then moves those cards into it. The menu is unavailable if the selection includes a bucket.

## Open and work inside

**Click the bucket card** to open it. The stage splits: the stage
stays on top with the open bucket left in place, painted with the open-bucket colors; the
bucket’s cards appear below under a header that mirrors the card’s count (when enabled),
number, effort, and tags. Use the pencil **Edit bucket** in the top-right of a sole-selected
bucket face (including the open-bucket stage card), **Edit Bucket** on the card menu, or
click the open-bucket title. Right-click a bucket for **Open Bucket** / **Close Bucket**,
plus the usual card actions (copy number, cut/copy/paste, archive, move, tags). Click the
up-arrow in the bucket pane, or **Esc** (after any popup), to close it. Clicking that
stage card while the bucket is open selects that bucket again. Opening a bucket is not
remembered after you close the project.

Only one bucket is open at a time. Opening without Ctrl/Cmd or Shift
selects that bucket by itself.

Inside the split you can:

- add a card with **+**;
- drag cards in or out, or onto another bucket;
- drag the open bucket’s stage card to move the bucket;
- use the same card menus as on a stage for cards inside the bucket;
- right-click the bucket pane (empty space or header) for **Add Card**, **Paste**, **Edit Bucket**, **Close Bucket**, **Move All Bucket Cards** (every stage, including this one — that takes cards out of the bucket), and **Archive All Bucket Cards** (or delete, when archive is off). Search and tag filters apply to those “all” actions.

## Move, archive, and delete

Drag a bucket to another stage to move it. Its cards stay inside and travel with it.

Changing the **stage** dropdown on a card that is inside a bucket takes that card out of the bucket and places it in the chosen stage.

Archiving a bucket also archives the cards inside it. Archiving a single child leaves it in the bucket; the count ignores archived cards. Restoring a child puts it back in that bucket when the bucket still exists.

Removing a bucket that still has cards asks whether to move those cards to a stage or archive or delete them, then removes the bucket. An empty bucket archives or deletes immediately, matching the board’s card-archive setting.

Search and tag filters show a closed bucket when the bucket or any of its cards match.

[← Help index](index.md)
