#!/usr/bin/env bash
# Unsigned macOS .app zip for Gatekeeper dogfood (right-click → Open).
# Cross-compiles from Linux/Windows; does not sign or notarize. Not a Velopack
# pack — in-app updates will not apply. Default RID is Apple Silicon.
# Feed channel: osx-alpha by default (unadvertised). Copied to artifacts/velopack/$CHANNEL/.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"

RUNTIME="${RUNTIME:-osx-arm64}"
VERSION="${VERSION:-2026.0.0-beta.18}"
CONFIGURATION="${CONFIGURATION:-Release}"
BUNDLE_ID="${BUNDLE_ID:-com.prossco.dodalu}"
CHANNEL="${CHANNEL:-osx-alpha}"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --runtime|-r) RUNTIME="$2"; shift 2 ;;
    --version|-v) VERSION="$2"; shift 2 ;;
    --configuration) CONFIGURATION="$2"; shift 2 ;;
    --bundle-id) BUNDLE_ID="$2"; shift 2 ;;
    --channel|-c) CHANNEL="$2"; shift 2 ;;
    osx-arm64|osx-x64)
      RUNTIME="$1"
      shift
      ;;
    osx-alpha|osx-beta|osx-stable)
      CHANNEL="$1"
      shift
      ;;
    *)
      if [[ "$1" =~ ^[0-9] ]]; then
        VERSION="$1"
        shift
      else
        echo "Unknown argument: $1" >&2
        echo "Usage: $0 [osx-arm64|osx-x64] [osx-alpha|osx-beta|osx-stable] [--version 2026.0.0-alpha.1]" >&2
        exit 1
      fi
      ;;
  esac
done

case "$RUNTIME" in
  osx-arm64|osx-x64) ;;
  *)
    echo "Runtime must be osx-arm64 (Apple Silicon) or osx-x64 (Intel)." >&2
    exit 1
    ;;
esac

case "$CHANNEL" in
  osx-alpha|osx-beta|osx-stable) ;;
  *)
    echo "Channel must be osx-alpha, osx-beta, or osx-stable." >&2
    exit 1
    ;;
esac

PACK_DIR="$ROOT/src/RossWright.Dodalu.App/bin/$CONFIGURATION/net10.0/$RUNTIME/publish"
STAGE="$ROOT/artifacts/osx/stage"
APP="$STAGE/Dodalu.app"
OUT_DIR="$ROOT/artifacts/osx"
ZIP_NAME="Dodalu-${VERSION}-${RUNTIME}.zip"
ZIP="$OUT_DIR/$ZIP_NAME"
FEED_PACK="$ROOT/artifacts/velopack/$CHANNEL"

"$ROOT/tools/publish-dodalu.sh" \
  --runtime "$RUNTIME" \
  --configuration "$CONFIGURATION" \
  --version "$VERSION"

if [[ ! -f "$PACK_DIR/Dodalu" ]]; then
  echo "Expected published binary missing: $PACK_DIR/Dodalu" >&2
  exit 1
fi

rm -rf "$STAGE"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

cp -a "$PACK_DIR"/. "$APP/Contents/MacOS/"
chmod +x "$APP/Contents/MacOS/Dodalu" "$APP/Contents/MacOS/RossWright.Dodalu.Mcp" || true

if [[ -f "$ROOT/art/logo.png" ]]; then
  cp -f "$ROOT/art/logo.png" "$APP/Contents/Resources/Dodalu.png"
fi

cat > "$APP/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key>
  <string>en</string>
  <key>CFBundleDisplayName</key>
  <string>Dodalu</string>
  <key>CFBundleExecutable</key>
  <string>Dodalu</string>
  <key>CFBundleIdentifier</key>
  <string>${BUNDLE_ID}</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleName</key>
  <string>Dodalu</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleShortVersionString</key>
  <string>${VERSION}</string>
  <key>CFBundleVersion</key>
  <string>${VERSION}</string>
  <key>LSMinimumSystemVersion</key>
  <string>12.0</string>
  <key>NSHighResolutionCapable</key>
  <true/>
  <key>NSPrincipalClass</key>
  <string>NSApplication</string>
</dict>
</plist>
EOF

echo "APPL????" > "$APP/Contents/PkgInfo"

cat > "$STAGE/HOW-TO-OPEN.txt" <<EOF
Dodalu for macOS (${VERSION}, ${RUNTIME})
=========================================

This build is unsigned (not notarized by Apple).

1. Unzip this archive in Finder (you should see Dodalu.app).
2. Right-click Dodalu.app → Open → Open.
   Do not double-click first; Gatekeeper often blocks that.
3. If macOS says the app is damaged, that is Gatekeeper, not a corrupt download.
   In Terminal:

     xattr -cr /path/to/Dodalu.app

   Then right-click → Open again.
4. Optional: drag Dodalu.app into /Applications. Deleting the .app is uninstall.
5. Skip in-app updates. This zip is not a Velopack update channel.

Apple Silicon Macs (M1–M4) need the osx-arm64 zip. Intel Macs need osx-x64.
EOF

mkdir -p "$OUT_DIR"
rm -f "$ZIP"
(
  cd "$STAGE"
  zip -qry "$ZIP" Dodalu.app HOW-TO-OPEN.txt
)

rm -rf "$FEED_PACK"
mkdir -p "$FEED_PACK"
cp -f "$ZIP" "$FEED_PACK/"
cp -f "$STAGE/HOW-TO-OPEN.txt" "$FEED_PACK/README-macos.txt"

echo
echo "Unsigned macOS zip: $ZIP"
echo "Feed pack dir:      $FEED_PACK"
echo
echo "This is not notarized. Testers on a Mac:"
echo "  1. Unzip (double-click the zip in Finder)."
echo "  2. Right-click Dodalu.app → Open → Open (do not double-click first)."
echo "  3. If macOS says the app is damaged: Terminal →"
echo "       xattr -cr ~/Downloads/Dodalu.app"
echo "     then right-click → Open again."
echo "  4. Skip in-app updates; this zip is not a Velopack channel."
echo
echo "Match the zip RID to the Mac: osx-arm64 (M1/M2/M3/M4) or osx-x64 (Intel)."
