# Current State

Handoff map for continuing Dodalu development. Read this first, then
[ProductVision.md](ProductVision.md), [DataModel.md](DataModel.md), and
[backlog.md](backlog.md). MCP: [McpToolSpec.md](McpToolSpec.md),
[AgentGuidance.md](AgentGuidance.md). Installer: [Installer.md](Installer.md).
IT switches: [IT.md](IT.md).
CI/CD (beta tags → Pages): [CICD.md](CICD.md).

## Active focus

**`2026.0.0-19`** is the public numeric beta (MSI chrome + stage select-all /
select-new-card). Last hyphen-beta was **`2026.0.0-beta.18`** — those installs
need a one-time download of 19. Later promote 19 to **`2026.0.0`**. See
[CICD.md](CICD.md). Still open for product: Linux smoke
for MarkView, MCP manual E2E.
See [Installer.md](Installer.md), [IT.md](IT.md), [CICD.md](CICD.md), and
[AzureTrustedSigning.md](AzureTrustedSigning.md).

Card #00042 (content/look/shell split) is implemented: `dodalu.json` (content)
+ `dodalu.ui.json` (look) + `shell.json` (session), opt-in shared-look publish
(`dodalu.wp.*` for user wallpapers), and one window undo history for content, look, work, shell, and app chrome.

## Git / branch reality

- Product branch: `main`
- In-app Markdown split editor: `06237a8` (and follow-ups on `main`)
- Manual kanban pivot: `9b203c3`
- Old Codex/agent-harness history may live on a local archive branch such as
  `deadend/Codex`. Do not revive in-app agent chat unless asked.

## Product shape

- Open any folder → `dodalu.json` + `dodalu.ui.json` + `shell.json` (no `.dodalu/`)
- Board content (`dodalu.json`) is authority; cards have Markdown backing docs
- Docs pane: **readonly preview by default**; pencil toggle opens AvaloniaEdit
  (source) beside live MarkView preview; auto-save; external editor via title click
- Stages, appearance, wallpaper, and optional buckets configurable
- Optional external MCP: stdio server + in-app registration/guidance UX

## Implemented

### Desktop board

- Boards catalog (known boards + sort/drag) / open folder / project header
- New-board wizard: folder / quick board / **Import Trello board from JSON**
  (lists→stages, cards+labels+checklists, prefs→look)
