# Roteiro 04 — Interface (Avalonia)

```bash
cd ~/Projetos/myrkgard-companion
dotnet build -c Release

# Demo: sem jogo e sem permissão. Abre o overlay com uma party fictícia.
dotnet run --project src/MyrkgardCompanion.App -c Release -- --demo

# Ao vivo: publica em dist/app e dá CAP_NET_RAW/NET_ADMIN ao executável (sudo só no setcap)
tools/linux/grant-capture.sh app
dist/app/MyrkgardCompanion            # se a captura falhar, cai para demo com o motivo em vermelho no rodapé
dist/app/MyrkgardCompanion --verbose  # logs Debug no terminal
```

## Uso do overlay
* **Arrastar:** segure o cabeçalho (faixa dourada). **Redimensionar:** use o ◢ no canto inferior direito.
  No modo OSD, o próprio app move a janela (o KWin não move janelas OSD).
* **⟲** zera o medidor. **🔓/🔒** trava a posição e esconde os controles. **✕** fecha.
* Linha com borda dourada à esquerda = seu personagem (quando o parser identifica o jogador local).
* O rodapé mostra interfaces de captura, pacotes e eventos (ao vivo) ou o motivo do modo demo.

## Jogo + overlay
* Funciona com o AION 2 em tela cheia (XWayland). O overlay usa o tipo de janela **OSD** do KDE:
  fica acima do jogo e **não rouba o foco**. No log aparece `[overlay] ... modo=osd`.
* **Travar (🔓→🔒):** o mouse passa a atravessar o overlay para o jogo. Só o 🔒 continua clicável,
  para destravar.
* Se algo der errado no seu compositor, use `--overlay=normal` (janela comum "sempre no topo";
  aí o jogo precisa estar em janela sem bordas).

## Verificação visual sem abrir janela (usada pelo agente)
```bash
dotnet run --project tools/ui-snapshot -c Release -- /caminho/overlay.png 5
```
Renderiza o overlay em modo headless (Skia) após 5 s de demo e salva o PNG.
