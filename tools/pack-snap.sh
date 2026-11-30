#!/usr/bin/env bash
# Publish linux-x64 and pack a strict Snap (App Center install).
# Updates for snap installs come from snapd, not Velopack.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"

VERSION="${VERSION:-2026.0.0-beta.18}"
CONFIGURATION="${CONFIGURATION:-Release}"
CHANNEL="${CHANNEL:-linux-stable}"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version|-v) VERSION="$2"; shift 2 ;;
    --configuration) CONFIGURATION="$2"; shift 2 ;;
    --channel|-c) CHANNEL="$2"; shift 2 ;;
    *)
      if [[ "$1" =~ ^[0-9] ]]; then
        VERSION="$1"
        shift
      else
        echo "Unknown argument: $1" >&2
        echo "Usage: $0 [--version 0.1.0]" >&2
        exit 1
      fi
      ;;
  esac
done

if ! command -v snapcraft >/dev/null 2>&1; then
  echo "snapcraft is required. Install with: sudo snap install snapcraft --classic" >&2
  exit 1
fi

PUBLISH_DIR="$ROOT/artifacts/snap/linux-x64-publish"
OUT_DIR="$ROOT/artifacts/snap"
SNAPCRAFT_YAML="$ROOT/snap/snapcraft.yaml"

mkdir -p "$OUT_DIR"
rm -rf "$PUBLISH_DIR"

"$ROOT/tools/publish-dodalu.sh" \
  --runtime linux-x64 \
  --configuration "$CONFIGURATION" \
  --version "$VERSION"

# Stage publish output where snapcraft.yaml expects it.
mkdir -p "$(dirname "$PUBLISH_DIR")"
cp -a "$ROOT/src/RossWright.Dodalu.App/bin/$CONFIGURATION/net10.0/linux-x64/publish" "$PUBLISH_DIR"

# Keep gui icon in sync with product art.
mkdir -p "$ROOT/snap/gui"
cp -f "$ROOT/art/logo.png" "$ROOT/snap/gui/dodalu.png"

# Bump version in snapcraft.yaml for this pack.
if grep -qE '^version:' "$SNAPCRAFT_YAML"; then
  sed -i -E "s/^version: .*/version: \"$VERSION\"/" "$SNAPCRAFT_YAML"
fi

echo "Packing snap (destructive-mode on host)..."
cd "$ROOT"
# Host pack avoids Multipass/LXD for a prebuilt dump payload.
snapcraft pack --destructive-mode --verbosity brief

shopt -s nullglob
SNAPS=( "$ROOT"/dodalu_"${VERSION}"_amd64.snap "$ROOT"/dodalu_*.snap )
if [[ ${#SNAPS[@]} -eq 0 ]]; then
  echo "snapcraft finished but no .snap was found in $ROOT" >&2
  exit 1
fi

# Prefer exact version match; otherwise take newest.
TARGET=""
for s in "${SNAPS[@]}"; do
  if [[ "$(basename "$s")" == "dodalu_${VERSION}_amd64.snap" ]]; then
    TARGET="$s"
    break
  fi
done
TARGET="${TARGET:-${SNAPS[0]}}"

mkdir -p "$OUT_DIR"
mv -f "$TARGET" "$OUT_DIR/"
SNAP_PATH="$OUT_DIR/$(basename "$TARGET")"

echo
echo "Snap package: $SNAP_PATH"
ls -lh "$SNAP_PATH"
echo
echo "Install locally (not from Snap Store yet):"
echo "  sudo snap remove dodalu  # if a classic build is already installed"
echo "  sudo snap install --dangerous \"$SNAP_PATH\""
echo "Projects on /media or /mnt also need:"
echo "  sudo snap connect dodalu:removable-media"
echo "Then Super → Dodalu → pin to Dash."
echo
echo "Snap Store (App Center lists the stable channel):"
echo "  snapcraft login"
echo "  snapcraft upload --release=edge \"$SNAP_PATH\""
echo "grade: devel can release to edge and beta only. After a smoke test,"
echo "set grade: stable, repack, and release to stable for App Center search."
echo
echo "Note: Snap updates use snapd (snap refresh). Velopack in-app updates"
echo "apply to the Windows Setup / Linux AppImage (.deb) builds, not the Snap."
