# Windows version of deploy.sh: keep both in step. Works with the PowerShell included in Windows (5.1) and later.

param(
    [string]$Command = '',
    [string]$Mod = ''
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue' # the progress bar makes downloads very slow in PowerShell 5.1

$BepInExVersion = '5.4.75301'
$BepInExUrl = "https://thunderstore.io/package/download/BepInEx/BepInExPack_PEAK/$BepInExVersion/"

# PEAK_DIR when set, otherwise the Steam library that holds PEAK. Empty when not found.
function Find-Game {
    if ($env:PEAK_DIR) {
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
        $candidate = "$library/steamapps/common/PEAK"
        if (Test-Path -LiteralPath "$candidate/PEAK.exe") {
            return $candidate
        }
    }
    return ''
}

function Stop-WithError([string]$Message) {
    [Console]::Error.WriteLine($Message)
    exit 1
}

$GameDir = Find-Game
$PluginsDir = "$GameDir/BepInEx/plugins"

# A mod is any folder holding a project of the same name (<Mod>/<Mod>.csproj), which builds <Mod>.dll.
$AllMods = @(Get-ChildItem -LiteralPath $PSScriptRoot -Directory |
    Where-Object { Test-Path -LiteralPath "$($_.FullName)/$($_.Name).csproj" } |
    ForEach-Object { $_.Name })

function Show-Usage {
    $game = if ($GameDir) { $GameDir } else { 'not found' }
    Write-Host "Usage: .\deploy.ps1 setup            install BepInEx $BepInExVersion into the local game (needed once)"
    Write-Host "       .\deploy.ps1 dev [mod]        build and copy into the local game (all mods when none is given)"
    Write-Host "       .\deploy.ps1 package [mod]    build in Release and make the Thunderstore zip in <mod>/dist/ (all mods when none is given)"
    Write-Host "       .\deploy.ps1 installer [mod]  make dist/PeakMods-Windows.zip, which players on Windows install with a double-click (all mods when none is given)"
    Write-Host "       .\deploy.ps1 clean [mod]      remove the deployed mod and build outputs (all mods when none is given)"
    Write-Host "Mods: $AllMods"
    Write-Host "Game: $game (override with the PEAK_DIR environment variable)"
}

# The mod given (matched case-insensitively), or all of them.
function Get-SelectedMods {
    if (-not $Mod) {
        return $AllMods
    }
    $selected = @($AllMods | Where-Object { $_ -eq $Mod })
    if ($selected.Count -eq 0) {
        Stop-WithError "Unknown mod: $Mod (expected one of: $AllMods)"
    }
    return $selected
}

function Assert-Game {
    if (-not $GameDir -or -not (Test-Path -LiteralPath "$GameDir/PEAK.exe")) {
        Stop-WithError 'PEAK not found: set the PEAK_DIR environment variable to the game folder.'
    }
}

# Windows locks the DLLs of a running game.
function Assert-GameClosed {
    if (Get-Process -Name 'PEAK' -ErrorAction SilentlyContinue) {
        Stop-WithError 'PEAK is running: quit the game first.'
    }
}

function Invoke-Build([string]$Name, [string]$Configuration) {
    dotnet build "$PSScriptRoot/$Name" -c $Configuration "-p:PeakDir=$GameDir" | Out-Host
    if ($LASTEXITCODE -ne 0) {
        Stop-WithError "Build failed: $Name"
    }
}

function Remove-IfPresent([string]$Path) {
    if (Test-Path -LiteralPath $Path) {
        Remove-Item -LiteralPath $Path -Recurse -Force
        Write-Host "Removed $Path"
    }
}

function New-TempFolder {
    $temp = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString())
    New-Item -ItemType Directory -Path $temp | Out-Null
    return $temp
}

# Extracts the BepInEx pack into $Folder/BepInExPack_PEAK (next to it: the Thunderstore metadata).
function Save-BepInEx([string]$Folder) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $BepInExUrl -OutFile "$Folder/bepinex.zip" -UseBasicParsing
    Expand-Archive -LiteralPath "$Folder/bepinex.zip" -DestinationPath $Folder
}

