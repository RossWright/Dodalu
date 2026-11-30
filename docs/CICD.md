# CI/CD

`RossWright/Dodalu` is the public source repo. GitHub Actions in this repo
packs installers and uploads them to GitHub Releases here. The in-app updater
reads those releases (`https://github.com/RossWright/Dodalu`). The marketing
site lives in `site/`. `dodalu.com` is not pointed at that folder yet.

Windows packs are signed with Azure Artifact Signing when the `release`
environment and its OIDC secrets are configured. See
[AzureTrustedSigning.md](AzureTrustedSigning.md).

## What builds when

| Trigger | Workflow | Packs |
|---------|----------|-------|
| PR or push to `main` | `.github/workflows/ci.yml` | Nothing — `dotnet test` only |
| Push to `main` (also) | `.github/workflows/release-alpha.yml` | Next alpha: `win-alpha` + `linux-alpha` + `osx-alpha`. Skip with `[skip alpha]` in the commit message. |
| Tag `v2026.0.0-N.M` or legacy `v*-alpha*` | `release-alpha.yml` | Same alpha channels |
| Tag `v2026.0.0-N` or legacy `v*-beta*` | `release-beta.yml` | `win-beta` + `linux-beta` only. No macOS. |
| Actions → **Promote** | `.github/workflows/promote.yml` | Repacks the **same git SHA** as the next beta (`2026.0.0-N`) or stable (`2026.0.0`) |
| Actions → `release-stable` | `.github/workflows/release-stable.yml` | `win-stable` + `linux-stable` |

Public users are on **beta**. Graphics, dogfood, and unsigned macOS use
**alpha**. Do not run Promote → beta unless the advertised Windows and Linux
builds should change.

Release workflows run only when `github.repository` is `RossWright/Dodalu`.
Pack jobs upload to GitHub Releases on this repo. They do not upload
installers to Actions artifacts.

## Version trains

`2026.0.0-19.0` (alpha) → `2026.0.0-19` (beta) → `2026.0.0` (stable).

An install still on `2026.0.0-beta.18` does not SemVer-upgrade to a numeric
beta. That install needs one download. Later numeric builds follow
19 → 20 → `2026.0.0`.

Rules live in `src/RossWright.Dodalu.App/Services/Updates/ProductReleaseVersion.cs`
and `tools/dodalu-version.sh`.

## Tag → version

| Git tag | Pack version |
|---------|--------------|
| `v2026.0.0-19.0` | `2026.0.0-19.0` (alpha) |
| `v2026.0.0-19` | `2026.0.0-19` (beta) |
| `v2026.0.0-beta.18` | `2026.0.0-beta.18` (legacy beta) |
| `v2026.0.0` | `2026.0.0` (stable) |

Alpha and beta GitHub Releases are marked prerelease. Stable releases are not.
The updater uses that flag together with the packed channel.

## Channels and artifacts

| Channel | When | Produced | Who sees it |
|---------|------|----------|-------------|
| `win-beta` / `linux-beta` | Promote / `v2026.0.0-N` / `v*-beta*` | Setup, MSI, AppImage, `.deb`, nupkg | Homepage and in-app beta updates |
| `win-alpha` / `linux-alpha` / `osx-alpha` | Push `main` / `v2026.0.0-N.M` | Same shapes, plus an unsigned Mac zip | Alpha installs only |
| `win-stable` / `linux-stable` | Promote → stable | Same shapes | Stable installs |

Each release includes `releases.<channel>.json` so Velopack can find the
channel on that GitHub Release.

Local pack scripts (reused by CI):

- [`tools/dodalu-version.sh`](../tools/dodalu-version.sh) — next alpha / promote / MSI map
- [`tools/publish-github-release.sh`](../tools/publish-github-release.sh) — upload one channel to this repo's GitHub Release. CI uses `GITHUB_TOKEN`.
- [`tools/ci-publish-channel.sh`](../tools/ci-publish-channel.sh) — CI wrapper around that upload
- [`tools/pack-velopack.ps1`](../tools/pack-velopack.ps1) — Windows (and optional Linux via pwsh); Windows also builds the IT MSI
- [`tools/pack-msi.ps1`](../tools/pack-msi.ps1) — dual-purpose WiX MSI. `DISABLEUPDATES=1` turns phone-home off ([IT.md](IT.md))
- [`tools/pack-velopack.sh`](../tools/pack-velopack.sh) — Linux AppImage
- [`tools/pack-osx.sh`](../tools/pack-osx.sh) — unsigned macOS `.app` zip
- [`tools/pack-deb.sh`](../tools/pack-deb.sh) — `.deb` wrapping the AppImage
- [`tools/publish-releases.ps1`](../tools/publish-releases.ps1) — local Windows pack and upload

## URLs

| URL | Purpose |
|-----|---------|
| `https://github.com/RossWright/Dodalu` | Source |
| `https://github.com/RossWright/Dodalu/releases` | Installers and in-app updates |
| `site/` in this repo | Marketing site, served when GitHub Pages is turned on for that folder |
| `https://dodalu.com/` | Product domain. Not pointed at `site/` yet |

App default: `https://github.com/RossWright/Dodalu`
(`VelopackUpdateService.DefaultReleasesUrl`). A beta install follows
`win-beta` or `linux-beta`. The macOS zip is not a Velopack install.

## How to cut an alpha

Push `main`. Actions tags and packs the next `2026.0.0-N.M`. Or tag it:

```bash
git tag v2026.0.0-20.2
git push origin v2026.0.0-20.2
```

Put `[skip alpha]` in the commit message to push `main` without packing.
Testers use the GitHub Release for that tag.

## How to promote

Actions → **Promote** → `from` = the alpha tag (`v2026.0.0-20.1`) → `to` =
`beta`. That packs `2026.0.0-20` from that SHA onto `win-beta` and
`linux-beta`. Later, Promote `from` = `v2026.0.0-20` → `to` = `stable`
packs `2026.0.0`.

Or dispatch `release-beta` with `ref` set to the alpha tag.

## How to cut a beta

```bash
git tag v2026.0.0-20
git push origin v2026.0.0-20
```

Actions packs Windows and Linux beta and uploads that GitHub Release.

Installed numeric betas see the newer train. Installs still on
`2026.0.0-beta.18` need one download of a numeric beta.

## Signing secrets

Windows jobs use the `release` environment and OIDC. Secret names are in
[AzureTrustedSigning.md](AzureTrustedSigning.md). They stay in GitHub Actions
secrets. Do not commit them.

## Cost

- GitHub Actions minutes for pack jobs
- Domain `dodalu.com` when DNS moves to Pages for `site/`
- Do not store Velopack installers in Actions artifacts. Packs are hundreds of
  MB and share a small account-wide Actions storage quota

## Deferred

- Snap Store upload (`pack-snap.sh` remains local/manual)
- Point homepage download buttons at stable after the first stable release
- Apple Developer ID and a notarized macOS `.pkg` (unsigned zip until then)
- Turn on GitHub Pages for `site/` and point `dodalu.com` at it

Signing details: [AzureTrustedSigning.md](AzureTrustedSigning.md).

## Related docs

- [Installer.md](Installer.md) — packaging and update behavior
- [CurrentState.md](CurrentState.md) — handoff map
- [backlog.md](backlog.md) — priorities
