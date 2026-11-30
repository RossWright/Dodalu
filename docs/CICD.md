# CI/CD (alpha on push → promote to beta/stable → public Pages)

Pack jobs now upload Velopack files and installers to GitHub Releases on
**this** repo (`tools/publish-github-release.sh`). The app default is
`https://github.com/RossWright/Dodalu`. CI no longer commits a Pages `/feed/`
on Dodalu-Releases. `dodalu.com` still points at that repo until DNS is
switched. The sections below still describe the previous split.

Tag-driven beta releases from the private Dodalu source repo into the public
`Dodalu-Releases` GitHub Pages site at **dodalu.com**. Windows packs are signed
with Azure Artifact Signing when CI secrets + Environment `release` OIDC are
configured — see [AzureTrustedSigning.md](AzureTrustedSigning.md).

## Repos

| Repo | Visibility | Role |
|------|------------|------|
| [`RossWright/Dodalu`](https://github.com/RossWright/Dodalu) | Private | Source, tests, pack scripts, Actions that build installers |
| [`RossWright/Dodalu-Releases`](https://github.com/RossWright/Dodalu-Releases) | Public | Marketing site + Velopack `/feed/` + GitHub Releases (installer download counts) |

`dodalu.com` still resolves to **Dodalu-Releases**. Leave that DNS alone until
the site in `site/` is the one Pages should serve. The source repo is still
private, and its history still contains a removed private key, so it
must not be made public as-is.

## What builds when

| Trigger | Workflow | Packs |
|---------|----------|-------|
| PR or push to `main` | `.github/workflows/ci.yml` | Nothing — `dotnet test` only |
| Push to `main` (also) | `.github/workflows/release-alpha.yml` | Next alpha: `win-alpha` + `linux-alpha` + `osx-alpha`. **No** homepage change. Skip with `[skip alpha]` in the commit message. |
| Tag `v2026.0.0-N.M` or legacy `v*-alpha*` | `release-alpha.yml` | Same alpha channels |
| Tag `v2026.0.0-N` or legacy `v*-beta*` | `release-beta.yml` | `win-beta` + `linux-beta` only. Homepage MSI follows `Dodalu-win-beta.msi`. No macOS. |
| Actions → **Promote** | `.github/workflows/promote.yml` | Repacks the **same git SHA** as the next beta (`2026.0.0-N`) or stable (`2026.0.0`) |
| Actions → `release-stable` | `.github/workflows/release-stable.yml` | `win-stable` + `linux-stable` (homepage stays on beta until we point it there) |

Public users are on **beta**. Graphics, dogfood, and unsigned macOS use
**alpha**. Do not run Promote → beta unless the advertised Windows/Linux
builds should change.

## Product version scheme

Market versions are **`year.major.minor`** plus a numeric train:

| Lane | Version | Meaning |
|------|---------|---------|
| Alpha | `2026.0.0-19.0` | First attempt at producing beta 19 of `2026.0.0` |
| Alpha | `2026.0.0-19.1` | Second attempt at that same beta |
| Beta | `2026.0.0-19` | Promoted alpha (same commit, new pack) |
| Stable | `2026.0.0` | Promoted beta |

Legacy tags `2026.0.0-beta.18` / `2026.0.0-alpha.1` still parse. After
`beta.18`, the next auto-alpha is **`2026.0.0-19.0`**.

SemVer alone would treat `2026.0.0-19` as *older* than `2026.0.0-beta.18`
(numeric labels lose to words) and `2026.0.0-19.0` as *newer* than
`2026.0.0-19`. Lanes stay on separate Velopack channels. The app compares
by train → lane → attempt (`ProductReleaseVersion`). **Existing
`*-beta.*` installs will not auto-update onto `2026.0.0-19`** — first
numeric beta is a one-time download (or the channel alias
`Dodalu-win-beta.msi`). Builds that include the new comparer will then
follow 19 → 20 → `2026.0.0`.

Rules live in `src/RossWright.Dodalu.App/Services/Updates/ProductReleaseVersion.cs`
and `tools/dodalu-version.sh`.

## Tag → version

| Git tag | `vpk` / pack version |
|---------|----------------------|
| `v2026.0.0-19.0` | `2026.0.0-19.0` (alpha; strip leading `v`) |
| `v2026.0.0-19` | `2026.0.0-19` (beta) |
| `v2026.0.0-beta.18` | `2026.0.0-beta.18` (legacy beta) |
| `v2026.0.0` | `2026.0.0` (stable) |

## Architecture

```
Private Dodalu                    Public Dodalu-Releases
─────────────────                 ─────────────────────
PR / main ──► ci.yml (test)
push main ──► release-alpha.yml (auto 2026.0.0-N.M)
tag v2026.0.0-N.M / v*-alpha*
                 ├─ windows-latest → win-alpha (+ MSI) ──► /feed/ only (no homepage)
                 ├─ ubuntu-latest  → linux-alpha       ──► /feed/ only
                 └─ ubuntu-latest  → osx-alpha zip     ──► /feed/ only (unsigned Mac)
Promote / tag v2026.0.0-N / v*-beta*
                 ├─ windows-latest → pack+sign win-beta + MSI ──► /feed/ + homepage MSI
                 └─ ubuntu-latest  → pack linux-beta           ──► /feed/ (linux)
                                                          │
                                                          ▼
                                              https://dodalu.com/
                                              https://dodalu.com/feed/
```

Pack jobs publish their own channel into Dodalu-Releases. They do **not** upload
installers to Actions artifacts (that quota is small and account-wide; the public
feed is the durable store). Concurrent feed pushes rebase and retry.
## Channels and artifacts

| Channel | Runner | Produced | Advertised |
|---------|--------|----------|------------|
| `win-beta` / `linux-beta` | Promote / `v2026.0.0-N` / `v*-beta*` | Setup / MSI / AppImage / `.deb` / nupkg | Homepage + `/feed/` |
| `win-alpha` / `linux-alpha` / `osx-alpha` | Push `main` / `v2026.0.0-N.M` | Same shapes + unsigned Mac zip | `/feed/` only (alpha heading). **Not** on dodalu.com buttons. |
| `osx-beta` | *retired* | Leftover zip may remain in `/feed/` | Do not publish new osx-beta |
| `win-stable` / `linux-stable` | Promote → stable | Same shapes | `/feed/` (homepage stays beta until we switch it) |

Local pack scripts (reused by CI):

- [`tools/dodalu-version.sh`](../tools/dodalu-version.sh) — next alpha / promote / MSI map
- [`tools/publish-github-release.sh`](../tools/publish-github-release.sh) — attach Setup / MSI / AppImage / `.deb` / Mac zip to a per-version GitHub Release (counts). Needs `DODALU_RELEASES_TOKEN`. Deploy keys cannot create Releases.
- [`tools/pack-velopack.ps1`](../tools/pack-velopack.ps1) — Windows (and optional Linux via pwsh); Windows also builds the IT MSI
- [`tools/pack-msi.ps1`](../tools/pack-msi.ps1) — dual-purpose WiX MSI + `dodalu-no-self-update` sidecar; `DISABLEUPDATES=1` for phone-home off ([IT.md](IT.md))
- [`tools/update-site-downloads.sh`](../tools/update-site-downloads.sh) — homepage MSI button for **beta** MSIs only (`win-beta` publish)
- [`tools/pack-velopack.sh`](../tools/pack-velopack.sh) — Linux AppImage
- [`tools/pack-osx.sh`](../tools/pack-osx.sh) — unsigned macOS `.app` zip (`osx-arm64` / `osx-x64`)
- [`tools/pack-deb.sh`](../tools/pack-deb.sh) — `.deb` wrapping the AppImage
- [`tools/publish-feed.sh`](../tools/publish-feed.sh) — multi-channel sync into a releases clone (CI + local)
- [`tools/ci-publish-channel.sh`](../tools/ci-publish-channel.sh) — CI: sync one channel and push with rebase retry
- [`tools/publish-releases.ps1`](../tools/publish-releases.ps1) — Windows-local pack + feed sync cousin

Feed sync **replaces only files belonging to the channel being published** so
Windows, Linux, and macOS beta artifacts do not wipe each other. Marketing files at the
releases repo root (`index.html`, `CNAME`, assets) are never touched by feed sync.

## URLs

| URL | Purpose |
|-----|---------|
| `https://dodalu.com/` | Marketing homepage |
| `https://dodalu.com/feed/` | Downloads index + Velopack update feed |
| `https://rosswright.github.io/Dodalu-Releases/` | github.io fallback until / if DNS lags |
| `https://rosswright.github.io/Dodalu-Releases/feed/` | Same feed on github.io |

App default feed: `https://dodalu.com/feed/` (`VelopackUpdateService.DefaultReleasesUrl`).
A beta-installed app already uses channel `win-beta` / `linux-beta`; no extra
toggle is required for dogfood. The macOS zip is **not** a Velopack install — skip
in-app updates on that build.

## DNS for `dodalu.com` (registrar)

GitHub Pages for this product is **`RossWright/Dodalu-Releases`**. Default host:
`rosswright.github.io`.

### Apex `dodalu.com`

Four `A` records (and optional `AAAA`):

| Type | Name | Value |
|------|------|-------|
| A | `@` | `185.199.108.153` |
| A | `@` | `185.199.109.153` |
| A | `@` | `185.199.110.153` |
| A | `@` | `185.199.111.153` |
| AAAA | `@` | `2606:50c0:8000::153` |
| AAAA | `@` | `2606:50c0:8001::153` |
| AAAA | `@` | `2606:50c0:8002::153` |
| AAAA | `@` | `2606:50c0:8003::153` |

### `www.dodalu.com` (recommended)

| Type | Name | Value |
|------|------|-------|
| CNAME | `www` | `rosswright.github.io` |

### In the releases repo

- File `CNAME` at repo root containing exactly: `dodalu.com`
- Settings → Pages → Custom domain: `dodalu.com` → wait for DNS check → **Enforce HTTPS**
- Deploy from branch `main` / `/` (root)
- Keep `.nojekyll` at repo root so underscore / dotted feed files are served

Remove conflicting apex records (old A/CNAME/ALIAS) that are not the GitHub Pages
set above, or HTTPS certificate issuance can fail.

## How to cut an alpha (dogfood / Mac / installer chrome)

Push `main`. CI tags and packs the next `2026.0.0-N.M` (after `beta.18`,
that is `2026.0.0-19.0`). Or tag it yourself:

```bash
git tag v2026.0.0-19.0
git push origin v2026.0.0-19.0
```

Does **not** change the homepage. Testers use `https://dodalu.com/feed/`
(alpha heading; installer links go to the GitHub Release for counts) or
`https://github.com/RossWright/Dodalu-Releases/releases/tag/v2026.0.0-19.0`.

Put `[skip alpha]` in the commit message to push `main` without packing.

## How to promote (same commit, new lane)

Actions → **Promote** → `from` = the alpha tag (`v2026.0.0-19.0`) → `to` =
`beta`. That packs `2026.0.0-19` from that SHA onto `win-beta` /
`linux-beta`. Later, Promote `from` = `v2026.0.0-19` → `to` = `stable`
packs `2026.0.0`.

Or dispatch `release-beta` with `ref=v2026.0.0-19.0` and empty version.

## How to cut a beta (legacy / explicit)

```bash
# Only when the public beta feed should change:
git tag v2026.0.0-19
git push origin v2026.0.0-19
```

Actions packs Windows + Linux beta and pushes `/feed/` on Dodalu-Releases.

**Tester install**

1. Open `https://dodalu.com/feed/`
2. Download Windows Setup or the MSI (Everyone / Just me), Linux AppImage / `.deb`, or the macOS `.app` zip
3. Install / run; Windows and Linux in-app update checks that feed for the packed channel.
   macOS: unzip, right-click `Dodalu.app` → Open (unsigned; no in-app updates).

**Next beta:** Promote an approved alpha. Installed **numeric** betas see
the newer train. Installs still on `2026.0.0-beta.18` need one download
of `2026.0.0-19` (SemVer will not offer it).

**Dry-run:** Actions → `release-beta` → Run workflow → `version` =
`2026.0.0-19` and `ref` = the alpha tag.

## Deploy secret (private → public)

`release-beta.yml` checks out Dodalu-Releases and pushes feed commits. On
**private** `RossWright/Dodalu` → Settings → Secrets and variables → Actions,
add **one** of:

| Secret name | Use |
|-------------|-----|
| `DODALU_RELEASES_DEPLOY_KEY` | SSH deploy key with **write** access to Dodalu-Releases only (preferred) |
| `DODALU_RELEASES_TOKEN` | Fine-scoped PAT with `contents: write` on Dodalu-Releases. **Required** for GitHub Release download counts (API). Git push can still use the deploy key. |

**Deploy key setup:** on Dodalu-Releases → Settings → Deploy keys → add public
key with **Allow write access**; put the private key PEM in
`DODALU_RELEASES_DEPLOY_KEY` on the private Dodalu repo.

Never grant the token write access beyond Dodalu-Releases; Actions already has
`GITHUB_TOKEN` for the source repo.

## Cost (expected)

- GitHub Free private Actions minutes (~2k/month) for pack jobs
- Free GitHub Pages for Dodalu-Releases
- Domain you already own; signing later
- **Do not** store Velopack installers in Actions artifacts — self-contained
  packs are hundreds of MB each and share a small account-wide Actions storage
  quota (recalculated only every 6–12 hours after expiry)

## Deferred

- Snap Store upload (`pack-snap.sh` remains local/manual)
- Point homepage download buttons at `win-stable` after the first stable
- Apple Developer ID + notarized macOS `.pkg` (unsigned zip ships until then)

Signing details / OIDC Environment credential: [AzureTrustedSigning.md](AzureTrustedSigning.md).

## Related docs

- [Installer.md](Installer.md) — Velopack product decisions, local publish
- [CurrentState.md](CurrentState.md) — handoff map
- [backlog.md](backlog.md) — priorities
- [AzureTrustedSigning.md](AzureTrustedSigning.md) — signing later
