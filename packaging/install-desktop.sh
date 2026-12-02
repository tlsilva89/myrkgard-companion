#!/usr/bin/env bash
# Adiciona o Myrkgard Companion ao menu de aplicativos, apontando para o launcher bin/myrkgard-companion.
# Uso: packaging/install-desktop.sh [--uninstall]
set -euo pipefail

ROOT="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)"
DATA="${XDG_DATA_HOME:-$HOME/.local/share}"
DESKTOP="$DATA/applications/myrkgard-companion.desktop"
ICON_DIR="$DATA/icons/hicolor"
SVG="$ROOT/packaging/icons/myrkgard.svg"

remove_legacy() {
    # Atalhos e ícones dos nomes anteriores ("AionFlex (Linux)", "myrkgard.desktop")
    rm -f "$DATA/applications/aionflex-linux.desktop" "$DATA/applications/myrkgard.desktop"
    find "$ICON_DIR" -name 'aionflex-linux.png' -delete 2>/dev/null || true
}

if [[ "${1:-}" == "--uninstall" ]]; then
    remove_legacy
    rm -f "$DESKTOP"
    find "$ICON_DIR" -name 'myrkgard.png' -delete 2>/dev/null || true
    rm -f "$ICON_DIR/scalable/apps/myrkgard.svg"
    update-desktop-database "$DATA/applications" 2>/dev/null || true
    gtk-update-icon-cache -q "$ICON_DIR" 2>/dev/null || true
    echo "[install-desktop] removido"
    exit 0
fi

if [[ ! -x "$ROOT/bin/myrkgard-companion" ]]; then
    echo "[install-desktop] rode antes packaging/setup-caps.sh (gera bin/myrkgard-companion)" >&2
    exit 1
fi

remove_legacy

# Ícone próprio (arte do port, versionado): SVG escalável + PNGs para quem não lê SVG.
mkdir -p "$ICON_DIR/scalable/apps"
cp "$SVG" "$ICON_DIR/scalable/apps/myrkgard.svg"
if command -v magick >/dev/null; then
    for size in 16 24 32 48 64 128 256 512; do
        mkdir -p "$ICON_DIR/${size}x${size}/apps"
        magick -background none "RSVG:$SVG" -resize "${size}x${size}" "$ICON_DIR/${size}x${size}/apps/myrkgard.png"
    done
fi
gtk-update-icon-cache -q "$ICON_DIR" 2>/dev/null || true

mkdir -p "$(dirname "$DESKTOP")"
cat >"$DESKTOP" <<DESK
[Desktop Entry]
Type=Application
Name=Myrkgard Companion
GenericName=Medidor de DPS
Comment=Medidor de DPS e companion para AION 2
Exec="$ROOT/bin/myrkgard-companion"
Icon=myrkgard
Terminal=false
Categories=Game;
Keywords=aion;aion2;dps;meter;myrkgard;companion;aionflex;
StartupWMClass=MyrkgardCompanion
Actions=demo;

[Desktop Action demo]
Name=Modo demonstração
Exec="$ROOT/bin/myrkgard-companion" --demo
DESK

update-desktop-database "$DATA/applications" 2>/dev/null || true
echo "[install-desktop] $DESKTOP"
