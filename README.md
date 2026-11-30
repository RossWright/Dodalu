# Dodalu

Copyright (c) 2026 Pross Co. Licensed under the Apache License, Version 2.0 with the Commons Clause. See [LICENSE.md](LICENSE.md).

Dodalu is a local desktop kanban app for manually managing project boards.

Open any project folder. Dodalu creates or loads a git-ignored `.dodalu/`
workspace, renders columns and cards from JSON, and opens each card's Markdown
backing document in a side pane. Board appearance (background color and
wallpaper) and column layout are configurable per project.

**V1 focus:** kanban UI with optional external MCP for agents. MCP client setup
and guidance live in Board settings / startup prompts.

## Running

```bash
dotnet build src/RossWright.Dodalu.App/RossWright.Dodalu.App.csproj
dotnet run --project src/RossWright.Dodalu.App/RossWright.Dodalu.App.csproj --no-build
```

Windows shortcut (builds Debug and launches the exe from `bin/`):

```powershell
.\run.bat
.\run.bat Release
```

Building the app also builds `RossWright.Dodalu.Mcp` and copies it beside `RossWright.Dodalu.App`, so MCP setup works from normal `bin` output.

## Testing

```bash
dotnet test RossWright.Dodalu.slnx
```

## Publishing

Windows (default `win-x64`, fixed output under App `bin/.../publish`):

```powershell
.\tools\publish-dodalu.ps1
.\tools\pack-velopack.ps1 -Channel win-stable -Version 2026.0.0-beta.17
# → artifacts/velopack/win-stable/ (Setup.exe, Portable.zip, full.nupkg, per-machine .msi)
```

Installer / updates (Velopack): [docs/Installer.md](docs/Installer.md).
Signing later: [docs/AzureTrustedSigning.md](docs/AzureTrustedSigning.md).

Linux example (publish both projects to the same folder):

```bash
dotnet publish src/RossWright.Dodalu.App/RossWright.Dodalu.App.csproj -c Release -r linux-x64 --self-contained true -o ./src/RossWright.Dodalu.App/bin/Release/net10.0/linux-x64/publish
dotnet publish src/RossWright.Dodalu.Mcp/RossWright.Dodalu.Mcp.csproj -c Release -r linux-x64 --self-contained true -o ./src/RossWright.Dodalu.App/bin/Release/net10.0/linux-x64/publish
```

See [docs/CurrentState.md](docs/CurrentState.md) for Linux publish notes.

macOS unsigned `.app` zip (Apple Silicon, cross-compiled on Linux):

```bash
./tools/pack-osx.sh osx-arm64 osx-beta --version 2026.0.0-beta.17
# → artifacts/velopack/osx-beta/
```

## Current Capabilities

- Open a project folder and create/repair `.dodalu/`
- Kanban board with user-defined columns (title, order, background color)
- Board background color and wallpaper (`tile`, `center`, `fit`, `zoom`, `stretch`)
- Cards with title and summary length limits
- Click a card to open its Markdown backing doc (preview + optional in-app edit + external editor)
- Create, edit, and move cards between columns (drag-drop or context menu)
- Board settings UI for columns, appearance, and agent clients

## MCP

Server, CLI, client registrars, guidance writers, and automated tests are in the
tree. **Manual MCP E2E is still outstanding** — see
[docs/backlog.md](docs/backlog.md) and [docs/CurrentState.md](docs/CurrentState.md).

```bash
dotnet run --project src/RossWright.Dodalu.Mcp.Cli
```

## Project Layout

| Path | Role |
|------|------|
| `src/RossWright.Dodalu.App` | Avalonia desktop UI |
| `src/RossWright.Dodalu.Core` | Board schema, store, commands, catalog, MCP facade |
| `src/RossWright.Dodalu.Mcp` | External board MCP server |
| `src/RossWright.Dodalu.Mcp.Cli` | MetalCommand console for MCP board tools |
| `src/RossWright.MetalOculus.Avalonia` | Dockable panes + Markdown viewer |
| `docs/CurrentState.md` | **Handoff map** for continuing development |
| `docs/backlog.md` | Priority queue |
| `docs/McpToolSpec.md` | MCP tool contract |
| `docs/AgentGuidance.md` | Per-client guidance + registration |

Agent collaborators: read `docs/CurrentState.md` first.
