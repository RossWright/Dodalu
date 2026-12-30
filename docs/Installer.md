# Installer & updates (Velopack)

Product decisions for packaging, channels, and updates. Signing
walkthrough (deferred): [AzureTrustedSigning.md](AzureTrustedSigning.md).
Tag-driven beta CI/CD and DNS: [CICD.md](CICD.md). IT deploy switches:
[IT.md](IT.md).

## Decided

| Topic | Choice |
|-------|--------|
| Tooling | **Velopack** |
| Code signing | **Azure Artifact Signing** on Windows CI (`win-*`); Linux and macOS unsigned |
| Update feed host | GitHub Releases on `RossWright/Dodalu` |
| Channels | **`stable`** and **`beta`** |
| Package contents | Desktop app + `RossWright.Dodalu.Mcp` beside it — nothing else |
| Installer UX | **Minimal** Velopack bootstrapper. MSI uses WixUI_Advanced with the full license text and Dodalu banner/dialog bitmaps (`packaging/wix/`). |
| Update check | **On launch only** |
| Defer updates | User may **defer until exit**; apply on **last running instance** exit |
| License | Apache 2.0 with the Commons Clause ([LICENSE.md](../LICENSE.md)). |
| Platforms | **Windows** (Setup.exe / portable via Velopack **and** a dual-purpose WiX MSI), **Linux** (see below), **macOS** unsigned `.app` zip (see below) |

## Platforms (honest Velopack map)

- **Windows:** Velopack produces `*-Setup.exe` + portable zip + nupkg update feed
  (per-user, in-app updates). A second artifact is the WiX MSI
  (`tools/pack-msi.ps1`): Everyone → `Program Files\Dodalu`, Just me →
  `%LocalAppData%\Programs\Dodalu`. IT sets `ALLUSERS=1` or
  `MSIINSTALLPERUSER=1`. Sidecar `dodalu-no-self-update` (cannot apply
  Velopack). Default still **checks** the feed and can save a newer MSI;
  `DISABLEUPDATES=1` turns phone-home off ([IT.md](IT.md)). Uninstall
  `Dodalu.exe --uninstall-cleanup`.
- **Linux Snap (App Center path):** `tools/pack-snap.sh` → strict snap with
  proper Name/Icon. The snap sets `DODALU_SNAP_FILE_ACCESS=home`. The app
  refuses a project outside the real home (`SNAP_REAL_HOME`; snapd rewrites
  `HOME` to `$SNAP_USER_DATA`), a hidden directory, or a drive under
  `/media`, `/mnt`, or `/run/media` until
  `snap connect dodalu:removable-media`. Settings and quick boards use the
  snap's writable area (`XDG_*` → `$SNAP_USER_DATA`), because the home
  interface cannot read `~/.config` or `~/.local`.
  Cursor detection reads `$SNAP_REAL_HOME/.cursor` and the Cursor binary
  (`~/.local/bin/cursor`, `/snap/bin/cursor`, and the host copies of
  `/usr/bin/cursor`, `/usr/share/cursor`, and `/opt/Cursor` through
  `/var/lib/snapd/hostfs`). Codex uses `$SNAP_REAL_HOME/.codex`. Copilot and
  Claude use `$SNAP_REAL_HOME/.config/Code` and `$SNAP_REAL_HOME/.config/Claude`
  (the snap's `XDG_CONFIG_HOME` redirect is only for Dodalu's own settings).
  The home and desktop plugs do not expose those paths. Connect to AI apps
  explains that a Snap Store install (usually Ubuntu App Center) needs extra
  grants, lists the `sudo snap connect` lines that are still disconnected
  (each with a copy icon), and links to `https://dodalu.com/#download` for
  the AppImage or deb. **Set up Dodalu MCP** is dismissed first. Install then opens that
  dialog for the checked clients only (Cursor adds its three plugs; Copilot
  adds `dot-config-copilot`). **OK** checks again and continues setup only
  when those plugs are connected. **Maybe Later** and the close icon leave
  without registering. Inside a snap, Set up Dodalu MCP lists a client while
  any of its plugs is disconnected, even when the filesystem probe does not
  see it. One connected Cursor plug does not drop it. In the Agents list, a
  detected client in that state shows **Blocked** and **Unblock**. Unblock opens the
  same dialog for that client only. A client that is not installed stays
  **Not Detected**. Once its plugs are connected, it keeps the existing
  setup status and **Setup** button. Cursor needs `dot-cursor`,
  `cursor-local-bin`, and `cursor-host-files`. Codex needs `dot-codex`.
  Copilot needs `dot-config-copilot` (the granted path is still
  `$HOME/.config/Code`). Claude needs `dot-config-claude`. Outside a snap
  these dialogs stay hidden. The plugs are `dot-cursor`, `cursor-local-bin`,
  `cursor-host-files`, `dot-codex`, `dot-config-copilot`, and
  `dot-config-claude`.
  `personal-files` and `system-files` need a store declaration before a
  published revision can install. `bin/dodalu-cursor-env` only sets the
  pointer theme; it does not look for the Cursor IDE.
  Local test: `sudo snap install --dangerous ….snap`. Store listing via
  Snapcraft (`edge` while `grade: devel`, then `stable`). **Updates: snapd**
  (`snap refresh`), not Velopack. In-app update check reports that when
  `SNAP` is set. Chat clients should launch `/snap/bin/dodalu.mcp`.
