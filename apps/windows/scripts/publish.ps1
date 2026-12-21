<#
.SYNOPSIS
  Builds a self-contained release of MxU Slides for Windows (no .NET install
  needed on the target PC) into apps/windows/artifacts/MxU Slides, plus a zip.

  The app is stamped with a version (Help and Settings › About show it, and the
  in-app updater compares it with the newest release): -Version, or by default
  today's date and time, yyyy.MM.dd.HHmm (2026.12.22.1430). Each part is a
  plain number up to 65535, so a later stamp is always a bigger version.

.EXAMPLE
  pwsh apps/windows/scripts/publish.ps1
  pwsh apps/windows/scripts/publish.ps1 -Version 2026.12.22.1
#>
param(
    [string]$Runtime = 'win-x64',
    [string]$Configuration = 'Release',
    [string]$Version = ''
)
$ErrorActionPreference = 'Stop'
if (-not $Version) {
    $now = Get-Date
    $Version = '{0}.{1}.{2}.{3}' -f $now.Year, $now.Month, $now.Day, [int]$now.ToString('HHmm')
}
if ($Version -notmatch '^\d+(\.\d+){1,3}$' -or ($Version.Split('.') | Where-Object { [long]$_ -gt 65535 })) {
    throw "Version must be up to four numbers (each 0-65535) with dots, like 2026.12.22.1 (got '$Version')"
}
# No leading zeros (2026.12.22.0905 would read as 905 anyway, but say it the way the app will).
$Version = ($Version.Split('.') | ForEach-Object { [string][int]$_ }) -join '.'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'artifacts\MxU Slides'
$zip = Join-Path $root "artifacts\MxU-Slides-Windows-$Runtime.zip"

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
New-Item -ItemType Directory -Force $out | Out-Null

dotnet publish (Join-Path $root 'src\MxU.Slides.Windows\MxU.Slides.Windows.csproj') `
    -c $Configuration -r $Runtime --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishReadyToRun=true `
    -p:DebugType=embedded -p:Version=$Version -p:InformationalVersion=$Version -p:IncludeSourceRevisionInInformationalVersion=false -o $out
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

Copy-Item (Join-Path $root '..\..\LICENSE.md') $out
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$out\*" -DestinationPath $zip
Write-Host "Published MxU Slides $Version to $out"
Write-Host "Zip: $zip"
