# Backlog

Priority queue. **Active focus: 2026.0.0 RC readiness (#00114), then Linux smoke.**

## Installer (next)

1. ~~Stand up public `Dodalu-Releases` Pages + tag-driven beta CI~~ — see [CICD.md](CICD.md); finish DNS/HTTPS + deploy secret if not yet live
3. Azure Trusted Signing when ready ([AzureTrustedSigning.md](AzureTrustedSigning.md))
3b. Stable tags `vX.Y.Z` → `release-stable.yml` (clone of beta workflow)

## Board UX

4. **Linux / Ubuntu smoke** (MarkView; Snap via `pack-snap.sh`, `.deb`/AppImage via `pack-velopack.sh`; Snap Store publish still open)
5. Board edit mode UX polish (drag ghost lag, empty-stage edge cases)
6. ~~Card delete / archive~~ (soft `isArchived` + permanent delete; Archived)
7. More keyboard shortcuts for board navigation and card moves (clipboard Cut/Copy/Paste shipped)
8. ~~Search/filter cards by title, summary, or tags~~ (header search + Include specs)
9. Export board snapshot (Markdown or JSON) for sharing
10. ~~**UI zoom**~~ (Ctrl+wheel / Ctrl+/- / Ctrl+0; status controls)
11. ~~**Epic / bucket cards**~~ (one-level buckets; see Help → Buckets)
12. Welcome **New Board** button; switch board or open another project in a new instance
12b. Card clipboard follow-ups: pointer paste target, cut file cleanup, MIME smoke (#00109–#00111). ~~Cross-board coordinated undo~~ — rejected; undo/redo stays per-board.

## Collaboration

13. File-based multi-user via shared `.dodalu` (git/Dropbox/network) — not realtime; conflict/merge story

## Done recently

- Trello JSON import in the new-board wizard
- Card Cut / Copy / Paste / Copy to… (same-board and cross-board) + cross-instance drag-drop
- Velopack local pack (`Setup` / portable / nupkg), `%LocalAppData%\Dodalu` vs `%LocalAppData%\Dodalu.App`
- Windows jump list recent-project Tasks (`--open`), AUMID `velopack.Dodalu.App`
- Card tags (project catalog, Manage Tags dialog, card-edit picker, board chips)
- Header search, UI zoom, and one-level bucket cards (Put In Bucket / Add Bucket)
- Column width (1–3 stacks), edit-mode side-drag snap resize, collapse strips,
  empty-title display rules
- In-app Markdown split editor (AvaloniaEdit + live MarkView preview, in-place
  body updates, 150ms debounce, caret-line preview align, auto-save)
- Removed unused `Features` / appsettings MCP flag fiction
- Scope cleanup: dead UpsertCards API, durableDocs removed (shell session in AppData),
  stale inbox/role-section docs and test fixture names scrubbed
- Unit coverage for DocumentHost/preview HTML + board stage edit edge cases
  + launch args / shell-list publish

## MCP

14. **Manual MCP E2E still required** before treating the MCP slice as finished:
   publish → register at least one client → real host tool call (and/or
   `RossWright.Dodalu.Mcp.Cli` against a published build). Automated tests cover the
   server/adapters; they do not replace that smoke.
15. Doctor checks for missing backing docs, orphaned wallpaper, stale guidance
16. Strip guidance blocks when clients are disabled
17. Re-register MCP automatically after publish when path/version changes
18. Broader MCP host adapters / PATH indirection / VS Code Insiders path

## Platform

19. Cross-platform polish beyond the current Windows-first publish loop
    (Linux deps for NativeWebView/WPE, non-PowerShell publish helper)
