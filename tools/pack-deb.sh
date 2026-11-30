#!/usr/bin/env bash
# Wrap a Velopack AppImage in an Ubuntu/Debian .deb for first install.
# Desktop integration under /usr/share; AppImage at /opt/Dodalu/Dodalu.AppImage
# so Velopack can replace it in place for updates.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"

CHANNEL="${CHANNEL:-linux-stable}"
VERSION="${VERSION:-2026.0.0-beta.18}"
APPIMAGE=""
OUT_DIR=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --channel|-c) CHANNEL="$2"; shift 2 ;;
    --version|-v) VERSION="$2"; shift 2 ;;
    --appimage) APPIMAGE="$2"; shift 2 ;;
    --output-dir|-o) OUT_DIR="$2"; shift 2 ;;
    *)
      echo "Unknown argument: $1" >&2
      echo "Usage: $0 --channel linux-stable --version 0.1.0 [--appimage PATH]" >&2
      exit 1
      ;;
  esac
done

case "$CHANNEL" in
  linux-stable|linux-beta|linux-alpha) ;;
  *)
    echo "pack-deb.sh only supports linux-* channels (got: $CHANNEL)" >&2
    exit 1
    ;;
esac

if ! command -v dpkg-deb >/dev/null 2>&1; then
  echo "dpkg-deb is required (install dpkg-dev / use Ubuntu)." >&2
  exit 1
fi

OUT_DIR="${OUT_DIR:-$ROOT/artifacts/velopack/$CHANNEL}"
APPIMAGE="${APPIMAGE:-$OUT_DIR/Dodalu-${CHANNEL}.AppImage}"
ICON_SRC="$ROOT/art/logo.png"
DEB_NAME="dodalu_${VERSION}_amd64.deb"
DEB_PATH="$OUT_DIR/$DEB_NAME"

if [[ ! -f "$APPIMAGE" ]]; then
  echo "AppImage not found: $APPIMAGE" >&2
  echo "Run tools/pack-velopack.sh first." >&2
  exit 1
fi

if [[ ! -f "$ICON_SRC" ]]; then
  echo "Icon not found: $ICON_SRC" >&2
  exit 1
fi

STAGE="$(mktemp -d "${TMPDIR:-/tmp}/dodalu-deb.XXXXXX")"
cleanup() { rm -rf "$STAGE"; }
trap cleanup EXIT

# Reverse-DNS id for AppStream / desktop (display name stays "Dodalu").
APP_ID="com.dodalu.Dodalu"

mkdir -p \
  "$STAGE/DEBIAN" \
  "$STAGE/opt/Dodalu" \
  "$STAGE/usr/share/applications" \
  "$STAGE/usr/share/metainfo" \
  "$STAGE/usr/share/icons/hicolor/256x256/apps" \
  "$STAGE/usr/share/pixmaps" \
  "$STAGE/usr/share/doc/dodalu"

install -m 755 "$APPIMAGE" "$STAGE/opt/Dodalu/Dodalu.AppImage"
cat > "$STAGE/opt/Dodalu/dodalu-mcp" <<'EOF'
#!/bin/sh
# Durable MCP entry for chat clients. Do not point clients at /tmp/.mount_*.
exec /opt/Dodalu/Dodalu.AppImage --mcp "$@"
EOF
chmod 755 "$STAGE/opt/Dodalu/dodalu-mcp"
mkdir -p "$STAGE/usr/bin"
ln -s /opt/Dodalu/dodalu-mcp "$STAGE/usr/bin/dodalu-mcp"
install -m 644 "$ICON_SRC" "$STAGE/usr/share/icons/hicolor/256x256/apps/dodalu.png"
install -m 644 "$ICON_SRC" "$STAGE/usr/share/pixmaps/dodalu.png"

cat > "$STAGE/usr/share/applications/${APP_ID}.desktop" <<EOF
[Desktop Entry]
Type=Application
Version=1.0
Name=Dodalu
GenericName=Kanban Board
Comment=Kanban board for project folders
Exec=/opt/Dodalu/Dodalu.AppImage %U
Icon=dodalu
Terminal=false
Categories=Development;ProjectManagement;
Keywords=kanban;board;cards;project;
StartupNotify=true
StartupWMClass=Dodalu
X-AppStream-Ignore=false
EOF
chmod 644 "$STAGE/usr/share/applications/${APP_ID}.desktop"

# App Center / GNOME Software read this for title, publisher, icon, license.
cat > "$STAGE/usr/share/metainfo/${APP_ID}.metainfo.xml" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<component type="desktop-application">
  <id>${APP_ID}</id>
  <name>Dodalu</name>
  <summary>Kanban board for project folders</summary>
  <metadata_license>FSFAP</metadata_license>
  <project_license>LicenseRef-Apache-2.0-with-Commons-Clause</project_license>
  <developer id="com.dodalu">
    <name>Ross Wright</name>
  </developer>
  <launchable type="desktop-id">${APP_ID}.desktop</launchable>
  <icon type="stock">dodalu</icon>
  <url type="homepage">https://dodalu.com</url>
  <url type="bugtracker">https://github.com/RossWright/Dodalu/issues</url>
  <description>
    <p>
      Dodalu is a desktop kanban app for managing columns and cards against a
      project folder. Open any repository or folder as a board, keep card
      details in Markdown, and optionally connect agent tools via MCP.
    </p>
    <p>
      After install, application updates are delivered in-app (not through apt).
    </p>
  </description>
  <categories>
    <category>Development</category>
    <category>ProjectManagement</category>
  </categories>
  <provides>
    <binary>Dodalu.AppImage</binary>
    <binary>dodalu-mcp</binary>
  </provides>
  <content_rating type="oars-1.1" />
  <releases>
    <release version="${VERSION}" date="$(date -u +%Y-%m-%d)" />
  </releases>
