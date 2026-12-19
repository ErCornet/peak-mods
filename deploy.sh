#!/usr/bin/env bash

set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
GAME_DIR="${PEAK_DIR:-$HOME/snap/steam/common/.local/share/Steam/steamapps/common/PEAK}"
PLUGINS_DIR="$GAME_DIR/BepInEx/plugins"

BEPINEX_VERSION=5.4.75301
BEPINEX_URL="https://thunderstore.io/package/download/BepInEx/BepInExPack_PEAK/$BEPINEX_VERSION/"

# A mod is any folder holding a project of the same name (<Mod>/<Mod>.csproj), which builds <Mod>.dll.
ALL_MODS=()
for project in "$ROOT_DIR"/*/*.csproj; do
    name="$(basename "$project" .csproj)"
    if [[ "$name" == "$(basename "$(dirname "$project")")" ]]; then
        ALL_MODS+=("$name")
    fi
done

usage() {
    echo "Usage: $0 setup            install BepInEx $BEPINEX_VERSION into the local game (needed once)"
    echo "       $0 dev [mod]        build and copy into the local game (all mods when none is given)"
    echo "       $0 package [mod]    build in Release and make the Thunderstore zip in <mod>/dist/ (all mods when none is given)"
    echo "       $0 clean [mod]      remove the deployed mod and build outputs (all mods when none is given)"
    echo "Mods: ${ALL_MODS[*]}"
    echo "Game: $GAME_DIR (override with PEAK_DIR)"
    exit 1
}

# Fills SELECTED_MODS with the mod given (matched case-insensitively), or all of them.
select_mods() {
    if [[ -z "${1:-}" ]]; then
        SELECTED_MODS=("${ALL_MODS[@]}")
        return
    fi

    local mod
    for mod in "${ALL_MODS[@]}"; do
        if [[ "${mod,,}" == "${1,,}" ]]; then
            SELECTED_MODS=("$mod")
            return
        fi
    done

    echo "Unknown mod: $1 (expected one of: ${ALL_MODS[*]})" >&2
    exit 1
}

require_game() {
    if [[ ! -f "$GAME_DIR/PEAK.exe" ]]; then
        echo "PEAK not found in $GAME_DIR (set PEAK_DIR to the game folder)." >&2
        exit 1
    fi
}

build() {
    dotnet build "$ROOT_DIR/$1" -c "$2" -p:PeakDir="$GAME_DIR"
}

# ---------------------------------------------------------------- commands

deploy_setup() {
    require_game
    if [[ -f "$GAME_DIR/BepInEx/core/BepInEx.dll" && -f "$GAME_DIR/winhttp.dll" ]]; then
        echo "=== BepInEx is already installed ==="
    else
        echo "=== Installing BepInEx $BEPINEX_VERSION ==="
        TMP_DIR="$(mktemp -d)"
        trap 'rm -rf "$TMP_DIR"' EXIT
        curl -fSL --retry 2 -o "$TMP_DIR/bepinex.zip" "$BEPINEX_URL"
        unzip -q "$TMP_DIR/bepinex.zip" -d "$TMP_DIR/pack"
        # The game files are in a subfolder of the zip, next to the Thunderstore metadata.
        cp -r "$TMP_DIR/pack/BepInExPack_PEAK/." "$GAME_DIR/"
        mkdir -p "$PLUGINS_DIR"
    fi

    echo "Set PEAK's launch options in Steam, or Proton will not load BepInEx:"
    echo '    WINEDLLOVERRIDES="winhttp=n,b" %command%'
}

deploy_dev() {
    select_mods "${1:-}"
    require_game
    if [[ ! -f "$GAME_DIR/BepInEx/core/BepInEx.dll" ]]; then
        echo "BepInEx is not installed in the game: run '$0 setup' first." >&2
        exit 1
    fi

    mkdir -p "$PLUGINS_DIR"
    for mod in "${SELECTED_MODS[@]}"; do
        echo "=== Building $mod ==="
        build "$mod" Debug
        cp -v "$ROOT_DIR/$mod/bin/Debug/netstandard2.1/$mod.dll" "$PLUGINS_DIR/"
    done

    echo "=== Dev deployment complete: ${SELECTED_MODS[*]} (restart PEAK to load it) ==="
}

# The zip itself is made by the project's PackageMod target.
deploy_package() {
    select_mods "${1:-}"
    require_game
    for mod in "${SELECTED_MODS[@]}"; do
        echo "=== Packaging $mod ==="
        build "$mod" Release
        ls -1 "$ROOT_DIR/$mod"/dist/*.zip
    done
}

# BepInEx, the mods' settings (BepInEx/config) and the packages in dist/ are kept.
deploy_clean() {
    select_mods "${1:-}"
    for mod in "${SELECTED_MODS[@]}"; do
        rm -fv "$PLUGINS_DIR/$mod.dll"
        rm -rf "$ROOT_DIR/$mod/bin" "$ROOT_DIR/$mod/obj"
    done

    echo "=== Clean complete: ${SELECTED_MODS[*]} ==="
}

case "${1:-}" in
    setup) deploy_setup ;;
    dev) deploy_dev "${2:-}" ;;
    package) deploy_package "${2:-}" ;;
    clean) deploy_clean "${2:-}" ;;
    *) usage ;;
esac
