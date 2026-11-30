# Product Vision

Dodalu is a simple desktop kanban board for people who keep project work next
to a real source tree.

## Thesis

Kanban state should be local, inspectable JSON. Card knowledge should live in
normal Markdown files in the repo. The desktop app should make that board easy
to see and edit without becoming an agent runtime.

External AI clients may call a slim Dodalu MCP server for the same board
operations. The desktop app can register those clients and write project
guidance; it does not host agent chats.

## Goals

- Open any folder as a Dodalu project via root `dodalu.json`
- Let users define stages: count, order, title, background color, and width
  (1–3 card stacks; drag stage sides in board edit mode)
- Let users set board background color or wallpaper and how it is applied, plus selected-card highlight and bucket fill
- Show cards with title, summary, and optional colored tags, backed by Markdown
  documents
- Open card documents in-app (MarkView preview by default; optional split
  source editor + live preview); keep an external editor link
- Keep the live board in git-ignored JSON; keep durable card docs in git
- Optional external MCP for board tools, with user-level client registration

## Non-goals

- In-app agent chats, role inboxes, leases, or prompt packets
- Cloud sync or multi-user realtime collaboration
- Git/worktree orchestration
- Project-level MCP config files (registration is user-level only)

## Shape

Avalonia desktop app + Core board store + optional `RossWright.Dodalu.Mcp` stdio server.
