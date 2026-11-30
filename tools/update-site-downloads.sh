#!/usr/bin/env bash
# Enable the homepage MSI button once a .msi is in Dodalu-Releases/feed/.
# Also teaches site.js to rewrite that button from feed/index.html.
set -euo pipefail

if [[ $# -lt 1 ]]; then
  echo "Usage: $0 <Dodalu-Releases-repo>" >&2
  exit 1
fi

RELEASES_REPO="$(cd "$1" && pwd)"
FEED_DIR="$RELEASES_REPO/feed"
INDEX="$RELEASES_REPO/index.html"
SITE_JS="$RELEASES_REPO/site.js"

if [[ ! -f "$INDEX" ]]; then
  echo "No homepage at $INDEX — skip site download update." >&2
  exit 0
fi

MSI=""
# Homepage stays on public beta. Prefer the channel alias, then legacy *-beta-* names.
if [[ -f "$FEED_DIR/Dodalu-win-beta.msi" ]]; then
  MSI="Dodalu-win-beta.msi"
elif compgen -G "$FEED_DIR/"*'beta'*'win-x64.msi' >/dev/null 2>&1; then
  MSI="$(basename "$(ls -1 "$FEED_DIR/"*beta*win-x64.msi | sort | tail -1)")"
fi

if [[ -z "$MSI" ]]; then
  echo "No MSI in $FEED_DIR — leave homepage MSI button disabled."
  exit 0
fi

python3 - "$INDEX" "$SITE_JS" "$MSI" <<'PY'
from pathlib import Path
import re
import sys

index_path, site_js_path, msi = sys.argv[1], sys.argv[2], sys.argv[3]
index = Path(index_path).read_text(encoding="utf-8")
href = f"feed/{msi}"

disabled = (
    '<a class="download-disabled-link" id="download-win-msi-beta">'
    "Download .msi <span>↓</span></a>"
)
enabled = (
    f'<a class="download-link" id="download-win-msi-beta" href="{href}">'
    "Download .msi <span>↓</span></a>"
)
if disabled in index:
    index = index.replace(disabled, enabled)
else:
    index = re.sub(
        r'<a class="download-link" id="download-win-msi-beta"[^>]*>',
        f'<a class="download-link" id="download-win-msi-beta" href="{href}">',
        index,
        count=1,
    )

index = index.replace(
    "The exe installs for current user and has auto-update. An msi is coming soon.",
    "The exe installs for the current user and can auto-update. The MSI is Everyone or Just me; it can check for a newer MSI but will not run it.",
)
index = index.replace(
    "The exe installs for the current user and can auto-update. The MSI is per-machine for IT (Program Files, no in-app update).",
    "The exe installs for the current user and can auto-update. The MSI is Everyone or Just me; it can check for a newer MSI but will not run it.",
)
Path(index_path).write_text(index, encoding="utf-8")

js_path = Path(site_js_path)
if js_path.is_file():
    js = js_path.read_text(encoding="utf-8")
    if "download-win-msi-beta" not in js:
        js = js.replace(
            '{ id: "download-win-exe-beta", pattern: /href="([^"]*Setup\\.exe)"/i },',
            '{ id: "download-win-exe-beta", pattern: /href="([^"]*Setup\\.exe)"/i },\n'
            '    { id: "download-win-msi-beta", pattern: /href="([^"]*\\.msi)"/i },',
        )
        js_path.write_text(js, encoding="utf-8")

print(f"Homepage MSI download: {href}")
PY
