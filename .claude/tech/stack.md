# Stack técnica do port Linux

| Camada | Escolha | Motivo |
|---|---|---|
| Runtime | **.NET 10** (LTS) | Já instalado. Roda os assemblies net8 originais via `RollForward=Major` (validado) |
| UI | **Avalonia UI 12.2.0** (XAML, MVVM, renderização Skia; em Linux usa X11/XWayland por padrão) | O mais próximo do WPF em sintaxe e conceitos. Suporta Linux X11, Wayland (experimental), Windows e macOS. Ver ADR-002 |
| MVVM | CommunityToolkit.Mvvm 8.4 | Mesmo do original. Os VMs portam quase sem mudança |
| Backend | Assemblies originais `AionFlex.Core/Application/Infrastructure` | ADR-001 |
| Captura | SharpPcap 6.3 + PacketDotNet 1.4.7 + **libpcap** | Mesmas versões do original |
| Adaptadores Linux | `src/MyrkgardCompanion.Platform` (código próprio) | ADR-003, ADR-004 |
| Segredos | Secret Service (libsecret / KWallet via DBus, pacote `Tmds.DBus.Protocol`) | Substitui DPAPI (W2) |
| HWID | `/etc/machine-id` + `/sys/class/dmi/id/product_uuid` (quando legível) → SHA-256 | Substitui WMI (W1) |
| Detecção do jogo | `/proc/*/comm` | Substitui EnumWindows (W3) |
| Atalhos globais | XDG Portal `GlobalShortcuts` (DBus), com fallback X11 | Substitui RegisterHotKey |
| Tray | Avalonia `TrayIcon` (StatusNotifierItem) | Substitui NotifyIcon |
| TTS | speech-dispatcher (`spd-say`) | Substitui System.Speech |
| Ícones | Fluent UI System Icons (MIT) mapeando os glifos Segoe MDL2 | Segoe MDL2 é proprietária |
| Patching de seams (se ADR-004 = opção B) | Lib.Harmony 2.x | Troca em runtime de métodos estáticos Windows-only |
| Logs | Serilog (igual ao original) | — |
| Empacotamento | Script de instalação que extrai do `.exe` do usuário, `.desktop`, `setcap`. Depois: PKGBUILD (AUR) e AppImage **sem** binários proprietários | Regra 2 do claude.md |
| Ferramentas de RE | ILSpy CLI (`ilspycmd` 11.2), extrator Python próprio, `issrc` (fonte do Inno) | — |

## Pacotes de UI (próprios do port)

Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Fonts.Inter, Avalonia.Headless e
Avalonia.Skia **12.2.0** · CommunityToolkit.Mvvm 8.4.0

## Versões de pacote fixadas (espelham `AionFlex.deps.json` 2.221.2)

K4os.Compression.LZ4 1.3.8 · Microsoft.Extensions.{DependencyInjection,Logging,Options} 10.0.2 ·
PacketDotNet 1.4.7 · SharpPcap 6.3.0 · Serilog 4.3.0 · Serilog.Sinks.File 7.0.0 ·
Serilog.Extensions.Logging 10.0.0 · CommunityToolkit.Mvvm 8.4.0 · System.Management 8.0.0 ·
System.Security.Cryptography.ProtectedData 8.0.0

> A cada nova versão do AionFlex, confira o `deps.json` e atualize esta tabela e os `.csproj`.
