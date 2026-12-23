# Builds the release files into publish\:
#   LegionMarshal-<version>-setup.exe            installer (needs Inno Setup 6: winget install JRSoftware.InnoSetup)
#   LegionMarshal-<version>-win-x64.zip          everything included
#   LegionMarshal-<version>-win-x64-dotnet9.zip  smaller, needs the .NET 9 Desktop Runtime
#   SHA256SUMS.txt
# -RequireInstaller fails when Inno Setup is missing; without it the installer is skipped with a warning.
param([switch]$RequireInstaller)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'publish'
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$project = Join-Path $root 'src\LegionMarshal.App\LegionMarshal.App.csproj'

& (Join-Path $PSScriptRoot 'apply-patches.ps1')
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $out | Out-Null

$sums = @()
foreach ($kind in @(@{ Suffix = ''; SelfContained = 'true' }, @{ Suffix = '-dotnet9'; SelfContained = 'false' })) {
    $name = "LegionMarshal-$version-win-x64$($kind.Suffix)"
    $dir = Join-Path $out "$name\LegionMarshal"
    & dotnet publish $project -c Release --self-contained $kind.SelfContained -p:DebugType=none -p:DebugSymbols=false -o $dir -v quiet -nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($name)" }
    Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'NOTICE'), (Join-Path $root 'CHANGELOG.md') $dir
    $zip = Join-Path $out "$name.zip"
    Compress-Archive $dir $zip
    $sums += "$((Get-FileHash $zip -Algorithm SHA256).Hash.ToLower())  $name.zip"
    Write-Host ("{0}: {1:N1} MB" -f "$name.zip", ((Get-Item $zip).Length / 1MB))
}
$iscc = @(
    (Get-Command iscc.exe -ErrorAction SilentlyContinue).Source
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if ($iscc) {
    $source = Join-Path $out "LegionMarshal-$version-win-x64\LegionMarshal"
    & $iscc /Qp "/DAppVersion=$version" "/DSourceDir=$source" "/DOutputDir=$out" (Join-Path $root 'installer\LegionMarshal.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed' }
    $setup = Join-Path $out "LegionMarshal-$version-setup.exe"
    $sums += "$((Get-FileHash $setup -Algorithm SHA256).Hash.ToLower())  LegionMarshal-$version-setup.exe"
    Write-Host ("{0}: {1:N1} MB" -f "LegionMarshal-$version-setup.exe", ((Get-Item $setup).Length / 1MB))
}
elseif ($RequireInstaller) { throw 'Inno Setup 6 was not found.' }
else { Write-Warning 'Inno Setup 6 was not found: no installer was built.' }

$sums | Set-Content (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
