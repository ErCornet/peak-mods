# Player Push

Press **F** to push the player in front of you. They are knocked over and thrown in the direction you are looking.

Only the player who pushes needs the mod: it uses the game's own network messages, so it also works on players who do not have it. For everyone to be able to push, everyone must install it.

- A push that hits uses a little stamina, and there is a short delay between two pushes.
- You cannot push while climbing, carried, knocked over or passed out, nor through walls.
- Climbing players can be pushed too, and lose their grip.
- Falls caused by a push hurt as usual. Play it with people who are fine with that!

## Install

Use a mod manager such as Gale or r2modman (import the zip as a local mod), or install BepInExPack PEAK and copy `PlayerPush.dll` into `BepInEx/plugins`.

On Linux (Proton) without a mod manager, set the game's Steam launch options to:

    WINEDLLOVERRIDES="winhttp=n,b" %command%

## Settings

Run the game once, then edit `BepInEx/config/peak.playerpush.cfg` to change the key, strength, time on the ground, range, delay or stamina cost. Each player's settings apply to the pushes they give.

## Notes

- Your arms reach out when you push only if your hands are empty.

## Build

    dotnet build -c Release

Pass `-p:PeakDir=/path/to/PEAK` if the game is installed elsewhere. The package is written to `dist/`.
