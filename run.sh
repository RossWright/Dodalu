#!/usr/bin/env bash
# Linux cousin of run.bat — build Debug and launch Dodalu.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"

CONFIG=Debug
EXTRA=()
for arg in "$@"; do
  case "$arg" in
    Release|release) CONFIG=Release ;;
    *) EXTRA+=("$arg") ;;
  esac
done

dotnet build "$ROOT/src/RossWright.Dodalu.App/RossWright.Dodalu.App.csproj" -c "$CONFIG"
APP="$ROOT/src/RossWright.Dodalu.App/bin/$CONFIG/net10.0/Dodalu"
exec "$APP" --leave-mcp "${EXTRA[@]}"
