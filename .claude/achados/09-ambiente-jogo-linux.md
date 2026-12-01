# 09 — Como o AION 2 roda no Linux (ambiente de referência)

Observado em 2026-11-30 com o jogo aberto.

* **Steam AppId 3393110**, **Proton 11.0**, Steam Linux Runtime 4 (pressure-vessel/bwrap),
  `gamemoderun`.
* Executável: `.../steamapps/common/AION2/Aion2/Binaries/Win64/AION2.exe`.
* Processos: `/proc/<pid>/comm` = **`AION2.exe`** (o exe real é o `wine64-preloader`), e há uma thread
  ou processo `GameThread`. A detecção do original compara `Aion2.exe` ignorando maiúsculas, então
  `comm` serve.
* ⚠️ **A linha de comando contém um token de login (`-lp:...`).** Nunca ler, logar ou persistir.
  O detector Linux deve ler só `comm` e o caminho do exe (até `.exe`), nunca o cmdline inteiro.
* **Rede:** o pressure-vessel **não isola a rede**. O `ss -tnp` do host mostra as conexões do jogo, e
  a libpcap no host as captura.
  * servidor de jogo: remoto **:13328/TCP**
  * HTTPS :443 (ignorado pelo BPF) e um par em loopback 127.0.0.1 (IPC interno)
* **Sessão gráfica:** KDE Plasma em **Wayland** (`kwin_wayland`) com XWayland (`DISPLAY=:0`). O Proton
  roda o jogo via XWayland por padrão.

## Implicações para os overlays (maior risco técnico da UI)

| Necessidade | X11/XWayland | Wayland nativo (KWin) |
|---|---|---|
| Sempre no topo | `_NET_WM_STATE_ABOVE` (Avalonia `Topmost`) | O protocolo não permite. Saídas: regra de janela do KWin ("Manter acima"), script KWin, ou rodar o overlay **via XWayland** (o padrão do Avalonia 11 e 12, confirmado em achados/08 T7) |
| Click-through | Shape de input vazio (XShape) | `wl_surface.set_input_region` vazio (precisaria de backend Wayland) |
| Sobre jogo em tela cheia | Só em **borderless/janela**. Exclusivo não | Idem |
| Atalhos globais | `XGrabKey` só recebe com foco em janela X. Jogo via XWayland ajuda parcialmente | Portal `org.freedesktop.portal.GlobalShortcuts` (KDE ≥ 5.27) |

**Decisão:** o overlay roda como cliente X11 (XWayland). **Confirmado** que é o padrão do
Avalonia 12.2 na sessão Wayland do KDE, com transparência e topmost concedidos (achados/08 T7).
~~O jogo deve rodar em janela sem bordas~~. **Atualização (T8):** o AION 2 roda em
`_NET_WM_STATE_FULLSCREEN` via XWayland e o overlay fica acima dele usando o tipo de janela OSD do
KDE. Não é preciso mudar o modo de tela do jogo nem criar regra no KWin. Em outros compositores
(GNOME/Mutter, wlroots) o comportamento do tipo OSD precisa ser testado.
