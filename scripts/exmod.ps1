# exmod launcher (PowerShell 7, any platform): forwards every argument to tools/exmod/exmod.ps1 with
# this repository as the root. exmod.sh is the same launcher for POSIX shells.
[CmdletBinding(PositionalBinding = $false)]
param(
  [Parameter(ValueFromRemainingArguments = $true)]
  [string[]]$Arguments
)
$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).ProviderPath

& (Join-Path $repoRoot 'tools/exmod/exmod.ps1') -RepoRoot $repoRoot @Arguments
exit $LASTEXITCODE
