<#
.SYNOPSIS
  Makes a Windows release for the in-app updater (for the lead, on the laptop
  that builds releases). It refuses unless this checkout is clean, on main and
  the same as origin/main; then it runs the unit tests, publishes the app with
  a version, and writes update.json beside the zip: the version, the zip's
  size and SHA-256 fingerprint (the app checks both before it installs
  anything), and the notes the church sees under "What's new".

  By default it is a dry run: it prints the exact `gh release create` command
  and stops. Add -Publish to run that command too (GitHub CLI, signed in).
  The release is tagged win-v<version> on alosiefak/mxu-slides; every
  installed copy sees it at its next check (within 6 hours, or Help ›
  Check for Updates…).

.PARAMETER Notes
  What's new, in plain words, a few lines (or -NotesFile with a text file).

.EXAMPLE
  pwsh apps/windows/scripts/release.ps1 -Version 2026.12.22.1 -Notes "Updates now come from inside the app."
  pwsh apps/windows/scripts/release.ps1 -NotesFile notes.txt -Publish
#>
param(
    [string]$Version = '',
    [string]$Notes = '',
    [string]$NotesFile = '',
    [switch]$Publish
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repo = 'alosiefak/mxu-slides'
$zipName = 'MxU-Slides-Windows-win-x64.zip'

# 1. The checkout must be exactly what's on GitHub's main.
$top = (git -C $root rev-parse --show-toplevel).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Not in a git checkout.' }
if (git -C $top status --porcelain) { throw "The checkout at $top has changes that aren't committed. Commit or put them away first." }
$branch = (git -C $top rev-parse --abbrev-ref HEAD).Trim()
if ($branch -ne 'main') { throw "The checkout is on '$branch', not main." }
git -C $top fetch origin main --quiet
if ($LASTEXITCODE -ne 0) { throw "Couldn't fetch origin to compare with it." }
$head = (git -C $top rev-parse HEAD).Trim()
$remote = (git -C $top rev-parse origin/main).Trim()
if ($head -ne $remote) { throw "main here ($($head.Substring(0, 8))) isn't origin/main ($($remote.Substring(0, 8))). Push or pull first." }

if ($NotesFile) { $Notes = Get-Content -Raw $NotesFile }
$Notes = $Notes.Trim()
if (-not $Notes) { throw 'Say what''s new: -Notes "…" or -NotesFile notes.txt (the church reads it before updating).' }

# 2. The unit tests (they wait their turn for the PC's test lock).
pwsh (Join-Path $PSScriptRoot 'unit-tests.ps1')
if ($LASTEXITCODE -ne 0) { throw 'The unit tests failed: no release.' }

# 3. Publish with the version.
$publishArgs = @{}
if ($Version) { $publishArgs.Version = $Version }
& (Join-Path $PSScriptRoot 'publish.ps1') @publishArgs
$exe = Join-Path $root 'artifacts\MxU Slides\MxUSlides.exe'
$Version = (Get-Item $exe).VersionInfo.ProductVersion
if (-not $Version) { throw "Couldn't read the version from $exe" }

# 4. update.json beside the zip.
$artifacts = Join-Path $root 'artifacts'
$zip = Join-Path $artifacts $zipName
$hash = (Get-FileHash -Algorithm SHA256 $zip).Hash.ToLowerInvariant()
$size = (Get-Item $zip).Length
$manifest = [ordered]@{ version = $Version; zip = $zipName; size = $size; sha256 = $hash; notes = $Notes; minWindows = '10.0.19041' }
$json = Join-Path $artifacts 'update.json'
[IO.File]::WriteAllText($json, ($manifest | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
$notesPath = Join-Path $artifacts 'release-notes.txt'
[IO.File]::WriteAllText($notesPath, $Notes, [Text.UTF8Encoding]::new($false))
Write-Host "update.json: $json"
Write-Host ("  version {0}, {1:N0} bytes, sha256 {2}" -f $Version, $size, $hash)

# 5. The GitHub release: printed, and only run with -Publish.
$tag = "win-v$Version"
$ghArgs = @('release', 'create', $tag, $zip, $json, '--repo', $repo, '--target', $head, '--title', "MxU Slides for Windows $Version", '--notes-file', $notesPath)
Write-Host ''
Write-Host 'The release command:'
Write-Host ('  gh ' + (($ghArgs | ForEach-Object { if ($_ -match '\s') { "`"$_`"" } else { $_ } }) -join ' '))
if (-not $Publish) {
    Write-Host ''
    Write-Host 'Dry run: nothing was published. Run again with -Publish to create the release.'
    return
}
gh @ghArgs
if ($LASTEXITCODE -ne 0) { throw 'gh release create failed.' }
Write-Host "Released $tag. Installed copies will offer it at their next check."
