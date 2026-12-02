# Stack técnica — Myrkgard Companion

Atualizado em 2026-12-02 (sessão #12). Backend 100% próprio, multiplataforma Linux + Windows (ADR-006).
A stack antiga (reuso dos DLLs `AionFlex.*`, Harmony, Serilog, `MyrkgardCompanion.Platform`) foi
abandonada com o ADR-001; ver o histórico no git se precisar.

| Camada | Escolha | Onde |
|---|---|---|
| Runtime | **.NET 10** (`Directory.Build.props`: `net10.0`, `Nullable`, `ImplicitUsings`) | todos os projetos |
| Domínio | Código puro, zero dependências | `backend/src/MyrkgardCompanion.Domain` |
| Aplicação | Serviços de combate (DPS/HPS, HP, chefe/enrage, eventos, pets, treino, demo) | `backend/src/MyrkgardCompanion.Application` |
| Captura | **SharpPcap 6.3.0 + PacketDotNet 1.4.7** sobre **libpcap** (Linux) ou **Npcap** (Windows) | `Infrastructure/Capture/PcapCaptureService.cs` |
| Protocolo | Parser próprio TCP 13328 (varint, LZ4 via **K4os.Compression.LZ4 1.3.8**) + decoders | `Infrastructure/Protocol/` |
| Persistência | **Microsoft.Data.Sqlite 10.0.5** + SQLitePCLRaw.lib.e_sqlite3 2.1.14 (histórico de lutas, treino) | `Infrastructure/Persistence/` |
| Catálogos | JSON opcionais (`skills`, `mobs`, `pet_atlas`, `boss_guides`, `event_schedules`) com fallback embutido | `Infrastructure/Data/` (`GameDataPathResolver`) |
| Integração externa | Agenda de eventos via Worker do usuário → kisk.app | `Infrastructure/External/KiskTimersService.cs` |
| DI / logs | Microsoft.Extensions.DependencyInjection / Logging (+ Console) **10.0.2** | `Infrastructure/DependencyInjection.cs` |
| UI | **Avalonia 12.2.0** (Desktop, Themes.Fluent, Fonts.Inter) + **CommunityToolkit.Mvvm 8.4.0** | `frontend/MyrkgardCompanion.App` |
| Overlay nativo | Linux: X11/XWayland (tipo OSD + XShape) · Windows: user32 (`WS_EX_NOACTIVATE/LAYERED/TRANSPARENT`) | `App/Core/Platform/{Linux,Windows}` |
| Foco do jogo | Linux: `_NET_ACTIVE_WINDOW` + WM_CLASS `steam_app_3393110` · Windows: processo `AION2` em primeiro plano | `App/Core/Platform/*ForegroundProbe` |
| Configuração | JSON portátil em `<executável>/config` (fallback `%APPDATA%\myrkgard` / `~/.config/myrkgard`) | `App/Core/Config/ConfigPaths.cs` |
| Tray | Avalonia `TrayIcon` (StatusNotifierItem no Linux, área de notificação no Windows) | `App.axaml.cs` |
| Fontes | Cinzel, Barlow Semi Condensed, Saira Condensed (**OFL**, com licença em `licenses/fonts/`) | `App/Assets/Fonts` |
| Testes | **xUnit 2.9.3** + Microsoft.NET.Test.Sdk 17.13.0 | `backend/tests/MyrkgardCompanion.UnitTests` |
| Snapshot de UI | Avalonia.Headless + Avalonia.Skia 12.2.0 (PNG sem janela real) | `tools/ui-snapshot` |
| Launcher Linux | C (gcc), capabilities *ambient* `CAP_NET_RAW`/`CAP_NET_ADMIN` + auto-update (ADR-005) | `launcher/myrkgard-companion.c` |
| Entrega | **Binário único** single-file por sistema (frontend + backend), self-contained no CI | `MyrkgardCompanion.App.csproj` |
| CI/CD | GitHub Actions: build/teste Linux+Windows, artefatos, Release em tag `v*` | `.github/workflows/ci.yml` |
| Ferramenta de RE (histórico) | Extrator Inno 6.7 próprio em Python | `tools/inno67-extract` |

## Dependências de sistema

| Sistema | Precisa | Observação |
|---|---|---|
| Linux | `libpcap` | Captura sem root: launcher com caps ambient (`packaging/setup-caps.sh`) ou `setcap` no binário do release |
| Linux | X11/XWayland (`libX11`, `libXext`) | Overlay OSD e detecção de foco. Wayland nativo: overlay vira topmost comum e fica sempre visível |
| Windows | **Npcap** (https://npcap.com) | Sem a opção "restrict to Administrators" a captura roda sem elevar |
| Windows | AION 2 em tela cheia **sem bordas** ou janela | Fullscreen exclusivo cobre overlays |

## Ainda não implementado (ver backlog)

Atalhos globais (portal GlobalShortcuts no Linux / `RegisterHotKey` no Windows), TTS e sons de alerta
(speech-dispatcher / `System.Speech`), instância única, log em arquivo (o app Windows é `WinExe` e não
tem console).
