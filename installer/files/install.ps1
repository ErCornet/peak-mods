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

# True when $Folder holds BepInEx and at least one mod, as in the extracted zip.
function Test-Source([string]$Folder) {
    return (Test-Path -LiteralPath "$Folder/BepInEx") -and (Test-Path -Path "$Folder/mods/*.dll")
}

try {
    Write-Host '=== PEAK mods ==='
    $source = $PSScriptRoot
    $temp = ''
    # The installer folder of the repository has no mods: they are in the zip built next to it, in dist.
    if (-not (Test-Source $source)) {
        $zip = "$PSScriptRoot/../../dist/PeakMods-Windows.zip"
        if (-not (Test-Path -LiteralPath $zip)) {
            throw ('This folder holds only the source of the installer, without the mods. ' +
                'Download PeakMods-Windows.zip, extract it, then run "Install PEAK mods.bat" from the extracted folder.')
        }
        Write-Host 'Unpacking PeakMods-Windows.zip from the repository...'
        $temp = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString())
        Expand-Archive -LiteralPath $zip -DestinationPath $temp
        $source = "$temp/PeakMods/files"
        if (-not (Test-Source $source)) {
            throw "PeakMods-Windows.zip holds no mods: $zip"
        }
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
        Get-ChildItem -LiteralPath "$source/BepInEx" -Force | Copy-Item -Destination $game -Recurse -Force
    }

    $plugins = "$game/BepInEx/plugins"
    New-Item -ItemType Directory -Path $plugins -Force | Out-Null
    foreach ($dll in Get-ChildItem -Path "$source/mods/*.dll") {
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
finally {
    if ($temp) {
        Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
    }
}
