#!/usr/bin/env bash
# Dodalu product versions: 2026.0.0-19.0 (alpha) → 2026.0.0-19 (beta) → 2026.0.0.
# Keep rules in lockstep with ProductReleaseVersion.cs.
set -euo pipefail

usage() {
  cat <<'EOF'
Usage:
  dodalu-version.sh lane VERSION
  dodalu-version.sh canonical VERSION
  dodalu-version.sh next-alpha [--stdin] [VERSION...]
  dodalu-version.sh promote-beta VERSION
  dodalu-version.sh promote-stable VERSION
  dodalu-version.sh msi VERSION
EOF
}

strip_v() {
  local v="$1"
  v="${v#v}"
  v="${v#V}"
  echo "${v%%+*}"
}

# Prints: lane year major minor train attempt
parse() {
  local v
  v="$(strip_v "$1")"
  if [[ "$v" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)-beta\.([0-9]+)$ ]]; then
    echo "beta ${BASH_REMATCH[1]} ${BASH_REMATCH[2]} ${BASH_REMATCH[3]} ${BASH_REMATCH[4]} 0"
  elif [[ "$v" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)-alpha\.([0-9]+)$ ]]; then
    echo "alpha ${BASH_REMATCH[1]} ${BASH_REMATCH[2]} ${BASH_REMATCH[3]} ${BASH_REMATCH[4]} 0"
  elif [[ "$v" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)-([0-9]+)\.([0-9]+)$ ]]; then
    echo "alpha ${BASH_REMATCH[1]} ${BASH_REMATCH[2]} ${BASH_REMATCH[3]} ${BASH_REMATCH[4]} ${BASH_REMATCH[5]}"
  elif [[ "$v" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)-([0-9]+)$ ]]; then
    echo "beta ${BASH_REMATCH[1]} ${BASH_REMATCH[2]} ${BASH_REMATCH[3]} ${BASH_REMATCH[4]} 0"
  elif [[ "$v" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)$ ]]; then
    echo "stable ${BASH_REMATCH[1]} ${BASH_REMATCH[2]} ${BASH_REMATCH[3]} 0 0"
  else
    return 1
  fi
}

canonical() {
  local lane year major minor train attempt
  read -r lane year major minor train attempt < <(parse "$1")
  case "$lane" in
    stable) echo "${year}.${major}.${minor}" ;;
    beta) echo "${year}.${major}.${minor}-${train}" ;;
    alpha) echo "${year}.${major}.${minor}-${train}.${attempt}" ;;
  esac
}

lane_of() {
  local lane
  read -r lane _ < <(parse "$1")
  echo "$lane"
}

promote_beta() {
  local lane year major minor train _
  read -r lane year major minor train _ < <(parse "$1")
  if [[ "$lane" == "stable" ]]; then
    echo "Cannot promote stable '$1' to beta." >&2
    return 1
  fi
  echo "${year}.${major}.${minor}-${train}"
}

promote_stable() {
  local lane year major minor
  read -r lane year major minor _ _ < <(parse "$1")
  echo "${year}.${major}.${minor}"
}

msi_version() {
  local v lane year major minor train attempt
  v="$(strip_v "$1")"
  read -r lane year major minor train attempt < <(parse "$v")
  year=$((year % 100))
  if [[ "$v" =~ -beta\.([0-9]+)$ ]]; then
    echo "${year}.${major}.${BASH_REMATCH[1]}"
    return
  fi
  case "$lane" in
    alpha) echo "${year}.${major}.$((train * 100 + attempt))" ;;
    beta) echo "${year}.${major}.$((train * 100 + 99))" ;;
    stable) echo "${year}.${major}.$((50000 + minor))" ;;
  esac
}

next_alpha() {
  local versions=()
  if [[ "${1:-}" == "--stdin" ]]; then
    shift
    while IFS= read -r line; do
      [[ -n "$line" ]] && versions+=("$line")
    done
  fi
  versions+=("$@")
  if [[ ${#versions[@]} -eq 0 ]]; then
    echo "No versions supplied." >&2
    return 1
  fi

  local year=0 major=0 minor=0 closed=0 open=0
  local -A attempts=()
  local lane y maj min train attempt
  local parsed

  for v in "${versions[@]}"; do
    parsed="$(parse "$v" || true)"
    [[ -z "$parsed" ]] && continue
    read -r lane y maj min train attempt <<<"$parsed"
    if (( y > year || (y == year && maj > major) || (y == year && maj == major && min > minor) )); then
      year=$y
      major=$maj
      minor=$min
    fi
    if [[ "$lane" == "beta" && train -gt closed ]]; then
      closed=$train
    fi
    if [[ "$lane" == "alpha" && "$v" != *-alpha.* && "$v" != *-alpha ]]; then
      if (( train > open )); then
        open=$train
      fi
      local key="$train"
      local prev="${attempts[$key]:--1}"
      if (( attempt > prev )); then
        attempts[$key]=$attempt
      fi
    fi
  done

  if (( year == 0 )); then
    echo "No product versions to continue from." >&2
    return 1
  fi

  if (( open > closed )); then
    local next=$(( ${attempts[$open]} + 1 ))
    if (( next > 99 )); then
      echo "Alpha attempts for train $open exceeded 99." >&2
      return 1
    fi
    echo "${year}.${major}.${minor}-${open}.${next}"
    return
  fi

  echo "${year}.${major}.${minor}-$((closed + 1)).0"
}

cmd="${1:-}"
shift || true
case "$cmd" in
  lane) lane_of "$1" ;;
  canonical) canonical "$1" ;;
  next-alpha) next_alpha "$@" ;;
  promote-beta) promote_beta "$1" ;;
  promote-stable) promote_stable "$1" ;;
  msi) msi_version "$1" ;;
  -h|--help|"") usage ;;
  *)
    echo "Unknown command: $cmd" >&2
    usage >&2
    exit 1
    ;;
esac
