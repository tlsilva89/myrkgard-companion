# Fases 3 e 4 — UI Avalonia (.NET 10)

## Fase 3 (núcleo) — iniciada 2026-11-30

Estado: os itens 1, 2 (parcial), 3 (parcial) e 5 (núcleo) já estão prontos. Ver backlog B-021/B-022/B-024.
1. Projeto `src/MyrkgardCompanion.App` (Avalonia 12.2, .NET 10, CommunityToolkit.Mvvm 8.4).
2. Abstrações: `IUiDispatcher`, `IDialogService`, `IClipboardService`, `IImageLoader`, `IOverlayWindowService`.
3. Spike B-021: janela transparente, topmost e click-through sobre o AION 2 (Proton/XWayland) no KDE Wayland.
4. Portar `MainViewModel` (5838 linhas) dividido em serviços: ingestão, sessão e snapshot.
5. `OverlayWindow` + 1 tema (Classic/Elyos) + `OverlayThemePicker`.
6. `StartupWindow` (login), `ConsentDialog`, `VerificationCodeDialog`, `ErrorDialog`, `UpdateDialog` (versão Linux).
7. `DashboardWindow`: abas principais (meter, configurações, conta).
8. Tray (Avalonia `TrayIcon`).

## Fase 4 (completa)
Breakdown, PlayerDetails, DamagePerTarget, FightReport, TargetDetail, TrainingComparison, ProcBar,
BossGuide (+TTS), FieldBoss, Mechanics, PartyCheck, Roster, Farming/PetAtlas, PvP (todos), GearTab,
StatCalibration, Help/About. Os 7 temas de overlay. Atalhos globais (portal). Localização.

## Regras de conversão WPF → Avalonia
Ver `styles/conversao-wpf-avalonia.md`.
