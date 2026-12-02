# ADR-005 — Launcher nativo com capabilities ambient (padrão QuestLog-Linux)

**Status:** Aceito e implementado (2026-11-30). O usuário pediu "instale como você instalou o QuestLog".

## Contexto
`setcap` direto no executável do app (`tools/linux/grant-capture.sh`) tem dois problemas:
1. Cada `dotnet publish` gera um arquivo novo e **perde as capabilities**, exigindo sudo de novo.
2. File capabilities colocam o processo em *secure-execution* (AT_SECURE): o glibc ignora variáveis
   `LD_*`. Funcionou com o apphost do .NET, mas é frágil.

O projeto irmão `~/Projetos/QuestLog-Linux` resolveu isso com um launcher C (ADR-011/012 de lá).

## Decisão
* `src/launcher/myrkgard-companion.c` → `bin/myrkgard-companion` com **`cap_net_raw,cap_net_admin+p`** (só permitted).
* O launcher (1) roda `packaging/update.sh` **sem** capabilities (re-extrai o instalador mais novo
  em `.claude/Reference/` e republica `dist/app` se `src/` mudou), (2) põe as capabilities em
  inheritable e as eleva ao conjunto **ambient**, (3) faz `execv` de `dist/app/MyrkgardCompanion`.
  Ambient atravessa o execve sem secure-execution.
* `packaging/setup-caps.sh`: compila e só substitui o launcher se o binário mudou. Aplica o setcap via
  pkexec (diálogo de senha do KDE) e remove capabilities antigas de `dist/app` e `dist/probe`.
* `packaging/install-desktop.sh`: `.desktop` "Myrkgard Companion" (com ação "Modo demonstração") e ícone próprio
  `packaging/icons/myrkgard.svg` (SVG + PNGs de 16 a 512 px). Remove os atalhos e ícones antigos
  (`aionflex-linux.desktop`, `myrkgard.desktop`).
* `packaging/steam-launch.sh`: wrapper das opções de inicialização da Steam. Abre o Myrkgard Companion quando
  `AION2.exe` aparece e fecha quando o jogo sai. Pode ser encadeado com o wrapper do QuestLog.

## Validação (2026-11-30 22:15)
`bin/myrkgard-companion` (anteriormente `bin/aionflex`) com o AION 2 aberto: processo do app com `CapPrm=CapEff=CapAmb=0x3000`
(`cap_net_admin,cap_net_raw`), captura ativa em eno1 e lo, overlay `modo=osd`. `update.sh` sem
mudanças leva 0,02 s.

## Consequências
* ✅ Senha pedida só uma vez (e de novo só se `src/launcher/myrkgard-companion.c` mudar).
* ✅ Código e instalador novos entram automaticamente na próxima abertura.
* ⚠️ Qualquer processo filho do app herda as capabilities ambient. O app não executa
  programas externos hoje. Se passar a executar (ex.: `spd-say` para TTS, B-029), limpar o ambient no
  filho (`prctl(PR_CAP_AMBIENT_CLEAR_ALL)`) ou rodar via `systemd-run --user`.
