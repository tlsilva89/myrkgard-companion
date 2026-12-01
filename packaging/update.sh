#!/usr/bin/env bash
# Mantém dist/app atualizado. Chamado pelo launcher bin/aionflex SEM capabilities antes de abrir o app.
#  1. Se há um instalador oficial mais novo em .claude/Reference/ que a extração atual → re-extrai.
#  2. Se o código (src/) ou os assemblies extraídos mudaram desde o último publish → republica dist/app.
# Silencioso quando não há nada a fazer. Logs em ~/.local/state/aionflex-linux/update.log
set -euo pipefail

ROOT="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)"
APP="$ROOT/dist/app/AionFlexLinux"
EXTRACTED="$ROOT/build/extracted"
LOG="${XDG_STATE_HOME:-$HOME/.local/state}/aionflex-linux/update.log"
mkdir -p "$(dirname "$LOG")"

say() { echo "[aionflex-update] $*" | tee -a "$LOG" >&2; }

# 1. instalador mais recente (ordem de versão) vs. o extraído
latest="$(ls -1 "$ROOT"/.claude/Reference/AionFlex-v*-Setup.exe 2>/dev/null | sort -V | tail -n1 || true)"
if [[ -n "$latest" ]]; then
    stamp="$EXTRACTED/.source"
    if [[ ! -f "$EXTRACTED/app/AionFlex.Core.dll" || "$(cat "$stamp" 2>/dev/null)" != "$(basename "$latest")" ]]; then
        say "extraindo $(basename "$latest")"
        rm -rf "$EXTRACTED"
        python3 -I "$ROOT/tools/inno67-extract/inno67_extract.py" "$latest" "$EXTRACTED" >>"$LOG" 2>&1
        basename "$latest" >"$stamp"
    fi
fi

# 2. republica se algo mais novo que o binário publicado
if [[ ! -x "$APP" ]] || [[ -n "$(find "$ROOT/src" "$EXTRACTED/.source" -newer "$APP" -type f \
        \( -name '*.cs' -o -name '*.axaml' -o -name '*.csproj' -o -name '*.props' -o -name '.source' \) \
        -not -path '*/bin/*' -not -path '*/obj/*' -print -quit 2>/dev/null)" ]]; then
    say "publicando dist/app"
    dotnet publish "$ROOT/src/AionFlex.Linux.App" -c Release -r linux-x64 --self-contained false \
        -o "$ROOT/dist/app" >>"$LOG" 2>&1 || { say "publish FALHOU (ver $LOG)"; exit 1; }
    touch "$APP"
fi
