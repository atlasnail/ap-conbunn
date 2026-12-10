param([string]$GameDir)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

if (-not $GameDir) {
    if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'ConbunnCardboard.exe')) { $GameDir = $PSScriptRoot }
    else { $GameDir = Read-Host 'Paste the game folder path (Steam > Manage > Browse local files)' }
}
$GameDir = (Resolve-Path -LiteralPath $GameDir.Trim('"')).Path
if (-not (Test-Path -LiteralPath (Join-Path $GameDir 'ConbunnCardboard.exe'))) { throw 'ConbunnCardboard.exe was not found in that folder.' }
if (Get-Process -Name ConbunnCardboard -ErrorAction SilentlyContinue) { throw 'Close Conbunn Cardboard before installing.' }

function Expand-SafeZip([string]$ZipPath, [string]$Destination, [bool]$SkipExisting = $false) {
    $root = [IO.Path]::GetFullPath($Destination).TrimEnd('\') + '\'
    $zip = [IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        foreach ($entry in $zip.Entries) {
            $target = [IO.Path]::GetFullPath((Join-Path $root $entry.FullName))
            if (-not $target.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe archive path.' }
            if (-not $entry.Name) { continue }
            if ($SkipExisting -and (Test-Path -LiteralPath $target)) { continue }
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $true)
        }
    } finally { $zip.Dispose() }
}

$loader = Join-Path $GameDir 'BepInEx/core/BepInEx.dll'
if (-not (Test-Path -LiteralPath $loader)) {
    if (Test-Path -LiteralPath (Join-Path $GameDir 'winhttp.dll')) { throw 'An existing winhttp.dll loader was found. Resolve that loader before installing BepInEx.' }
    $archive = Join-Path $PSScriptRoot 'payload/BepInEx_win_x64_5.4.23.5.zip'
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne '82F9878551030F54657792C0740D9D51A09500EEAE1FBA21106B0C441E6732C4') { throw 'BepInEx archive failed verification.' }
    Expand-SafeZip $archive $GameDir $true
    Write-Host 'BepInEx installed. Launch the game once through Steam, then close it.'
    Write-Host 'Run this installer again afterwards to install the mod.'
    exit 0
}
if (-not (Test-Path -LiteralPath (Join-Path $GameDir 'BepInEx/plugins')) -or
    -not (Test-Path -LiteralPath (Join-Path $GameDir 'BepInEx/config'))) {
    Write-Host 'Launch the game once through Steam so BepInEx creates its folders, then close it.'
    Write-Host 'Run this installer again afterwards. No mod files have been installed.'
    exit 0
}
$target = Join-Path $GameDir 'BepInEx/plugins/ConbunnArchipelago'
if (Test-Path -LiteralPath $target) {
    $backup = Join-Path $GameDir ('BepInEx/ConbunnArchipelago-backups/' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($backup)) | Out-Null
    Copy-Item -LiteralPath $target -Destination $backup -Recurse
    Write-Host "Previous plugin backed up to $backup"
}
Expand-SafeZip (Join-Path $PSScriptRoot 'payload/ConbunnArchipelago-Snail-client.zip') $GameDir
$notices = Join-Path $GameDir 'ConbunnArchipelago-licenses'
[IO.Directory]::CreateDirectory($notices) | Out-Null
Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'licenses') -File | Copy-Item -Destination $notices -Force
Write-Host 'Conbunn Archipelago v0.5.1 installed.'
Write-Host 'Install the included APWorld and generate a new seed for bidirectional gates. Existing v0.5.0 seeds retain their original gate rules.'
Write-Host 'Disable any other Conbunnipelago client. F8 connects, F6 travels, F9 shows checks, F7 changes the item display.'
