#!/usr/bin/env bash
# Publica um executável (apphost nativo) e concede CAP_NET_RAW + CAP_NET_ADMIN APENAS a esse binário.
# Para o app, o caminho padrão é o launcher (packaging/setup-caps.sh + bin/myrkgard-companion, ADR-005).
# Use este script principalmente para o probe de diagnóstico.
# Uso: tools/linux/grant-capture.sh [probe|app]     (padrão: probe)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
TARGET="${1:-probe}"

case "$TARGET" in
  app)   PROJ="$ROOT/frontend/MyrkgardCompanion.App";   OUT="$ROOT/dist/app";   BIN="$OUT/MyrkgardCompanion" ;;
  probe) PROJ="$ROOT/backend/src/MyrkgardCompanion.Probe"; OUT="$ROOT/dist/probe"; BIN="$OUT/MyrkgardCompanion.Probe" ;;
  *) echo "alvo inválido: $TARGET (use app ou probe)" >&2; exit 2 ;;
esac

dotnet publish "$PROJ" -c Release -r linux-x64 --self-contained false -o "$OUT" >/dev/null
echo "Publicado em $OUT"

sudo setcap cap_net_raw,cap_net_admin=eip "$BIN"
getcap "$BIN"
echo
if [[ "$TARGET" == app ]]; then
  echo "Pronto. Rode:  $BIN            (ao vivo; cai para demo se a captura falhar)"
  echo "         ou:  $BIN --demo     (combate simulado)"
else
  echo "Pronto. Teste com:  $BIN --list-devices   e depois   $BIN --events"
fi
