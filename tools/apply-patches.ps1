# Applies patches\*.patch to the LLT submodule. Safe to run again: patches already in place are skipped.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$lib = Join-Path $root 'external\LenovoLegionToolkit'
if (-not (Test-Path (Join-Path $lib 'LenovoLegionToolkit.Lib'))) { throw 'The submodule is missing. Run: git submodule update --init' }

# git writes its refusals to stderr; in Windows PowerShell that must not stop the script.
function Test-Patch([string[]]$options) {
    $ErrorActionPreference = 'Continue'
    & git -C $lib apply --check --ignore-whitespace @options 2>$null
    return $LASTEXITCODE -eq 0
}

foreach ($patch in Get-ChildItem (Join-Path $root 'patches\*.patch') | Sort-Object Name) {
    if (Test-Patch @('--reverse', $patch.FullName)) { Write-Host "Already applied: $($patch.Name)"; continue }
    if (-not (Test-Patch @($patch.FullName))) { throw "$($patch.Name) doesn't fit this version of the library." }
    & git -C $lib apply --ignore-whitespace $patch.FullName
    if ($LASTEXITCODE -ne 0) { throw "git apply failed for $($patch.Name)" }
    Write-Host "Applied: $($patch.Name)"
}
