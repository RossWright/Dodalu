#!/usr/bin/env bash
# Linux cousin of publish-dodalu.ps1 — self-contained publish of app + MCP.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"

RUNTIME="${RUNTIME:-linux-x64}"
CONFIGURATION="${CONFIGURATION:-Release}"
VERSION="${VERSION:-}"

APP_PROJECT="$ROOT/src/RossWright.Dodalu.App/RossWright.Dodalu.App.csproj"
MCP_PROJECT="$ROOT/src/RossWright.Dodalu.Mcp/RossWright.Dodalu.Mcp.csproj"
OUTPUT_PATH="$ROOT/src/RossWright.Dodalu.App/bin/$CONFIGURATION/net10.0/$RUNTIME/publish"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --runtime|-r) RUNTIME="$2"; shift 2 ;;
    --configuration|-c) CONFIGURATION="$2"; shift 2 ;;
    --version|-v) VERSION="$2"; shift 2 ;;
    *)
      echo "Unknown argument: $1" >&2
      exit 1
      ;;
  esac
done

OUTPUT_PATH="$ROOT/src/RossWright.Dodalu.App/bin/$CONFIGURATION/net10.0/$RUNTIME/publish"

rm -rf "$OUTPUT_PATH"
mkdir -p "$OUTPUT_PATH"

VERSION_ARGS=()
if [[ -n "$VERSION" ]]; then
  VERSION_ARGS+=(-p:Version="$VERSION" -p:InformationalVersion="$VERSION")
fi

# MCP first so RID output exists if the app Build target copies beside itself.
dotnet publish "$MCP_PROJECT" \
  -c "$CONFIGURATION" \
  -r "$RUNTIME" \
  --self-contained true \
  -p:PublishSingleFile=false \
  "${VERSION_ARGS[@]}" \
  -o "$OUTPUT_PATH"

dotnet publish "$APP_PROJECT" \
  -c "$CONFIGURATION" \
  -r "$RUNTIME" \
  --self-contained true \
  -p:PublishSingleFile=false \
  "${VERSION_ARGS[@]}" \
  -o "$OUTPUT_PATH"

echo "Published Dodalu desktop app and MCP server to $OUTPUT_PATH"
if [[ "$RUNTIME" == win-* ]]; then
  echo "Run: $OUTPUT_PATH/Dodalu.exe"
  echo "MCP: $OUTPUT_PATH/RossWright.Dodalu.Mcp.exe"
else
  echo "Run: $OUTPUT_PATH/Dodalu"
  echo "MCP: $OUTPUT_PATH/RossWright.Dodalu.Mcp"
fi
