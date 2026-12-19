# Climber's HUD

A small text HUD for PEAK that shows:

- **Altitude** in meters
- **Campfire**: straight-line distance to the next campfire, with the height difference in brackets
- **Stamina**: current / maximum, plus bonus stamina
- **Status effects**: the exact percentage of each active one
- **Clock**: day number and time of day
- **Fog**: time until the fog rises, and a warning once it does

It is client-side and read-only: it changes no game state and sends nothing over the network, so other players do not need it. While spectating, it shows the player you are watching.

Press **F8** to show or hide it.

## Install

Use a mod manager such as Gale or r2modman (import the zip as a local mod), or install BepInExPack PEAK and copy `ClimbersHud.dll` into `BepInEx/plugins`.

On Linux (Proton) without a mod manager, set the game's Steam launch options to:

    WINEDLLOVERRIDES="winhttp=n,b" %command%

## Settings

Run the game once, then edit `BepInEx/config/peak.climbershud.cfg` to change the key, corner, margin or text size, or to turn individual lines off.

## Notes

- The fog countdown is exact only for the host. Other players see an estimate marked with `~`, because the game does not sync that timer.
- The fog can rise before the countdown ends if everyone has moved on.

## Build

    dotnet build -c Release

Pass `-p:PeakDir=/path/to/PEAK` if the game is installed elsewhere. The package is written to `dist/`.
