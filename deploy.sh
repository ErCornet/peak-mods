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
    echo "       $0 dev [mods]       build and copy into the local game (all mods when none is given)"
    echo "       $0 package [mods]   build in Release and make the Thunderstore zip in <mod>/dist/ (all mods when none is given)"
    echo "       $0 installer [mods] make dist/PeakMods-Windows.zip, which players on Windows install with a double-click (all mods when none is given)"
    echo "       $0 clean [mods]     remove the deployed mod and build outputs (all mods when none is given)"
    echo "Mods: ${ALL_MODS[*]}"
    echo "Game: $GAME_DIR (override with PEAK_DIR)"
    exit 1
}

# Fills SELECTED_MODS with the mods given (matched case-insensitively), or all of them.
select_mods() {
    if [[ $# -eq 0 ]]; then
        SELECTED_MODS=("${ALL_MODS[@]}")
        return
    fi

    SELECTED_MODS=()
    local wanted mod found
    for wanted in "$@"; do
        found=""
        for mod in "${ALL_MODS[@]}"; do
            if [[ "${mod,,}" == "${wanted,,}" ]]; then
                SELECTED_MODS+=("$mod")
                found=1
            fi
        done
        if [[ -z "$found" ]]; then
            echo "Unknown mod: $wanted (expected one of: ${ALL_MODS[*]})" >&2
            exit 1
        fi
    done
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

# Extracts the BepInEx pack into $1/BepInExPack_PEAK (next to it: the Thunderstore metadata).
download_bepinex() {
    curl -fSL --retry 2 -o "$1/bepinex.zip" "$BEPINEX_URL"
    unzip -q "$1/bepinex.zip" -d "$1"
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
        download_bepinex "$TMP_DIR"
        cp -r "$TMP_DIR/BepInExPack_PEAK/." "$GAME_DIR/"
        mkdir -p "$PLUGINS_DIR"
    fi

    echo "Set PEAK's launch options in Steam, or Proton will not load BepInEx:"
    echo '    WINEDLLOVERRIDES="winhttp=n,b" %command%'
}

deploy_dev() {
    select_mods "$@"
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
    select_mods "$@"
    require_game
    for mod in "${SELECTED_MODS[@]}"; do
        echo "=== Packaging $mod ==="
        build "$mod" Release
        ls -1 "$ROOT_DIR/$mod"/dist/*.zip
    done
}

# BepInEx is in the zip, so that players need nothing else.
deploy_installer() {
    select_mods "$@"
    require_game
    TMP_DIR="$(mktemp -d)"
    trap 'rm -rf "$TMP_DIR"' EXIT
    local stage="$TMP_DIR/PeakMods" zip="$ROOT_DIR/dist/PeakMods-Windows.zip"

    cp -r "$ROOT_DIR/installer" "$stage"
    mkdir -p "$stage/files/mods" "$ROOT_DIR/dist"
    for mod in "${SELECTED_MODS[@]}"; do
        echo "=== Building $mod ==="
        build "$mod" Release
        cp "$ROOT_DIR/$mod/bin/Release/netstandard2.1/$mod.dll" "$stage/files/mods/"
    done

    echo "=== Adding BepInEx $BEPINEX_VERSION ==="
    download_bepinex "$TMP_DIR"
    mv "$TMP_DIR/BepInExPack_PEAK" "$stage/files/BepInEx"

    rm -f "$zip"
    (cd "$TMP_DIR" && zip -qr "$zip" PeakMods)
    echo "=== Installer complete: $zip (${SELECTED_MODS[*]}) ==="
}

# BepInEx, the mods' settings (BepInEx/config) and the packages in dist/ are kept.
deploy_clean() {
    select_mods "$@"
    for mod in "${SELECTED_MODS[@]}"; do
        rm -fv "$PLUGINS_DIR/$mod.dll"
        rm -rf "$ROOT_DIR/$mod/bin" "$ROOT_DIR/$mod/obj"
    done

    echo "=== Clean complete: ${SELECTED_MODS[*]} ==="
}

case "${1:-}" in
    setup) deploy_setup ;;
    dev) shift; deploy_dev "$@" ;;
    package) shift; deploy_package "$@" ;;
    installer) shift; deploy_installer "$@" ;;
    clean) shift; deploy_clean "$@" ;;
    *) usage ;;
esac
