#!/usr/bin/env bash
# Publica um executável do port (apphost nativo) e concede CAP_NET_RAW + CAP_NET_ADMIN
# APENAS a esse binário. Nunca aplique setcap em /usr/bin/dotnet: daria captura de rede
# a qualquer programa .NET da máquina.
#
# ⚠️ LEGADO para o app: o caminho padrão agora é o launcher (packaging/setup-caps.sh + bin/aionflex,
#    ADR-005), que mantém a permissão entre rebuilds. Use este script só para o probe de diagnóstico.
# Uso: tools/linux/grant-capture.sh [probe|app]     (padrão: probe; pede sudo só para o setcap)
# Obs: recompilar/republicar remove as capabilities — rode de novo.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
TARGET="${1:-probe}"

case "$TARGET" in
  app)   PROJ="$ROOT/src/AionFlex.Linux.App";   OUT="$ROOT/dist/app";   BIN="$OUT/AionFlexLinux" ;;
  probe) PROJ="$ROOT/src/AionFlex.Linux.Probe"; OUT="$ROOT/dist/probe"; BIN="$OUT/AionFlex.Linux.Probe" ;;
  *) echo "alvo inválido: $TARGET (use app ou probe)" >&2; exit 2 ;;
esac

if [[ ! -f "$ROOT/build/extracted/app/AionFlex.Core.dll" ]]; then
  echo "Assemblies originais ausentes. Rode antes:" >&2
  echo "  python3 -I tools/inno67-extract/inno67_extract.py .claude/Reference/AionFlex-v*-Setup.exe build/extracted" >&2
  exit 1
fi

dotnet publish "$PROJ" -c Release -r linux-x64 --self-contained false -o "$OUT" >/dev/null
echo "Publicado em $OUT"

sudo setcap cap_net_raw,cap_net_admin=eip "$BIN"
getcap "$BIN"
echo
if [[ "$TARGET" == app ]]; then
  echo "Pronto. Rode:  $BIN            (ao vivo; cai para demo se a captura falhar)"
  echo "         ou:  $BIN --demo     (combate fictício)"
else
  echo "Pronto. Teste com:  $BIN --list-devices   e depois   $BIN --events"
fi
