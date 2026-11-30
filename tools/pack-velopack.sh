#!/usr/bin/env bash
# Linux cousin of pack-velopack.ps1 — publish linux-x64 and pack a Velopack AppImage.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"

CHANNEL="${CHANNEL:-linux-stable}"
VERSION="${VERSION:-2026.0.0-beta.18}"
CONFIGURATION="${CONFIGURATION:-Release}"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --channel|-c)
      CHANNEL="$2"
      shift 2
      ;;
    --version|-v)
      VERSION="$2"
      shift 2
      ;;
    --configuration)
      CONFIGURATION="$2"
      shift 2
      ;;
    win-stable|win-beta|win-alpha|linux-stable|linux-beta|linux-alpha)
      CHANNEL="$1"
      shift
      ;;
    *)
      # Bare version token, e.g. ./tools/pack-velopack.sh 0.1.0
      if [[ "$1" =~ ^[0-9] ]]; then
        VERSION="$1"
        shift
      else
        echo "Unknown argument: $1" >&2
        echo "Usage: $0 [linux-stable|linux-beta|linux-alpha] [--version 0.1.0]" >&2
        exit 1
      fi
      ;;
  esac
done

case "$CHANNEL" in
  linux-stable|linux-beta|linux-alpha) ;;
  win-stable|win-beta|win-alpha)
    echo "Windows channels: use tools/pack-velopack.ps1 on Windows (or pwsh)." >&2
    exit 1
    ;;
  *)
    echo "Unknown channel: $CHANNEL" >&2
    exit 1
    ;;
esac

RUNTIME=linux-x64
MAIN_EXE=Dodalu
ICON="$ROOT/art/logo.png"
PACK_DIR="$ROOT/src/RossWright.Dodalu.App/bin/$CONFIGURATION/net10.0/$RUNTIME/publish"
OUT="$ROOT/artifacts/velopack/$CHANNEL"

"$ROOT/tools/publish-dodalu.sh" \
  --runtime "$RUNTIME" \
  --configuration "$CONFIGURATION" \
  --version "$VERSION"

if [[ ! -x "$PACK_DIR/$MAIN_EXE" ]]; then
  echo "Expected published binary missing: $PACK_DIR/$MAIN_EXE" >&2
  exit 1
fi

if ! command -v vpk >/dev/null 2>&1; then
  echo "Installing vpk dotnet tool..."
  mkdir -p "$DOTNET_ROOT/tools"
  dotnet tool update -g vpk
fi

mkdir -p "$OUT"

# On Linux, vpk pack produces a self-updating AppImage (no Setup installer).
vpk pack \
  --packId Dodalu \
  --packVersion "$VERSION" \
  --packDir "$PACK_DIR" \
  --mainExe "$MAIN_EXE" \
  --channel "$CHANNEL" \
  --runtime "$RUNTIME" \
  --icon "$ICON" \
  --categories "Utility;Development;" \
  --outputDir "$OUT" \
  --packTitle Dodalu

echo
echo "Velopack AppImage artifacts in $OUT"
ls -lh "$OUT"/*.AppImage 2>/dev/null || ls -lh "$OUT"

# Friendly first-install .deb (menu entry + /opt AppImage; updates stay Velopack).
"$ROOT/tools/pack-deb.sh" --channel "$CHANNEL" --version "$VERSION" --output-dir "$OUT"

echo
echo "First install (recommended):"
echo "  sudo apt install \"$OUT/dodalu_${VERSION}_amd64.deb\""
echo "  # Super → Dodalu → pin to Dash"
echo
echo "Portable AppImage (no system install):"
echo "  chmod +x \"$OUT/Dodalu-${CHANNEL}.AppImage\""
echo "  \"$OUT/Dodalu-${CHANNEL}.AppImage\""
echo "If the AppImage fails to mount (missing fuse2), try:"
echo "  APPIMAGE_EXTRACT_AND_RUN=1 \"$OUT/Dodalu-${CHANNEL}.AppImage\""
