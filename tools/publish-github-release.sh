#!/usr/bin/env bash
# Attach one packed channel to a GitHub Release on this repo.
# Velopack's GithubSource reads releases.<channel>.json from that release.
# Human installers on the same release are the website download files.
#
# Requires GH_TOKEN (Actions: github.token with contents:write) or
# DODALU_RELEASES_TOKEN. Default repo is the current GitHub repo, then
# RossWright/Dodalu.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
REPO="${DODALU_RELEASES_REPO:-${GITHUB_REPOSITORY:-RossWright/Dodalu}}"
VERSION=""
PACK_DIR=""

usage() {
  echo "Usage: $0 --version 2026.0.0-19.0 --pack-dir artifacts/velopack/win-alpha" >&2
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version) VERSION="$2"; shift 2 ;;
    --pack-dir) PACK_DIR="$2"; shift 2 ;;
    -h|--help) usage; exit 0 ;;
    *)
      echo "Unknown argument: $1" >&2
      usage
      exit 1
      ;;
  esac
done

if [[ -z "$VERSION" || -z "$PACK_DIR" ]]; then
  usage
  exit 1
fi

if [[ ! -d "$PACK_DIR" ]]; then
  echo "Pack directory not found: $PACK_DIR" >&2
  exit 1
fi

TOKEN="${GH_TOKEN:-${DODALU_RELEASES_TOKEN:-}}"
if [[ -z "$TOKEN" ]]; then
  echo "Skipping GitHub Release $VERSION (set GH_TOKEN or DODALU_RELEASES_TOKEN)." >&2
  exit 0
fi
export GH_TOKEN="$TOKEN"
export GH_REPO="$REPO"

if ! command -v gh >/dev/null 2>&1; then
  echo "gh is required to publish GitHub Release assets." >&2
  exit 1
fi

TAG="v${VERSION#v}"
LANE="stable"
if [[ -x "$ROOT/tools/dodalu-version.sh" ]]; then
  LANE="$("$ROOT/tools/dodalu-version.sh" lane "$VERSION" || echo stable)"
fi

NOTES="Installers for ${VERSION}. An installed copy checks GitHub Releases on ${REPO} (Velopack)."
TITLE="Dodalu ${VERSION}"
PRE=()
if [[ "$LANE" != "stable" ]]; then
  PRE=(--prerelease)
  NOTES="Pre-release (${LANE}). ${NOTES}"
fi

if ! gh release view "$TAG" --repo "$REPO" >/dev/null 2>&1; then
  # Pack jobs for each OS share one tag. A create race loses; the view then succeeds.
  gh release create "$TAG" \
    --repo "$REPO" \
    --title "$TITLE" \
    --notes "$NOTES" \
    "${PRE[@]}" \
    || gh release view "$TAG" --repo "$REPO" >/dev/null
fi

mapfile -t FILES < <(find "$PACK_DIR" -maxdepth 1 -type f ! -name '*.log' ! -name 'trusted-signing-metadata.json' | sort)

if [[ ${#FILES[@]} -eq 0 ]]; then
  echo "No files to attach for $TAG from $PACK_DIR."
  exit 0
fi

gh release upload "$TAG" "${FILES[@]}" --repo "$REPO" --clobber
echo "Attached ${#FILES[@]} file(s) to $REPO $TAG"
