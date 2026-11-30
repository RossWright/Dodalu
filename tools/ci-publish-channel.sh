#!/usr/bin/env bash
# Upload one packed Velopack channel to GitHub Releases on this repo.
# --releases-repo is accepted and ignored. The feed no longer lives in a
# second git checkout.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
CHANNEL=""
VERSION=""
PACK_DIR=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --channel) CHANNEL="$2"; shift 2 ;;
    --version) VERSION="$2"; shift 2 ;;
    --pack-dir) PACK_DIR="$2"; shift 2 ;;
    --releases-repo)
      echo "Ignoring --releases-repo $2 (installers publish to GitHub Releases on this repo)." >&2
      shift 2
      ;;
    *)
      echo "Unknown argument: $1" >&2
      echo "Usage: $0 --channel win-beta --version 2026.0.0-beta.13 [--pack-dir PATH]" >&2
      exit 1
      ;;
  esac
done

if [[ -z "$CHANNEL" || -z "$VERSION" ]]; then
  echo "--channel and --version are required" >&2
  exit 1
fi

PACK_DIR="${PACK_DIR:-$ROOT/artifacts/velopack/$CHANNEL}"
if [[ ! -d "$PACK_DIR" ]]; then
  echo "Pack directory not found: $PACK_DIR" >&2
  exit 1
fi

chmod +x "$ROOT/tools/publish-github-release.sh"
"$ROOT/tools/publish-github-release.sh" --version "$VERSION" --pack-dir "$PACK_DIR"
echo "Published $CHANNEL $VERSION to GitHub Releases."
