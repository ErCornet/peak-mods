# Roped Together

Tie yourself to other players with a rope. When one of you falls, the players who hold them share the weight.

**Every player who gets tied needs the mod.** It tells you when someone does not have it.

- **Press X** in front of a player to tie yourself to them, or to untie them.
- **Hold X** for one second to untie yourself from everyone, even when they are far away.

You can be tied to several players at once, to make a chain or a group.

## How it works

- The weight of a hanging player is split equally between those who hold them: two holders carry half each. If one of them falls, the others take over their part.
- **Holding someone while climbing** costs stamina, depending on your part of the weight. Out of stamina, you slide and fall as usual.
- **Holding someone while standing** costs no stamina, but drags you towards them.
- **Hanging from a piton**, you hold others for free.
- **Hanging from the rope**, you take no fall damage and slowly regain stamina. Grab the wall to climb again.
- You cannot go further than the rope allows: wait for the others.
- If nobody holds, everyone falls.
- Dying unties you. A carried player's rope has no effect until they are put down.

## Install

Use a mod manager such as Gale or r2modman (import the zip as a local mod), or install BepInExPack PEAK and copy `RopedTogether.dll` into `BepInEx/plugins`.

On Linux (Proton) without a mod manager, set the game's Steam launch options to:

    WINEDLLOVERRIDES="winhttp=n,b" %command%

## Settings

Run the game once, then edit `BepInEx/config/peak.ropedtogether.cfg` to change the key, rope length, stamina cost, stamina regained or pull on the ground. The length is chosen by the player who ties the rope. The other settings are each player's own, so agree on them.

## Notes

- The rope goes straight through rocks: it does not bend around them.

## Build

    dotnet build -c Release

Pass `-p:PeakDir=/path/to/PEAK` if the game is installed elsewhere. The package is written to `dist/`.
