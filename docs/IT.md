# Dodalu for IT

Admin switches for a managed Windows install. Product packaging decisions
live in [Installer.md](Installer.md). Users never need this page.

Dodalu is a local kanban app. Boards and MCP do not need the public internet.
The only automatic outbound check is the **update check** against GitHub Releases (`https://github.com/RossWright/Dodalu`), unless `updateFeedUrl` points somewhere else.

## Recommended deploy

```text
msiexec /i Dodalu-<version>-win-x64.msi ALLUSERS=1 /qn
```

Just this user (no admin):

```text
msiexec /i Dodalu-<version>-win-x64.msi MSIINSTALLPERUSER=1 ALLUSERS="" /qn
```

Interactive: double-click the MSI and choose **Everyone** (Program Files) or
**Just me** (`%LocalAppData%\Programs\Dodalu`).

A new version is a new MSI you approve. Dodalu never runs `msiexec` itself.
Users may check the feed and **save** the newer MSI to a folder they choose.

## Turn all update phone-home off

Any one of these is enough. Dodalu then:

- does not contact the update feed
- hides Check for updates, last-checked time, and “When an update is available”
- keeps the version line and the dodalu.com learn-more link

| Mechanism | How |
|-----------|-----|
| MSI property | `DISABLEUPDATES=1` on install. Writes the sidecar and a `DisableUpdateChecks=1` registry value (HKLM when Everyone, HKCU when Just me). |
| Sidecar | File `dodalu-no-phone-home` next to `Dodalu.exe`. |
| App registry | `HKLM` or `HKCU` `\Software\Pross Co\Dodalu` `DisableUpdateChecks` = `1` (DWORD). |
| GPO | `HKLM` or `HKCU` `\Software\Policies\Pross Co\Dodalu` `DisableUpdateChecks` = `1` (DWORD). |

Silent lock-down:

```text
msiexec /i Dodalu-<version>-win-x64.msi ALLUSERS=1 DISABLEUPDATES=1 /qn
```

After install, GPO or a registry write works without rebuilding the MSI.
Removing the sidecar and setting the DWORD to `0` (or deleting it) turns
checks back on.

`dodalu-no-self-update` is a different file. Every MSI has it. It only
blocks **applying** a Velopack update — not checking, unless you also set
the phone-home switch above.

## What this does not cover

- Opening [dodalu.com](https://www.dodalu.com) from Settings is a user click, not a check.
- Crash or usage telemetry is not in this MSI (those features are not shipped).

## Inventory

| Item | Value |
|------|--------|
| Product | Dodalu |
| Publisher | Pross Co |
| UpgradeCode | `90e73730-bf6b-4ab0-a03c-6527315d7a97` (stable for the MSI line) |
| ProductVersion | Windows Installer major must be &lt; 256. Legacy `2026.0.0-beta.18` → `26.0.18`; alpha `2026.0.0-19.0` → `26.0.1900`; beta `2026.0.0-19` → `26.0.1999`; stable `2026.0.0` → `26.0.50000`. Filename and ARP still use the market version. |
| Architecture | x64 |
| Per-machine folder | `Program Files\Dodalu` |
| Per-user folder | `%LocalAppData%\Programs\Dodalu` |
| User data (left on uninstall) | `%AppData%\Dodalu`, `%LocalAppData%\Dodalu` |
