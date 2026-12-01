#!/usr/bin/env bash
# Adiciona o Myrkgard (port Linux do AionFlex) ao menu de aplicativos, apontando para o launcher bin/aionflex.
# Uso: packaging/install-desktop.sh [--uninstall]
set -euo pipefail

ROOT="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)"
DATA="${XDG_DATA_HOME:-$HOME/.local/share}"
DESKTOP="$DATA/applications/myrkgard.desktop"
ICON_DIR="$DATA/icons/hicolor"
SVG="$ROOT/packaging/icons/myrkgard.svg"

remove_legacy() {
    # Atalho e ícones da marca anterior ("AionFlex (Linux)", ícone original do AionFlex)
    rm -f "$DATA/applications/aionflex-linux.desktop"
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

if [[ ! -x "$ROOT/bin/aionflex" ]]; then
    echo "[install-desktop] rode antes packaging/setup-caps.sh (gera bin/aionflex)" >&2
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
Name=Myrkgard
GenericName=Medidor de DPS
Comment=Medidor de DPS e companion para AION 2 — port Linux do AionFlex
Exec="$ROOT/bin/aionflex"
Icon=myrkgard
Terminal=false
Categories=Game;
Keywords=aion;aion2;dps;meter;aionflex;
StartupWMClass=AionFlexLinux
Actions=demo;

[Desktop Action demo]
Name=Modo demonstração
Exec="$ROOT/bin/aionflex" --demo
DESK

update-desktop-database "$DATA/applications" 2>/dev/null || true
echo "[install-desktop] $DESKTOP"
