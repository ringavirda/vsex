#!/usr/bin/env bash
# exmod launcher for POSIX shells: finds pwsh, bootstrapping it into .dotnet/tools when the machine
# has none, and forwards every argument to tools/exmod/exmod.ps1 with this repository as the root.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

# pwsh: $PWSH, then PATH, then .dotnet/tools, installed there on first use.
resolve_pwsh() {
  if [[ -n "${PWSH:-}" ]]; then printf '%s' "$PWSH"; return; fi
  if command -v pwsh >/dev/null 2>&1; then command -v pwsh; return; fi
  local tools_dir="$repo_root/.dotnet/tools"
  if [[ -x "$tools_dir/pwsh" ]]; then printf '%s' "$tools_dir/pwsh"; return; fi
  if command -v dotnet >/dev/null 2>&1; then
    echo "exmod: pwsh not found - installing PowerShell into $tools_dir ..." >&2
    dotnet tool install --tool-path "$tools_dir" PowerShell --version '7.6.*' >/dev/null
    printf '%s' "$tools_dir/pwsh"; return
  fi
  cat >&2 <<'MSG'
exmod: neither pwsh nor dotnet is available. Install the .NET SDK (https://dot.net) and run this
again, or install PowerShell 7 and put pwsh on PATH.
MSG
  exit 1
}

pwsh_bin="$(resolve_pwsh)"
exec "$pwsh_bin" -NoProfile -File "$repo_root/tools/exmod/exmod.ps1" -RepoRoot "$repo_root" "$@"