- **Linux `.deb` + AppImage (Velopack path):** `tools/pack-velopack.sh` builds
  AppImage + `.deb` (`tools/pack-deb.sh`). `.deb` installs
  `/opt/Dodalu/Dodalu.AppImage`, `/opt/Dodalu/dodalu-mcp`, and `/usr/bin/dodalu-mcp`.
  Chat clients must use `dodalu-mcp` (which runs the AppImage with `--mcp`), never
  a `/tmp/.mount_*` path from a live AppImage. `/opt/Dodalu` is left
  world-writable so Velopack can replace the AppImage without `pkexec`.
  **Updates: Velopack** (in-app). Older `.deb`s that left `/opt` root-only need
  `sudo chmod 777 /opt/Dodalu` once, or approve the elevation prompt. Ubuntu
  App Center’s local-`.deb` UI stays generic — Snap is the store-quality listing.
- **Flatpak / `.rpm`:** Still out of band.
- **macOS (unsigned zip, now):** `tools/pack-osx.sh` cross-compiles `osx-arm64` (or `osx-x64`) from Linux and wraps a `.app` in a zip. Channel **`osx-alpha`** — not advertised on the homepage. **Not** Apple-signed or notarized — testers right-click → Open (or `xattr -cr` if Gatekeeper says damaged). **Updates: none** (not a Velopack pack). Signed `.pkg` + notarization later (Apple Developer Program + a macOS pack step).

Channel naming should include OS to avoid collisions, e.g. `win-stable`, `win-beta`, `linux-stable`, `linux-beta`, `osx-beta` (or Velopack’s recommended channel strategy from their docs).

## Public site and releases

This repository holds the source, the marketing site (`site/`), and the
GitHub Releases the app updates from.

| Where | Purpose |
|-------|---------|
| `site/` | Product website. GitHub Pages for this folder is not on yet, and `dodalu.com` is not pointed here yet. |
| GitHub Releases | Velopack files (`releases.*.json`, nupkg, Setup, AppImage) plus `.deb` and the unsigned macOS zip |

`publish.bat` packs and uploads one channel to GitHub Releases. It does not
edit the marketing site.
App `UpdateManager` defaults to `https://github.com/RossWright/Dodalu`.

## Update UX

Capability is detected (`IAppUpdateService.InAppSelfUpdateAvailable`): Velopack
Setup / AppImage / `.deb` can apply; Snap, unsigned Mac zip, `dotnet run`, and
MSI cannot. Users pick **when** they hear about updates, not whether
self-update exists. IT can disable **all** update-feed checks
([IT.md](IT.md)); that hides the update chrome, not the version line.

