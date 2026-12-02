# ADR-006 — Multiplataforma (Linux + Windows), binário único e configuração portátil

**Status:** Aceito e implementado (2026-12-02, sessão #12). Pedido do usuário: "deixar o projeto
cross-plataforma (Linux e Windows)", "o GitHub Actions deve criar os binários Windows e Linux",
"nosso binário deve ser único com o frontend + backend", "salvar as configurações na pasta local do
executável" e "o overlay só deve ficar visível se o AION 2 estiver em foco; o painel pode aparecer
normalmente sem o jogo".

## Contexto
Com o backend 100% próprio (ADR-001 substituído), quase tudo já era portável (.NET 10, Avalonia,
SQLite, SharpPcap). Na validação em Windows 11 (achados/08 T19) sobraram quatro pontos Linux-only:
1. **Seleção de interfaces de captura**: comparava o nome do device pcap com `NetworkInterface.Name`.
   No Npcap o device é `\Device\NPF_{GUID}` e a interface é "Ethernet"/"Wi-Fi": nada batia e só o
   loopback era capturado.
2. **Overlay**: tipo OSD e click-through só existiam via X11 (`X11OverlayInterop`).
3. **Foco do jogo**: `GameFocusWatcher` só lia `_NET_ACTIVE_WINDOW` do X11.
4. **Configuração**: gravada em `~/.config/myrkgard` também no Windows.

## Decisões
1. **Captura** (`PcapCaptureService`, ex-`LinuxPcapCaptureService`): uma classe só para libpcap e Npcap.
   O device entra se o nome *ou* o GUID do Npcap (`NetworkInterface.Id`) for de uma interface ativa.
   `MYRKGARD_CAPTURE_IFACES` aceita nome do device, GUID ou nome amigável. Sem libpcap/Npcap, mensagem
   clara (`MissingLibraryHint`); dica de permissão por sistema (`PermissionHint`).
2. **Camada de plataforma no frontend** (`frontend/MyrkgardCompanion.App/Core/Platform/`):
   * `IOverlayWindowInterop` — `Linux/X11WindowInterop` (OSD + XShape) e `Windows/Win32WindowInterop`
     (`WS_EX_NOACTIVATE` + `WS_EX_LAYERED` + `WS_EX_TRANSPARENT`; as "ilhas" clicáveis, como o cadeado,
     são feitas acompanhando o cursor a cada 50 ms porque o Win32 não tem região de input por retângulo).
   * `IForegroundProbe` — `X11ForegroundProbe` (WM_CLASS) e `Win32ForegroundProbe` (processo `AION2`).
   * `OverlayPlatform` escolhe pelo `HandleDescriptor` ("XID"/"HWND"); sem suporte (Wayland nativo,
     macOS, headless) devolve `null` e a janela vira topmost comum.
3. **Regra de visibilidade do overlay**: o overlay e as janelas filhas (detalhamento, eventos) só
   aparecem com o **AION 2 em foco**. O Painel em foco esconde o overlay; o Painel em si fica sempre
   visível (com ou sem jogo). Janela do overlay em foco mantém o estado enquanto o jogo roda; se o jogo
   fechou, esconde. Exceções: `--demo` e sistemas sem como detectar o foco (overlay sempre visível).
   A opção "Esconder no Alt+Tab" saiu das Configurações (deixou de ser opcional).
4. **Binário único**: `dotnet publish -r <rid>` do App gera um executável single-file (frontend +
   backend in-process), self-contained no CI, com as libs nativas (Skia, HarfBuzz, SQLite) embutidas e
   sem `.pdb`. Ao lado só vai `licenses/fonts/*-OFL.txt` (exigência da OFL). libpcap/Npcap ficam fora
   (são do sistema). Ícone do Windows: `Assets/myrkgard.ico`.
5. **Configuração portátil** (`ConfigPaths`): `MYRKGARD_CONFIG_DIR` → `<pasta do executável>/config`
   (se gravável) → pasta do usuário (`%APPDATA%\myrkgard` / `$XDG_CONFIG_HOME/myrkgard` / `~/.config/myrkgard`).
   Na primeira execução portátil, os `.json` da pasta do usuário são copiados (sem sobrescrever).
   Banco SQLite (histórico de lutas/treino) e logs continuam em `LocalApplicationData/myrkgard-companion`.
6. **CI** (`.github/workflows/ci.yml`): build + testes + `--self-test` em `ubuntu-latest` e
   `windows-latest`, compilação do launcher C, artefatos `MyrkgardCompanion-<versão>-{linux-x64.tar.gz,win-x64.zip}`
   em todo push, e Release no GitHub (com `SHA256SUMS.txt`) em tag `vX.Y.Z`.

## Consequências
* ✅ Mesmo código nos dois sistemas; o que é nativo fica isolado em `Core/Platform/{Linux,Windows}`.
* ✅ Usuário Windows baixa um `.zip` com um `.exe` e instala o Npcap; não precisa do .NET.
* ⚠️ No Windows o jogo precisa estar em **tela cheia sem bordas/janela**: fullscreen exclusivo
  cobre qualquer overlay.
* ⚠️ Linux pelo release (sem o launcher): a captura precisa de `setcap cap_net_raw,cap_net_admin+eip`
  no executável. A instalação pelo repositório (launcher + `update.sh`) continua como antes.
* ⏳ Falta validar com o AION 2 real no Windows: nome do processo (`AION2.exe` foi observado via Proton),
  captura via Npcap e overlay sobre o jogo (backlog B-082).
