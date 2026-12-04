#!/usr/bin/env bash
# Wrapper das opções de inicialização do AION 2 na Steam: abre o Myrkgard Companion quando o processo do jogo
# aparece e fecha quando o jogo termina.
#   Steam > AION 2 > Propriedades > Opções de inicialização:
#     /caminho/myrkgard-companion/packaging/steam-launch.sh gamemoderun %command%
# Pode ser encadeado com outros wrappers de inicialização: cada um executa "$@".
ROOT="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)"
LAUNCHER="$ROOT/bin/myrkgard-companion"
APP="$ROOT/dist/app/MyrkgardCompanion"
LOG="${XDG_STATE_HOME:-$HOME/.local/state}/myrkgard-companion/steam.log"
mkdir -p "$(dirname "$LOG")"

(
    for _ in $(seq 1 90); do
        if pgrep -x 'AION2.exe' >/dev/null; then
            sleep 3
            # Variáveis do runtime da Steam vazariam bibliotecas para o processo .NET.
            setsid env -u LD_PRELOAD -u LD_LIBRARY_PATH "$LAUNCHER" >>"$LOG" 2>&1 </dev/null &
            break
        fi
        sleep 2
    done
) &

"$@"
status=$?

pkill -f "^$APP" 2>/dev/null
exit "$status"
