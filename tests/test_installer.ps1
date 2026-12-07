$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$root = Join-Path $repo '.test-work/installer'
if (Test-Path -LiteralPath $root) { throw 'Installer fixture already exists; choose a fresh test workspace.' }
$setup = Join-Path $root 'setup'
$game = Join-Path $root 'game'
New-Item -ItemType Directory -Force -Path $setup,$game | Out-Null
[IO.File]::WriteAllText((Join-Path $game 'ConbunnCardboard.exe'), 'not executable: test fixture only')
Expand-Archive -LiteralPath (Join-Path $repo 'ConbunnArchipelago-Snail-setup.zip') -DestinationPath $setup
function Run-Installer {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $setup 'Install.ps1') -GameDir $game
    if ($LASTEXITCODE -ne 0) { throw "Installer failed with exit $LASTEXITCODE" }
}
Run-Installer
if (-not (Test-Path -LiteralPath (Join-Path $game 'BepInEx/core/BepInEx.dll'))) { throw 'Loader was not installed.' }
if (Test-Path -LiteralPath (Join-Path $game 'BepInEx/plugins/ConbunnArchipelago')) { throw 'Mod installed before BepInEx first launch.' }
Write-Output 'PASS first pass installs verified BepInEx only'
Run-Installer
if (Test-Path -LiteralPath (Join-Path $game 'BepInEx/plugins/ConbunnArchipelago')) { throw 'Mod installed without generated folders.' }
Write-Output 'PASS repeated first pass still waits for the game launch'
# Simulate the folders BepInEx creates on its first launch. The fixture EXE is never run.
New-Item -ItemType Directory -Force -Path (Join-Path $game 'BepInEx/config'),(Join-Path $game 'BepInEx/plugins') | Out-Null
Run-Installer
$plugin = Join-Path $game 'BepInEx/plugins/ConbunnArchipelago/ConbunnArchipelago.dll'
if (-not (Test-Path -LiteralPath $plugin)) { throw 'Mod missing after initialization.' }
if ((Get-FileHash -LiteralPath $plugin).Hash -ne (Get-FileHash -LiteralPath (Join-Path $repo 'client/bin/Release/net472/ConbunnArchipelago.dll')).Hash) { throw 'Installed DLL differs from release build.' }
Write-Output 'PASS second stage installs the correct client after first-run folders exist'
Run-Installer
if (-not (Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx/ConbunnArchipelago-backups') -Directory)) { throw 'Upgrade backup missing.' }
if (-not (Test-Path -LiteralPath (Join-Path $game 'ConbunnArchipelago-licenses/UnityDoorstop-4.5.0-source.zip'))) { throw 'Corresponding Doorstop source missing.' }
Write-Output 'PASS upgrade backs up prior plugin and preserves third-party notices/source'