- `dodalu.json` (content, schema v7) + AppData look (schema v1) create/repair;
  stages/appearance/wallpaper/features split across the two (#00042)
- Card create / edit / move; archive (`isArchived`) vs permanent delete by
  `useCardArchive`; Archived restore; document pane
- **Card clipboard**: Cut / Copy / Paste / Copy to… (same board and across
  boards); Spec deep-copy; attachments shallow same-board / deep cross-board
- **Cross-instance card drag**: copy onto another Dodalu window’s stage/bucket
  (OS text DnD + LocalAppData bridge fallback on Linux/XWayland); card ghost UX
- **Buckets** group cards one level deep (`stage → bucket → card`); Put In
  Bucket / Add Bucket; open split; cascade archive; stage dropdown on add/edit
- Header search (title/summary, optional Spec docs); tag filters; selection
  border or fill via Appearance **Change color of selected cards**
- Card tags: project catalog, card-edit picker, board chips; board/stage tag
  filters (toggle chips, select all/none = clear shows all; gear → Manage Tags)
- Header undo/redo (Ctrl+Z / Ctrl+Shift+Z; one window history, max 100). A step stores only the surfaces that gesture changed: content, look, work, shell, and app chrome (zoom, window placement, Help pane, board-edit pane). Drags share one step; clicks stay separate. Switching boards does not clear the stack. External MCP/other-instance reloads of content, look, work, or shell coalesce within `ExternalUndoCoalesceSeconds` (default 5) into one stack entry; undo of external history confirms, redo does not. Spec editor text stays on AvaloniaEdit’s undo while that editor is focused.
- Header **edit** (board editing mode), archived toggle, and settings
- Docs pane keeps AvaloniaEdit’s own undo when the source editor is focused
- Board edit mode: Features (Use Card Archive), add/reorder/remove stages,
  inline titles, board/card/selection/bucket colors, opacity, wallpaper, drag stage sides to snap width
  (1–3 card stacks; splitter cursor held during drag), move-or-archive/delete
  on stage remove
- Stage collapse outside edit mode (title-area click; persisted in the AppData
  shell session, `collapsedStageIds`); empty titles hidden outside edit,
  muted `(Untitled)` in edit
- Tile wallpaper via `TiledWallpaperControl`

### In-app Markdown editing

- `MetalOculusMarkdownDocumentHost` owns MarkView preview + AvaloniaEdit + TextMate
- Floating edit toggle is an Avalonia control over the MarkView surface (no
  NativeWebView / airspace conflict with in-window popups)
- Live preview: MarkView `Markdown` updates, **150ms** debounce; caret sync
  restores scroll after rebuild
- Auto-save ~450ms; Ctrl+S flushes; file watcher suppressed briefly after local write

### Install / shell

- Velopack pack via `tools/pack-velopack.ps1` / `tools/pack-velopack.sh` →
  `artifacts/velopack/{channel}/`
  (Windows: `*-Setup.exe`, portable zip, `*-full.nupkg`, dual-purpose WiX MSI;
   Linux: AppImage +
  `dodalu_*_amd64.deb` via `tools/pack-deb.sh`)
- Unsigned macOS `.app` zip via `tools/pack-osx.sh` → `artifacts/velopack/osx-beta/`
  (cross-compiled `osx-arm64`; not notarized; CI channel `osx-alpha`)
- Linux Snap via `tools/pack-snap.sh` → `artifacts/snap/dodalu_*_amd64.snap`
  (strict; updates via snapd, not Velopack). Agent detection uses
  `SNAP_REAL_HOME`. The Agents menu explains Snap Store grants, links to
  `https://dodalu.com/#download`, and lists unconnected `snap connect`
  lines. Set up Dodalu MCP is dismissed first; Install then uses that
  dialog for the checked clients only. **Maybe Later** and the close icon
  leave without registering. **OK** rechecks and continues only when the
  needed plugs are connected. Inside a snap, a client stays on that
  checklist while any of its plugs is disconnected, even when the
  filesystem probe does not see it. One connected Cursor plug is not
  enough to drop it. A detected client in that state shows **Blocked**
  and **Unblock**. Unblock opens the dialog for
  that client only. Cursor: `dot-cursor`, `cursor-local-bin`,
  `cursor-host-files`. Codex: `dot-codex`. Copilot: `dot-config-copilot`
  (`$HOME/.config/Code`). Claude: `dot-config-claude`. Any dialog that shows a
  shell command puts a copy icon beside each line. See
  [Installer.md](Installer.md).
- Product versioning: `year.major.minor` + train (`2026.0.0-19.0` alpha,
  `2026.0.0-19` beta, `2026.0.0` stable). Last public hyphen-beta is
  **`2026.0.0-beta.18`**. See [CICD.md](CICD.md).
- Release publish: push `main` → alpha; Promote → beta/stable. Installers
  upload to GitHub Releases on this repo ([CICD.md](CICD.md)). Local
  `publish.bat` does the same for one channel. Marketing site is `site/`.
- Local machine state under `%LocalAppData%\Dodalu\` (catalog, logs,
  `live.json`) — Windows Velopack install is `%LocalAppData%\Dodalu.App`
- Settings: `%AppData%\Dodalu\settings.json`
- Windows jump list **Tasks** for recent projects (`--open "<projectRoot>"`);
  AUMID `velopack.Dodalu.App`; STA publish worker
- In-app self-update only when Velopack can apply (`InAppSelfUpdateAvailable`);
  MSI checks the feed and can save a newer installer unless IT locks
  phone-home (`UpdateChecksAllowed` / [IT.md](IT.md)). Settings uses
  **When an update is available** (hidden entirely when checks are locked)
- Product license: Apache 2.0 with the Commons Clause (`LICENSE.md`).

### External MCP

- `RossWright.Dodalu.Mcp` stdio JSON-RPC + `DodaluBoardMcpFacade` + project catalog
- Agents: `list_tags`; create/update card `tags` / `addTags` / `removeTags`
  (ids or titles; unknown titles get unique colors); guidance v12; card `#id` refs; `kind` bucket;
  MCP `parent` / `includeContained` / `put_cards_in_bucket` / `delete_bucket`;
  attachment link tools (`list` / `add` / `remove`)
- In-app: startup/setup prompts, Agents flyout Setup/Remove (project guidance),
  silent repair of stale user-level MCP paths after update; `run.bat` uses
  `--leave-mcp` so bin/ launches do not steal the installed MCP path
- User-level registrars (Codex, Cursor, Copilot/VS Code, Claude Desktop);
  Windows uninstall unregisters MCP (not project files)
- **Still needed:** manual end-to-end check on each OS of interest

## Solution layout

| Project | Role |
|---------|------|
| `RossWright.Dodalu.App` | Avalonia UI (`Dodalu.exe`) |
| `RossWright.Dodalu.Core` | Schema, store, commands, catalog, MCP facade, local-state paths |
| `RossWright.Dodalu.Mcp` | Stdio MCP server |
| `RossWright.Dodalu.Mcp.Cli` | MetalCommand tool console |
| `RossWright.MetalOculus.Avalonia` | Dockable panes + Markdown viewer/host |
| `*.Tests` | App / Core / Mcp / MetalOculus |

## How to run / verify

### Windows

```powershell
dotnet test RossWright.Dodalu.slnx
.\run.bat
.\tools\publish-dodalu.ps1
.\tools\pack-velopack.ps1 -Channel win-stable -Version 2026.0.0-beta.17
```

### Linux / Ubuntu (first boot checklist)

```bash
dotnet --info
dotnet test RossWright.Dodalu.slnx
./run.sh

# AppImage + first-install .deb
./tools/pack-velopack.sh linux-stable --version 2026.0.0-beta.17
sudo apt install ./artifacts/velopack/linux-stable/dodalu_2026.0.0-beta.17_amd64.deb
```

**Linux expectations (untested as of Windows handoff):**

| Area | Outlook |
|------|---------|
| Board / `.dodalu` / AvaloniaEdit | Should work |
| Docs MarkView preview + in-place edit | Native Avalonia controls; no WebKit dependency |
| MCP stdio server | `.deb`: `/usr/bin/dodalu-mcp` (AppImage `--mcp`). Portable AppImage: LocalAppData shim. Snap: `/snap/bin/dodalu.mcp`. Never `/tmp/.mount_*`. |
| Cursor/Codex config paths | `~/.cursor/mcp.json`, `~/.codex/config.toml` |
| VS Code / Claude config | Via `ApplicationData` → usually `~/.config/...` — verify Claude |
| Jump list / taskbar Tasks | N/A — use `--open` / future `.desktop` Actions |

## Key files

| Area | Path |
|------|------|
| App shell / MCP prompts | `src/RossWright.Dodalu.App/Views/MainWindow.axaml.cs` |
| Board UI | `src/RossWright.Dodalu.App/Views/DashboardView.axaml.cs` |
| Docs pane + save/reload | `src/RossWright.Dodalu.App/Views/CardDocumentPaneController.cs` |
| Markdown host (edit/preview) | `src/RossWright.MetalOculus.Avalonia/MetalOculusMarkdownDocumentHost.cs` |
| Board schema / rules | `src/RossWright.Dodalu.Core/Models/` |
| Board commands | `src/RossWright.Dodalu.Core/Commands/` |
| Local AppData paths | `src/RossWright.Dodalu.Core/DodaluLocalState.cs` |
| Launch `--open` / jump list | `Services/LaunchArguments.cs`, `Services/Shell/` |
| Card clipboard / DnD | `CardClipboardOperations.cs`, `CardClipboardUiService.cs`, `CardCrossInstanceDragBridge.cs`, `ScreenMouse.cs` |
| Trello import | `TrelloBoardImporter.cs`, wizard in `NewBoardWizardDialog.*` |
| Backing docs | `src/RossWright.Dodalu.Core/BackingDocumentConventions.cs`, `CardBackingDocumentService.cs` |
| Content/look split | `src/RossWright.Dodalu.Core/Models/DodaluContent.cs`, `DodaluLook.cs`, `DodaluBoardComposition.cs`, `DodaluBoardStore.cs`, `DodaluLookStore.cs` |
| AppData look / shared-look publish | `DodaluLookStore.cs`, `DodaluLookSeedService.cs` (`dodalu.ui.json`) |
| Machine shell session | `shell.json` in the project folder, `ProjectShellSession.cs`, `ProjectShellSessionService.cs` |
| MCP facade / tools | `src/RossWright.Dodalu.Core/DodaluBoardMcpFacade.cs`, `src/RossWright.Dodalu.Mcp/` |
| Client registration | `src/RossWright.Dodalu.App/Services/McpRegistrationService.cs`, `McpClientAdapters.cs` |
| Agent guidance writers | `src/RossWright.Dodalu.App/Services/AgentGuidanceService.cs` |
| Publish / pack | `tools/publish-dodalu.ps1` / `.sh`, `tools/pack-velopack.ps1` / `.sh`, `tools/pack-deb.sh`, `tools/pack-snap.sh` |

## Architecture notes (shell / install)

Keep these boundaries; do not collapse them casually:

1. **`IRecentProjectsShellList`** — OS shell menu only. Windows = jump-list Tasks;
   non-Windows = no-op. App options owns when to publish; shell owns how.
2. **`DodaluLocalState`** — LocalAppData machine state under
   `%LocalAppData%\Dodalu`. Windows Velopack `packId` install root is
   `%LocalAppData%\Dodalu.App`.
3. **`LaunchArguments`** — cross-platform `--open` contract; jump list / future
   `.desktop` Actions are adapters over this.
4. **`MainWindow`** — still large; further extract is fine later (MCP prompts,
   update prompts) but not required for correctness of install/shell.

Avoid: multi-targeting `net*-windows` just for jump lists (COM interop on
`net10.0` + STA worker is enough); rewriting portable/nupkg away — Velopack needs
them for updates.

## Known gaps

1. Point `dodalu.com` at `site/` when GitHub Pages for that folder should
   serve the domain. The app update default is
   `https://github.com/RossWright/Dodalu`.
2. **Linux smoke**: run app, open board, open doc, toggle edit, confirm MarkView
3. MCP manual E2E still outstanding
4. Linux Snap (`pack-snap.sh`) + `.deb`/AppImage (`pack-velopack.sh`); public
   Snap Store / `linux-*` feed / Flathub still open
5. Board UX backlog leftovers (export snapshot, more navigation shortcuts, etc.)
6. First Setup-launched session may briefly show `Dodalu (2)` on the taskbar until relaunch (shell identity cache)
7. #00042 follow-ups: manual UI verification of the shared-look prompt/publish flow
8. Card clipboard follow-ups `#00109`–`#00111` (pointer paste target, cut file cleanup, MIME smoke). Undo/redo is one window history, not a cross-window transaction.
9. App-layer tests for card DnD / bridge remain unautomated (manual smoke)
10. **macOS smoke** of the unsigned zip (Gatekeeper, MarkView, MCP paths); Apple
    Developer ID / notarized `.pkg` still deferred

## Explicit non-goals

- In-app agent chats, role inboxes, leases, design gates
- Project-committed `.cursor/mcp.json` / `.vscode/mcp.json`
