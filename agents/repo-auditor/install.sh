#!/usr/bin/env bash
# Installs the repo-auditor tool and copies its skill to the folder of each supported agent tool.
# No marketplace and no vendor command: it uses `dotnet tool` and copies files.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source_folder=""
home_folder="${HOME:-}"
tool_path=""
dry_run=0
skip_tool=0
extra_folders=()

usage() {
  cat <<'TEXT'
Usage: install.sh [options]

  --source <folder>        Folder with the repo-auditor package. Default: pack it from this repository.
  --tool-path <folder>     Install the tool in this folder instead of globally.
  --skill-folder <folder>  Also copy the skill to this skills folder. Can be repeated.
  --home <folder>          Home folder that ~ means in skill-targets.txt. Default: $HOME.
  --skip-tool              Only copy the skill.
  --dry-run                Show what would be done and change nothing.
  -h, --help               Show this help.
TEXT
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --source) source_folder="${2:?--source needs a value}"; shift 2 ;;
    --tool-path) tool_path="${2:?--tool-path needs a value}"; shift 2 ;;
    --skill-folder) extra_folders+=("${2:?--skill-folder needs a value}"); shift 2 ;;
    --home) home_folder="${2:?--home needs a value}"; shift 2 ;;
    --skip-tool) skip_tool=1; shift ;;
    --dry-run) dry_run=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) echo "Unknown option: $1" >&2; usage >&2; exit 2 ;;
  esac
done

run() {
  if [[ $dry_run -eq 1 ]]; then
    echo "[dry run] $*"
  else
    "$@"
  fi
}

if [[ $skip_tool -eq 0 ]]; then
  if [[ -z "$source_folder" ]]; then
    if [[ $dry_run -eq 1 ]]; then source_folder="<temporary folder>"; else source_folder="$(mktemp -d)"; fi
    run dotnet pack "$here/src/RepoAuditor.Cli" --configuration Release --output "$source_folder"
  fi
  if [[ -n "$tool_path" ]]; then
    location=(--tool-path "$tool_path")
  else
    location=(--global)
  fi
  # `dotnet tool update` keeps the installed files when the version does not change, so remove them first.
  installed="$(dotnet tool list "${location[@]}" 2>/dev/null || true)"
  if grep -q '^repo-auditor ' <<<"$installed"; then
    run dotnet tool uninstall repo-auditor "${location[@]}"
  fi
  run dotnet tool install repo-auditor --add-source "$source_folder" "${location[@]}"
fi

folders=()
while IFS='=' read -r name folder; do
  [[ -z "${name// }" || "$name" == \#* ]] && continue
  folder="${folder/#\~/$home_folder}"
  if [[ -d "$(dirname "$folder")" ]]; then
    folders+=("$folder")
  else
    echo "Skipped $name: $(dirname "$folder") does not exist."
  fi
done < "$here/skill-targets.txt"
if [[ ${#extra_folders[@]} -gt 0 ]]; then folders+=("${extra_folders[@]}"); fi

if [[ ${#folders[@]} -eq 0 ]]; then
  echo "No skills folder found. Use --skill-folder <path> to copy the skill to the folder of your tool."
fi

for folder in ${folders[@]+"${folders[@]}"}; do
  target="$folder/repo-auditor"
  run mkdir -p "$target"
  run cp "$here/skill/SKILL.md" "$target/SKILL.md"
  if [[ $dry_run -eq 0 ]]; then echo "Skill copied to $target"; fi
done
