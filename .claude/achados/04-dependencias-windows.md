# 04 — Dependências Windows-only e equivalentes Linux

Levantamento feito com `grep` de `DllImport`, `ProtectedData`, `System.Management`, `Registry`,
`System.Speech` e `NotifyIcon` em `build/decompiled`. Foram encontrados 64 `DllImport`
(`user32` 58, `kernel32` 4, `wintrust` 1, `dwmapi` 1).

## A. Backend (assemblies net8.0 reutilizados como estão)

| # | Ponto | Arquivo | O que faz | Comportamento no Linux | Ação |
|---|---|---|---|---|---|
| W1 | `HardwareFingerprint.Generate()` (estático) | `Infrastructure.Licensing/HardwareFingerprint.cs` | SHA-256 de `Win32_BaseBoard.SerialNumber \| Win32_Processor.ProcessorId` via WMI | O WMI falha em silêncio e o resultado vira `sha256("UNKNOWN_MB\|UNKNOWN_CPU")`, **igual para todo usuário Linux** | **Crítico (licença).** Gerar um ID por máquina (`/etc/machine-id` + DMI `product_uuid`, quando legível). Chamado em `EntitlementService.cs:58,72,91` e `StartupWindow.xaml.cs:374` |
| W2 | `ProtectedData.Protect/Unprotect` (DPAPI) | `FirebaseSessionStore.cs:25,38`, `LicenseCacheManager.cs:26,39`, `EntitlementCacheManager.cs:40,62` | Criptografa o cache de sessão, licença e entitlement | `Load()` captura a exceção e devolve null. **`Save()` lança `PlatformNotSupportedException`**, então o login não persiste e o cache offline de entitlement não é gravado | Substituir por Secret Service (libsecret/KWallet) ou AES-GCM com chave no keyring |
| W3 | `WindowTitleDetector` (`EnumWindows`, `QueryFullProcessImageName`...) | `Infrastructure.WindowManagement/WindowTitleDetector.cs` | Acha a janela de `Aion2.exe` (título e caminho do exe), usado por `GameWindowMonitor` e `ClientRegionDetector` | `DllNotFoundException` (user32) | Detectar o processo por `/proc/*/comm == "AION2.exe"` e `/proc/<pid>/cmdline` (caminho do exe). Título via XWayland (`_NET_WM_NAME`) se necessário |
| W4 | `AuthenticodeVerifier` (`WinVerifyTrust`) | `Infrastructure.Security/AuthenticodeVerifier.cs` | Confere a assinatura do instalador do **Npcap** antes de executá-lo (`StartupWindow.xaml.cs:493`) | Não se aplica | Remover o fluxo "instalar Npcap". No Linux, só checar libpcap e capabilities |
| W5 | `NpcapCaptureService` | `Infrastructure.PacketCapture/NpcapCaptureService.cs` | Abre **todos** os devices libpcap | No Linux, abre pseudo-devices (`any`, `dbus-*`, `bluetooth*`, `nflog`, `nfqueue`): `any` duplica pacotes e os outros dão erro de link-layer | ✅ Já substituído por `LinuxPcapCaptureService` (DI) |
| W6 | `UpdateService` + `AionFlex.Updater.exe` | `Infrastructure.Updating/*` | Baixa `/api/update` (instalador Windows) e roda o updater | Instalaria um binário Windows | Desligar o auto-update. O port tem seu próprio fluxo de atualização (re-extração) |
| W7 | Privilégio de captura | — | No Windows, o Npcap resolve | `PermissionDenied` sem capabilities | `setcap cap_net_raw,cap_net_admin=eip` só no executável do port |

## B. UI (AionFlex.dll, WPF) — será reescrita (Avalonia)

| Arquivo | APIs Win32 | Função | Equivalente Linux |
|---|---|---|---|
| `OverlayWindow.xaml.cs` + 12 janelas flutuantes (ApGainFloater, BossGuide*, ProcBar, FieldBossPanel, RosterPanel, Breakdown, PartyCheck, MechanicsPanel, OverlayReveal/Unlock, FarmingPanel) | `Get/SetWindowLong` com `WS_EX_LAYERED \| WS_EX_TRANSPARENT \| WS_EX_NOACTIVATE`, `GetForegroundWindow`, `GetWindowThreadProcessId` | **Click-through**, sem roubar foco, mostrar só com o jogo em primeiro plano | Avalonia: `IsHitTestVisible`/input shape. X11: `XShapeCombineRegion` com região de input vazia. KWin: regra de janela ou script. Wayland puro: `wlr-layer-shell` (não no KWin < 6.x) — ver 09 |
| `TopmostKeeper.cs` | `SetWindowPos(HWND_TOPMOST)`, `SetWinEventHook`, `DwmGetWindowAttribute`... | Mantém o overlay acima do jogo | `Topmost=true` (X11 `_NET_WM_STATE_ABOVE`); no Wayland/KWin, regra "Manter acima" |
| `HotkeyManager.cs`, `PvpDevHotkey.cs` | `RegisterHotKey`, `GetAsyncKeyState` | Atalhos globais | XDG Desktop Portal `GlobalShortcuts` (KDE ≥ 5.27), ou X11 `XGrabKey` no XWayland, ou evdev (`/dev/input`, exige grupo `input`) |
| `TrayIconService.cs` | WinForms `NotifyIcon`, `SetWindowsHookEx` | Ícone na bandeja e menu | Avalonia `TrayIcon` (StatusNotifierItem via DBus) |
| `MonitorInterop.cs`, `FarmingPanelWindow` | `EnumDisplayMonitors`, `GetMonitorInfo`, `GetDpiForSystem` | Posicionamento por monitor e DPI | Avalonia `Screens` |
| `BossGuideSpeaker.cs` | `System.Speech` | TTS de mecânicas | `speech-dispatcher` (`spd-say`) ou `espeak-ng` |
| `SingleInstanceGate` | Mutex e eventos nomeados | Instância única e "mostrar" | Lock file + Unix domain socket em `$XDG_RUNTIME_DIR` |
| Fontes do sistema | `Segoe MDL2 Assets` (**140 usos**, glifos de ícone), `Consolas` (108), `Segoe UI`, `Segoe UI Symbol` | Ícones e texto | Ícones: mapear os codepoints MDL2 para **Fluent UI System Icons** (MIT) ou Material Symbols (Apache-2.0). Monoespaçada: JetBrains Mono/DejaVu Sans Mono. UI: Inter/Noto Sans |
| `Clipboard`, `MessageBox`, `BitmapImage`, `Dispatcher` em 16 ViewModels | WPF | — | Avalonia: `IClipboard`, diálogo próprio, `Bitmap`, `Dispatcher.UIThread` |

## C. Dependências que **não** são problema

* `SharpPcap`/`PacketDotNet`/`K4os.LZ4`/`Serilog`/`MS.Extensions.*`: multiplataforma.
* Caminhos de dados (`AppContext.BaseDirectory/data`) e `Environment.SpecialFolder`: resolvem no Linux.
* HTTP (HttpClient), JSON e JWT (`EntitlementJwtVerifier` com a chave pública PEM embutida): portáveis.