1. On launch (unless **Don't bother me about it**, or phone-home is locked): check the releases feed for the installed channel. `dotnet run` skips the startup check. MSI still checks unless `DISABLEUPDATES` / sidecar / GPO is set.
2. If an update is available: honor **When an update is available** — prompt, install now, or install on quit. When self-update is unavailable: prompt only. MSI / Mac zip can **Save installer…** to a user-chosen path (never run it). Snap and `dotnet run` get a dodalu.com link.
3. **Install when I'm done with Dodalu** downloads and applies when the last Dodalu instance exits.
4. **Skip for now** dismisses until the next check (manual or next auto-start check).
5. Boards Settings → Updates shows version and install kind. When checks are allowed: last check, **Check for updates**, and the dropdown. When locked: none of that chrome.
6. Disable Velopack auto-apply-on-startup so multi-instance and defer behave predictably (`SetAutoApplyOnStartup(false)`).

### Feed location

In-app checks use settings `updateFeedUrl`, then `https://github.com/RossWright/Dodalu`.

Override the update location with settings `updateFeedUrl` (a directory or a
Velopack directory URL) when testing a local pack.

**Publish (CI):** push `main` for the next alpha, or push a `v2026.0.0-N` tag
for beta. Actions packs and uploads a GitHub Release on this repo. See
[CICD.md](CICD.md).

**Publish (local):** from the repo root run `publish.bat 2026.0.1`
(optional channel, default `win-stable`). That packs and uploads the GitHub
Release. `GH_TOKEN` must be able to write releases on this repo.

Running a new **Setup.exe** upgrades from the installer itself. The running app only
sees updates from the configured feed directory or URL.

Instance coordination uses `%LocalAppData%\Dodalu\live.json` (PIDs). Windows
Velopack install root is `%LocalAppData%\Dodalu.App` (`packId`). App data stays
in `%LocalAppData%\Dodalu` so Setup/uninstall do not wipe boards, logs, or catalog.

### Uninstall cleanup (Windows Velopack)

`OnBeforeUninstallFastCallback` (no UI, ≤30s) runs `DodaluUninstallCleanup`:

- Removes the user-level `dodalu` MCP server entry from detected clients
  (Cursor / Codex / Copilot / Claude). Other MCP servers are left alone.
- **Does not** edit project files (`AGENTS.md`, `.cursor/rules`, etc.).

Linux/macOS bundle delete does not invoke Velopack uninstall hooks.

## Recent projects shell menu

- **Windows:** Taskbar / Start jump list **Tasks** for recent projects. Each entry
  launches `Dodalu.exe --open "<projectRoot>"` and skips the welcome picker when the
  folder is still valid. AppUserModelID is `velopack.Dodalu.App` (Velopack
  `shortcutAumid`). Publish runs on an STA worker thread (required by the shell COM
  APIs). First launch *from Setup* may briefly show `Dodalu (2)` on the taskbar until
  exit/relaunch — the shell caches the first process identity for that session.
- **Linux:** No dynamic OS API equivalent. Closest is freedesktop **Desktop Actions** on
  the `.desktop` file (Unity/GNOME quicklists). Those are usually static at install time;
  dynamic recent lists need rewriting the `.desktop` or a DE-specific extension. Not
  wired yet — `--open` still works from a terminal or custom launcher.
- **macOS (someday):** Dock menu via `NSMenu` / Avalonia native menu — same `--open`
  contract, different shell publisher.

## License

Dodalu is Apache 2.0 with the Commons Clause ([LICENSE.md](../LICENSE.md)).
Downloads are GitHub Releases on `https://github.com/RossWright/Dodalu`.

## Packaging commands (target shape)

```powershell
# Windows stable (sketch)
dotnet publish src/RossWright.Dodalu.App -c Release -r win-x64 -o artifacts/publish/win-x64
# ensure MCP copied beside app (existing csproj target / publish-dodalu.ps1)
vpk pack --packId Dodalu.App --packVersion 2026.0.0-beta.17 --packDir artifacts/publish/win-x64 `
  --mainExe Dodalu.exe --channel win-stable --icon art/logo.ico

Pinned Start **tiles** (medium square) for Win32 apps use the same mechanism as
VirtualBox: `Dodalu.VisualElementsManifest.xml` + large transparent
`Dodalu_150px.png` / `Dodalu_70px.png` beside the exe. The logo PNG has alpha;
`BackgroundColor` is still a **solid brand plate** behind that alpha (VirtualBox
uses `#447aaa`; Dodalu defaults to `#1f6f6a`). Prime Video / Claude are the same
idea with blue / coral plates — not the Start accent showing through.
`BackgroundColor="transparent"` is invalid and makes Windows ignore the manifest.
Regenerate: `tools/generate-start-tiles.ps1`. After install, unpin/re-pin to refresh.

MSI wizard chrome: `packaging/wix/WixUIBanner.bmp` (493x58) and
`WixUIDialog.bmp` (493x312) from `art/logo.png` on the `#1f6f6a` plate.
Regenerate: `python3 tools/generate-wix-ui-bitmaps.py`. License text in
`packaging/wix/License.rtf` is Apache 2.0 with the Commons Clause
([LICENSE.md](../LICENSE.md)). The page on dodalu.com updates when DNS moves
to the site in this repo.
```

Exact pack scripts: `tools/pack-velopack.ps1` (Windows / pwsh),
`tools/pack-velopack.sh` (Linux AppImage + `.deb`), `tools/pack-osx.sh` (unsigned
macOS `.app` zip), and `tools/pack-snap.sh`
(Linux Snap). Feed URL and pack id are configuration, not product code. Setup
stays channel-named (no version in the filename); versioned `*-full.nupkg`
files drive Velopack auto-update. Portable zip is optional for zip-and-run.

```bash
# Linux Snap (App Center–friendly; updates via snapd)
./tools/pack-snap.sh --version 2026.0.0-beta.17
sudo snap install --dangerous ./artifacts/snap/dodalu_2026.0.0-beta.17_amd64.snap

# Linux AppImage + .deb (Velopack in-app updates)
./tools/pack-velopack.sh linux-stable --version 2026.0.0-beta.17
sudo apt install ./artifacts/velopack/linux-stable/dodalu_2026.0.0-beta.17_amd64.deb

# macOS unsigned .app zip (Apple Silicon; cross-compiled on Linux)
./tools/pack-osx.sh osx-arm64 osx-beta --version 2026.0.0-beta.17
# → artifacts/velopack/osx-beta/Dodalu-*-osx-arm64.zip
```

### Local paths (do not collide)

| Path | Owner |
|------|--------|
| `%LocalAppData%\Dodalu.App\` | Windows Velopack install (`current\`, stub exe, `Update.exe`) |
| `%LocalAppData%\Dodalu\` | Catalog, logs, `live.json`, boards, wallpapers |
| `%AppData%\Dodalu\settings.json` | Recents, window placement |
| `/opt/Dodalu/Dodalu.AppImage` | Linux Velopack AppImage (from `.deb`; updated in place) |
| `/usr/share/applications/…dodalu….desktop` | Linux menu / dock launcher (from `.deb`) |
| `/snap/dodalu/` + `/snap/bin/dodalu` | Linux Snap install (updates via snapd) |
| `Dodalu.app` (Downloads or `/Applications`) | macOS unsigned zip (no Velopack install root) |

## Open follow-ups

- Exact public repo name and GitHub Actions upload path
- Channel string convention (`win-stable` vs `stable` + runtime filter)
- Whether beta is opt-in in Agents/settings or only via beta installer
- When to enable Azure Trusted Signing (see walkthrough doc)

## Recovering a false “already installed”

If Setup says Dodalu is installed at `%LocalAppData%\Dodalu.App` but that folder has no
`current\`, `Update.exe`, or `Dodalu.exe`, delete or rename the leftover install
folder, then run Setup again. App data lives in `%LocalAppData%\Dodalu` and is
not migrated from older folder names.
