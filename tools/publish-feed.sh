#!/usr/bin/env bash
# Retired. Installers and Velopack files publish to GitHub Releases on this
# repo (tools/publish-github-release.sh, tools/ci-publish-channel.sh).
# Do not publish installers anywhere except a GitHub Release.
echo "publish-feed.sh no longer syncs a Pages feed." >&2
echo "Use tools/ci-publish-channel.sh or tools/publish-github-release.sh." >&2
exit 1
