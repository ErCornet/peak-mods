# Installs BepInEx and the mods found next to this script into PEAK. Started by "Install PEAK mods.bat".
# For players: needs neither git nor the .NET SDK. Works with the PowerShell included in Windows (5.1).
# Keep this file in plain ASCII: PowerShell 5.1 misreads anything else.

$ErrorActionPreference = 'Stop'

function Test-Game([string]$Path) {
    return [bool]$Path -and (Test-Path -LiteralPath "$Path/PEAK.exe")
}

# Same search as deploy.ps1, then asks for the folder. Empty when not found.
function Find-Game {
    if (Test-Game $env:PEAK_DIR) {
        return $env:PEAK_DIR.TrimEnd('\', '/')
    }

    $steam = (Get-ItemProperty -Path 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if (-not $steam) {
        $steam = 'C:\Program Files (x86)\Steam'
    }

    $libraries = @($steam)
    $vdf = "$steam/steamapps/libraryfolders.vdf"
    if (Test-Path -LiteralPath $vdf) {
        $libraries += Get-Content -LiteralPath $vdf -Encoding UTF8 |
            Where-Object { $_ -match '"path"\s+"(.+)"' } |
            ForEach-Object { $Matches[1].Replace('\\', '\') }
    }

    foreach ($library in $libraries) {
        if (Test-Game "$library/steamapps/common/PEAK") {
            return "$library/steamapps/common/PEAK"
        }
    }

    Write-Host 'PEAK was not found automatically: choose its folder in the window that opens.'
    Write-Host '(In Steam: right-click PEAK > Manage > Browse local files)'
    Add-Type -AssemblyName System.Windows.Forms
    $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
    $dialog.Description = 'Choose the PEAK folder (the one that contains PEAK.exe)'
    if ($dialog.ShowDialog() -eq 'OK' -and (Test-Game $dialog.SelectedPath)) {
        return $dialog.SelectedPath
    }
    return ''
}

try {
    Write-Host '=== PEAK mods ==='
    # The installer folder of the repository has no mods: they are added when PeakMods-Windows.zip is built.
    if (-not (Test-Path -LiteralPath "$PSScriptRoot/BepInEx") -or -not (Test-Path -Path "$PSScriptRoot/mods/*.dll")) {
        throw ('This folder holds only the source of the installer, without the mods. ' +
            'Download PeakMods-Windows.zip (in the dist folder of the repository), extract it, ' +
            'then run "Install PEAK mods.bat" from the extracted folder.')
    }

    $game = Find-Game
    if (-not $game) {
        throw 'PEAK.exe was not found. Install PEAK with Steam, then run this again.'
    }
    Write-Host "Game: $game"

    # Windows locks the files of a running game.
    while (Get-Process -Name 'PEAK' -ErrorAction SilentlyContinue) {
        Read-Host 'PEAK is running: quit the game, then press Enter' | Out-Null
    }

    if ((Test-Path -LiteralPath "$game/BepInEx/core/BepInEx.dll") -and (Test-Path -LiteralPath "$game/winhttp.dll")) {
        Write-Host 'BepInEx (the mod loader) is already installed.'
    }
    else {
        Write-Host 'Installing BepInEx (the mod loader)...'
        Get-ChildItem -LiteralPath "$PSScriptRoot/BepInEx" -Force | Copy-Item -Destination $game -Recurse -Force
    }

    $plugins = "$game/BepInEx/plugins"
    New-Item -ItemType Directory -Path $plugins -Force | Out-Null
    foreach ($dll in Get-ChildItem -Path "$PSScriptRoot/mods/*.dll") {
        Write-Host "Installing $($dll.BaseName)..."
        Copy-Item -LiteralPath $dll.FullName -Destination $plugins -Force
    }

    Write-Host ''
    Write-Host 'Done! Start PEAK from Steam as usual.' -ForegroundColor Green
}
catch {
    Write-Host ''
    Write-Host "Installation failed: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
