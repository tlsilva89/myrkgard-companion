#!/usr/bin/env bash
# Mantém dist/app atualizado. Chamado pelo launcher bin/myrkgard-companion SEM capabilities antes de abrir o app.
# Se o código (backend/ ou frontend/) mudou desde o último publish → republica dist/app.
# Silencioso quando não há nada a fazer. Logs em ~/.local/state/myrkgard-companion/update.log
set -euo pipefail

ROOT="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)"
APP="$ROOT/dist/app/MyrkgardCompanion"
LOG="${XDG_STATE_HOME:-$HOME/.local/state}/myrkgard-companion/update.log"
mkdir -p "$(dirname "$LOG")"

say() { echo "[myrkgard-update] $*" | tee -a "$LOG" >&2; }

if [[ ! -x "$APP" ]] || [[ -n "$(find "$ROOT/backend/src" "$ROOT/frontend" "$ROOT/Directory.Build.props" -newer "$APP" -type f \
        \( -name '*.cs' -o -name '*.axaml' -o -name '*.csproj' -o -name '*.props' \) \
        -not -path '*/bin/*' -not -path '*/obj/*' -print -quit 2>/dev/null)" ]]; then
    say "publicando dist/app"
    VER="$(git -C "$ROOT" describe --tags --abbrev=0 2>/dev/null | sed 's/^v//' || true)"
    [[ -z "$VER" ]] && VER="1.0.0"
    NUM_VER="${VER%%-*}"
    dotnet publish "$ROOT/frontend/MyrkgardCompanion.App" -c Release -r linux-x64 --self-contained false \
        -p:Version="$VER" -p:InformationalVersion="$VER" -p:AssemblyVersion="$NUM_VER" -p:FileVersion="$NUM_VER" \
        -o "$ROOT/dist/app" >>"$LOG" 2>&1 || { say "publish FALHOU (ver $LOG)"; exit 1; }
    touch "$APP"
fi
