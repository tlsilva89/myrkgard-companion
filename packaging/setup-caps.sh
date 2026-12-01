#!/usr/bin/env bash
# Compila o launcher (bin/aionflex) e concede as capabilities de captura a ELE (ADR-005).
# O launcher fica em bin/, fora de dist/: republicar o app mantém as capabilities.
# Trocar o launcher as remove, então só é preciso rodar de novo quando src/launcher mudar.
set -euo pipefail

ROOT="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)"
LAUNCHER="$ROOT/bin/aionflex"
SOURCE="$ROOT/src/launcher/aionflex.c"
CAPS="cap_net_raw,cap_net_admin+p"

mkdir -p "$ROOT/bin"
# Só substitui o launcher se o binário compilado mudou: um arquivo novo perde as capabilities.
candidate="$(mktemp)"
trap 'rm -f "$candidate"' EXIT
gcc -O2 -Wall -Wextra -Werror -o "$candidate" "$SOURCE"
if ! cmp -s "$candidate" "$LAUNCHER"; then
    install -m 0755 "$candidate" "$LAUNCHER"
fi

commands="setcap $CAPS '$LAUNCHER'"
# Capabilities antigas aplicadas direto nos executáveis (tools/linux/grant-capture.sh) não são mais usadas.
for old in "$ROOT/dist/app/AionFlexLinux" "$ROOT/dist/probe/AionFlex.Linux.Probe"; do
    if [[ -x "$old" ]] && getcap "$old" 2>/dev/null | grep -q cap_; then
        commands="setcap -r '$old'; $commands"
    fi
done

if getcap "$LAUNCHER" | grep -q cap_net_raw && [[ "$commands" != *"setcap -r"* ]]; then
    echo "[setup-caps] já configurado: $(getcap "$LAUNCHER")"
    exit 0
fi

if [[ $EUID -eq 0 ]]; then
    sh -c "$commands"
elif command -v pkexec >/dev/null; then
    pkexec sh -c "$commands"
else
    sudo sh -c "$commands"
fi
echo "[setup-caps] $(getcap "$LAUNCHER")"