</component>
EOF
chmod 644 "$STAGE/usr/share/metainfo/${APP_ID}.metainfo.xml"

cat > "$STAGE/usr/share/doc/dodalu/copyright" <<'EOF'
Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/
Upstream-Name: Dodalu
Upstream-Contact: Ross Wright
Source: https://github.com/RossWright/Dodalu
Homepage: https://dodalu.com

Files: *
Copyright: 2026 Pross Co.
License: LicenseRef-Apache-2.0-with-Commons-Clause
 Licensed under the Apache License, Version 2.0 with the Commons Clause.
 The full text is LICENSE.md in the source repository.
EOF

cat > "$STAGE/usr/share/doc/dodalu/README.Debian" <<EOF
Dodalu for Debian/Ubuntu
========================

This package installs Dodalu (Velopack AppImage) to /opt/Dodalu/Dodalu.AppImage
and registers a desktop entry for the application menu / dock.

Chat clients should launch MCP via /usr/bin/dodalu-mcp (or /opt/Dodalu/dodalu-mcp).
That wrapper starts the AppImage with --mcp so the MCP server works whether or not
the Dodalu window is open. Do not register /tmp/.mount_* paths from a running
AppImage.

Application updates are delivered in-app via Velopack (not apt), which replaces
/opt/Dodalu/Dodalu.AppImage in place. The package leaves /opt/Dodalu world-writable
so a normal desktop session can apply updates without pkexec.

Channel: ${CHANNEL}
Version: ${VERSION}
EOF
chmod 644 "$STAGE/usr/share/doc/dodalu/"*

# Installed-Size in KiB (exclude DEBIAN control dir from package payload estimate)
INSTALLED_SIZE="$(du -sk --exclude=DEBIAN "$STAGE" | awk '{print $1}')"

cat > "$STAGE/DEBIAN/control" <<EOF
Package: dodalu
Version: ${VERSION}
Section: devel
Priority: optional
Architecture: amd64
Installed-Size: ${INSTALLED_SIZE}
Maintainer: Ross Wright <RossWright@users.noreply.github.com>
Homepage: https://dodalu.com
Recommends: libfuse2t64 | libfuse2
Description: Dodalu - kanban board for project folders
 Dodalu is a desktop kanban app for managing columns and cards against a
 project folder. Open any repository as a board and keep card details in
 Markdown. Application updates are delivered in-app, not through apt.
EOF

cat > "$STAGE/DEBIAN/postinst" <<'EOF'
#!/bin/sh
set -e
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database -q /usr/share/applications || true
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
  gtk-update-icon-cache -q /usr/share/icons/hicolor 2>/dev/null || true
fi
if command -v update-mime-database >/dev/null 2>&1; then
  update-mime-database /usr/share/mime >/dev/null 2>&1 || true
fi
exit 0
EOF
chmod 755 "$STAGE/DEBIAN/postinst"

cat > "$STAGE/DEBIAN/postrm" <<'EOF'
#!/bin/sh
set -e
# Drop legacy desktop id from earlier pack-deb builds.
rm -f /usr/share/applications/dodalu.desktop
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database -q /usr/share/applications || true
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
  gtk-update-icon-cache -q /usr/share/icons/hicolor 2>/dev/null || true
fi
exit 0
EOF
chmod 755 "$STAGE/DEBIAN/postrm"

# mktemp dirs are 0700; Debian packages need world-traversable paths.
find "$STAGE" -type d -exec chmod 755 {} +
find "$STAGE" -type f -exec chmod a+r {} +
chmod 755 "$STAGE/opt/Dodalu/Dodalu.AppImage"
chmod 755 "$STAGE/opt/Dodalu/dodalu-mcp"
chmod 755 "$STAGE/DEBIAN/postinst" "$STAGE/DEBIAN/postrm"
# Velopack replaces the AppImage in place (unlink + rename). A root-only
# /opt/Dodalu directory forces pkexec on every update; make the install dir
# world-writable so a normal desktop user can apply updates without elevation.
# (Single-user desktop tradeoff — documented in README.Debian.)
chmod 777 "$STAGE/opt/Dodalu"

mkdir -p "$OUT_DIR"
rm -f "$DEB_PATH"
dpkg-deb --root-owner-group --build "$STAGE" "$DEB_PATH"

echo
echo "Debian package: $DEB_PATH"
ls -lh "$DEB_PATH"
echo
echo "Install:"
echo "  sudo apt install ./$DEB_NAME"
echo "  # or: sudo dpkg -i \"$DEB_PATH\""
echo "Then Super → Dodalu → pin to Dash."
echo "Remove a conflicting user launcher if present:"
echo "  rm -f ~/.local/share/applications/dodalu.desktop"
