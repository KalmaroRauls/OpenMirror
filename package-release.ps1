<#
  OpenMirror - build a portable release ZIP.
  Bundles the app (bin\OpenMirror.exe) together with the mirroring engine it needs
  (scrcpy + adb + scrcpy-server) into one unzip-and-run folder, then zips it.

  Layout of the ZIP (the app already looks for engine\ next to the exe):
    OpenMirror.exe
    engine\scrcpy\scrcpy-<arch>-v<ver>\...   (scrcpy.exe, adb.exe, DLLs, scrcpy-server)
    LICENSE.txt
    licenses\scrcpy-LICENSE.txt
    THIRD-PARTY-LICENSES.txt
    README.txt

  Usage:
    .\package-release.ps1                 # build + package v1.0.0
    .\package-release.ps1 -Version 1.2.0  # package a specific version
    .\package-release.ps1 -SkipBuild      # reuse the exe already in bin\
#>
[CmdletBinding()]
param(
    [string] $Version = '1.0.0',
    [switch] $SkipBuild
)
$ErrorActionPreference = 'Stop'

function Write-Step([string] $text) { Write-Host ("==> " + $text) -ForegroundColor Cyan }
function Write-Ok([string] $text)   { Write-Host ("    OK  " + $text) -ForegroundColor Green }
function Write-Bad([string] $text)  { Write-Host ("    !!  " + $text) -ForegroundColor Yellow }

$root = $PSScriptRoot
$bin = Join-Path $root 'bin'
$exe = Join-Path $bin 'OpenMirror.exe'

# Accept either "1.0.0" or "v1.0.0"; we always write the tag without the v.
$Version = $Version.TrimStart('v', 'V')
if ([string]::IsNullOrWhiteSpace($Version)) { throw 'Version is empty.' }

# 1. Make sure we have a fresh exe.
if (-not $SkipBuild) {
    Write-Step 'Building OpenMirror.exe'
    & (Join-Path $root 'build.ps1')
    if ($LASTEXITCODE -ne 0) { throw "build.ps1 failed with exit code $LASTEXITCODE" }
}
if (-not (Test-Path -LiteralPath $exe)) {
    throw "Missing $exe. Run .\build.ps1 first (or drop -SkipBuild)."
}

# 2. Find the engine the app will look for next to the exe.
$scrcpyRoot = Join-Path $bin 'engine\scrcpy'
$scrcpyExe = Get-ChildItem -LiteralPath $scrcpyRoot -Recurse -Filter 'scrcpy.exe' -ErrorAction SilentlyContinue |
             Select-Object -First 1
if (-not $scrcpyExe) {
    throw "Engine not found under $scrcpyRoot. Run .\setup-engine.ps1 first."
}
$engineDir = $scrcpyExe.DirectoryName
$engineName = Split-Path $engineDir -Leaf

foreach ($need in @('adb.exe', 'scrcpy-server')) {
    if (-not (Test-Path -LiteralPath (Join-Path $engineDir $need))) {
        throw "Engine is incomplete: missing $need in $engineDir. Re-run .\setup-engine.ps1 -Force."
    }
}

# 3. Stage the portable folder.
$name = "OpenMirror-v$Version-win64"
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist $name
$zip = Join-Path $dist ($name + '.zip')

Write-Step "Staging $stage"
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

Copy-Item -LiteralPath $exe -Destination (Join-Path $stage 'OpenMirror.exe')

# Engine folder only: this skips the cached scrcpy .zip and the stale engine.json.
$engineDest = Join-Path $stage ("engine\scrcpy\" + $engineName)
New-Item -ItemType Directory -Force -Path $engineDest | Out-Null
Copy-Item -Path (Join-Path $engineDir '*') -Destination $engineDest -Recurse -Force
Write-Ok "engine: $engineName"

# Licenses: OpenMirror's MIT text, scrcpy's Apache-2.0 text, and our summary.
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $stage 'LICENSE.txt')
$licDir = Join-Path $stage 'licenses'
New-Item -ItemType Directory -Force -Path $licDir | Out-Null
$scrcpyLicense = Join-Path $engineDir 'LICENSE.txt'
if (Test-Path -LiteralPath $scrcpyLicense) {
    Copy-Item -LiteralPath $scrcpyLicense -Destination (Join-Path $licDir 'scrcpy-LICENSE.txt')
}
$thirdParty = Join-Path $root 'THIRD-PARTY-LICENSES.txt'
if (Test-Path -LiteralPath $thirdParty) {
    Copy-Item -LiteralPath $thirdParty -Destination (Join-Path $stage 'THIRD-PARTY-LICENSES.txt')
}
Write-Ok 'licenses copied'

# A short quick-start that sits next to the exe.
$readme = @"
OpenMirror v$Version - portable build
=====================================

Mirror and control an Android phone from a Windows PC. The mirroring engine
(scrcpy + adb) is already included in the engine folder, so there is nothing
to download and no setup script to run.

To start
  1. Double-click OpenMirror.exe.
  2. On the phone: turn on USB debugging (Settings > Developer options).
  3. Plug the phone in, accept the "Allow USB debugging" prompt, then press
     Refresh and Connect in the window.

Requirements
  - Windows 10 or 11, 64-bit.
  - .NET Framework 4.x (already part of Windows).
  - An Android phone with USB debugging on.

Tips
  - "Hide phone keyboard" keeps the phone's pop-up keyboard hidden while you
    type from the PC.
  - Use Wireless... to mirror over Wi-Fi, or over Tailscale (Use Tailscale).

Keep this whole folder together. OpenMirror.exe needs the engine folder beside
it. To move it, move the whole folder.

Licenses
  - OpenMirror: MIT (see LICENSE.txt).
  - scrcpy: Apache-2.0 (see licenses\scrcpy-LICENSE.txt).
  - adb / Android platform-tools: Apache-2.0.
  See THIRD-PARTY-LICENSES.txt for details.
"@
Set-Content -LiteralPath (Join-Path $stage 'README.txt') -Value $readme -Encoding UTF8

# 4. Zip it.
Write-Step "Zipping $zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force

$mb = [math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 1)
Write-Ok ("{0} ({1} MB)" -f $zip, $mb)
Write-Host ''
Write-Host ("RELEASE READY -> " + $zip) -ForegroundColor Green
Write-Host 'Upload this file to a GitHub Release (Releases -> Draft a new release -> attach the zip).' -ForegroundColor Cyan
