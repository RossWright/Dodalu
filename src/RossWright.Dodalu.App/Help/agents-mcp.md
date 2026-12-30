# Agents & MCP

Dodalu does not contain an AI chat. Instead, external AI clients can use MCP to read and update a board through Dodalu’s guarded board operations.

There are two Agents buttons with related but different jobs.

## Boards page: machine setup

The Agents button on the Boards page opens a side panel for MCP clients installed on this computer, such as Grok Build, Codex, Copilot/VS Code, or Claude Desktop. Dodalu can register the MCP server beside the app so supported clients know how to start it. Use **Refresh** to re-detect clients and **Test MCP** to confirm the server starts.

This setup is optional. Every kanban feature works without an AI client.

## Open board: project guidance

The Agents button on an open board opens a side panel (under the board header) for that project’s guidance. The guidance tells agents where the board belongs and reminds them to change board content through MCP or the Dodalu app—not by hand-editing `dodalu.json`. Close the panel with **Done**.

MCP board operations require `projectRoot`, the absolute folder containing `dodalu.json`. Agents can get the board; list, create, update, and move cards; work with buckets and tags; ensure a spec exists; manage **attachment links** (existing project paths only — they do not copy external files or delete files on disk); and list or add **card notes** without changing the summary or spec. Effort and work-log writes stay off unless board Settings → Effort Tracking → **Agents may change effort & work** is on.

Buckets are one level only (`stage → bucket → card`). Create an empty bucket with `kind` `bucket`, create a card inside one with `parent: { type: "bucket", id }`, list children with `parent` on `dodalu_list_cards`, group cards with `dodalu_put_cards_in_bucket`, and remove a bucket with `dodalu_delete_bucket`.

On Linux, the MCP server is registered as **dodalu-mcp** (or a per-user shim for a portable AppImage) so your chat client can start it even when the Dodalu window is closed.

Client preferences are stored with local app settings rather than inside the shareable board content.

[← Help index](index.md)