# ---------------------------------------------------------------- commands

function Invoke-Setup {
    Assert-Game
    if ((Test-Path -LiteralPath "$GameDir/BepInEx/core/BepInEx.dll") -and (Test-Path -LiteralPath "$GameDir/winhttp.dll")) {
        Write-Host '=== BepInEx is already installed ==='
        return
    }
    Assert-GameClosed

    Write-Host "=== Installing BepInEx $BepInExVersion ==="
    $temp = New-TempFolder
    try {
        Save-BepInEx $temp
        Get-ChildItem -LiteralPath "$temp/BepInExPack_PEAK" -Force |
            Copy-Item -Destination $GameDir -Recurse -Force
        New-Item -ItemType Directory -Path $PluginsDir -Force | Out-Null
    }
    finally {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
    Write-Host '=== BepInEx installed ==='
}

function Invoke-Dev {
    $mods = @(Get-SelectedMods)
    Assert-Game
    if (-not (Test-Path -LiteralPath "$GameDir/BepInEx/core/BepInEx.dll")) {
        Stop-WithError "BepInEx is not installed in the game: run '.\deploy.ps1 setup' first."
    }
    Assert-GameClosed

    New-Item -ItemType Directory -Path $PluginsDir -Force | Out-Null
    foreach ($name in $mods) {
        Write-Host "=== Building $name ==="
        Invoke-Build $name 'Debug'
        Copy-Item -LiteralPath "$PSScriptRoot/$name/bin/Debug/netstandard2.1/$name.dll" -Destination $PluginsDir -Force
    }
    Write-Host "=== Dev deployment complete: $mods (start PEAK to load it) ==="
}

# The zip itself is made by the project's PackageMod target.
function Invoke-Package {
    $mods = @(Get-SelectedMods)
    Assert-Game
    foreach ($name in $mods) {
        Write-Host "=== Packaging $name ==="
        Invoke-Build $name 'Release'
        Get-ChildItem -Path "$PSScriptRoot/$name/dist/*.zip" | ForEach-Object { Write-Host $_.FullName }
    }
}

# BepInEx is in the zip, so that players need nothing else.
function Invoke-Installer {
    $mods = @(Get-SelectedMods)
    Assert-Game
    $zip = "$PSScriptRoot/dist/PeakMods-Windows.zip"
    $temp = New-TempFolder
    try {
        $stage = "$temp/PeakMods"
        Copy-Item -LiteralPath "$PSScriptRoot/installer" -Destination $stage -Recurse
        New-Item -ItemType Directory -Path "$stage/files/mods", "$PSScriptRoot/dist" -Force | Out-Null
        foreach ($name in $mods) {
            Write-Host "=== Building $name ==="
            Invoke-Build $name 'Release'
            Copy-Item -LiteralPath "$PSScriptRoot/$name/bin/Release/netstandard2.1/$name.dll" -Destination "$stage/files/mods"
        }

        Write-Host "=== Adding BepInEx $BepInExVersion ==="
        Save-BepInEx $temp
        Move-Item -LiteralPath "$temp/BepInExPack_PEAK" -Destination "$stage/files/BepInEx"
        Compress-Archive -LiteralPath $stage -DestinationPath $zip -Force
    }
    finally {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
    Write-Host "=== Installer complete: $zip ($mods) ==="
}

# BepInEx, the mods' settings (BepInEx/config) and the packages in dist/ are kept.
function Invoke-Clean {
    $mods = @(Get-SelectedMods)
    if ($GameDir) {
        Assert-GameClosed
    }
    foreach ($name in $mods) {
        if ($GameDir) {
            Remove-IfPresent "$PluginsDir/$name.dll"
        }
        Remove-IfPresent "$PSScriptRoot/$name/bin"
        Remove-IfPresent "$PSScriptRoot/$name/obj"
    }
    Write-Host "=== Clean complete: $mods ==="
}

switch ($Command) {
    'setup' { Invoke-Setup }
    'dev' { Invoke-Dev }
    'package' { Invoke-Package }
    'installer' { Invoke-Installer }
    'clean' { Invoke-Clean }
    default { Show-Usage; exit 1 }
}
