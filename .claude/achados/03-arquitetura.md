# 03 — Arquitetura

Fonte: `build/decompiled/*`. A raiz de composição é `AionFlex/AionFlex.UI/App.xaml.cs` (1685 linhas),
com `OnStartup` na linha 157 e `ConfigureServices` na linha 913.

## Camadas (Clean Architecture)

```
AionFlex (UI, WPF, net8.0-windows)          ← composição DI, janelas, overlays, ViewModels
   ├── AionFlex.Application (net8.0)        ← casos de uso, repositórios JSON, cálculo de DPS
   ├── AionFlex.Infrastructure (net8.0)     ← captura, parsing, auth, licença, rede, settings
   └── AionFlex.Core (net8.0)               ← modelos, interfaces, decoders, specs de tema
```

| Assembly | Arquivos .cs | Destaques por namespace (nº de arquivos) |
|---|---:|---|
| Core | ~630 | Models 170, Combat 88, Overlay 46 + Themes 31, Interfaces 42, Parsing 35, Pvp 21, BossGuides 21, Schedules 19, Capture 18 |
| Application | ~170 | ProfileUpload 24+8, Pets 21, Pvp 20, Skills 15, PlayerStats 12, Gear/FieldBosses/Defense 7 |
| Infrastructure | ~90 | PacketCapture 8, PacketParsing (+Dps, +Features, +Diagnostics) ~22, Licensing 13, Auth 7, Telemetry 6 |
| UI | ~540 | ViewModels 187, Services 64, Pets 39, Pvp 37+10, Views 37+5, Overlay.Themes 40 (+ sub-temas) |

Total: **1438 arquivos, 182.820 linhas** de C# descompilado, mais **58 XAML** (22.326 linhas).

## Pipeline principal (tempo real)

```
libpcap ──► NpcapCaptureService ──PayloadCaptured──► MainViewModel (fila + SemaphoreSlim)
 (SharpPcap)  BPF + dedupe TCP     (CapturedPayload)     │ ProcessPayloadQueueAsync / DrainPayloadQueue
                                                         ▼
                                    PacketParserFacade.ProcessPayload(payload)
                                      ├─ DPS na thread de captura: DpsPacketParser (7224 linhas)
                                      │    TunnelFrameUnwrapper → FramedBundleAssembler → decoders
                                      └─ features numa thread de fundo: PlayerStats, Pet, Genus, Wing,
                                           Gear, Daevanion, Titles (FeatureStreamReassembler)
                                                         │ eventos: DamageEventParsed, ...
                                                         ▼
                 DataRepository ◄── DpsCalculator ◄── trackers (Buff, Stagger, Defense, PartyBuff, HP...)
                                                         ▼
                                     ViewModels → Overlay / Dashboard / painéis
```

* Assinatura do parser: `MainViewModel.cs:2857` (`PayloadCaptured += OnPayloadCaptured`), com consumo
  em `:2936-2990`.
* Assinantes de `DamageEventParsed`: `MainViewModel.cs:2859-2917` (DPS, enrage timer, boss guide,
  stagger, ground hazards, last hit, defense, party buff).

> ⚠️ **Lógica de domínio na UI:** a gravação dos eventos no `DataRepository`
> (`MainViewModel.cs:3397-3460`) fica no ViewModel, junto com filtros de BossOnly, treino e boss
> labels. Sem esse handler, o `DpsCalculator` não vê nada (validado em achados/08 T5). Todo host
> novo (headless ou Avalonia) precisa portar esse handler (B-014).

> ⚠️ **Dados de jogo exigem carga explícita:** cada repositório (`SkillRepository`, `MobRepository`...)
> só carrega os JSON em `ReloadAsync()`, chamado pelo `App.OnStartup` original, com caminhos relativos ao
> cwd. Ver `PipelineStartup` e achados/08 T10.

## Injeção de dependência (resumo de `ConfigureServices`, `App.xaml.cs:913-1340`)

* **Dados:** `IDataRepository`→`DataRepository`; `ISkillRepository`, `IMobRepository`,
  `ISkillDetailRepository` e `IProcBuffRepository` recebem um provedor de idioma de `LocalizationService`.
* **Captura e parsing:** `IPacketCaptureService`→**`NpcapCaptureService`** (`:948`, o ponto de troca
  para o Linux), `ProtocolHealthMonitor`, `RejectedRecordDump`, os parsers `I*PacketParser` e
  `IPacketParser`→`PacketParserFacade`.
* **Domínio:** `IDpsCalculator`, `HpTracker`, `IBuffTracker`, `IPartyBuffTracker`, `IStaggerTracker`,
  `PlayerStatsTracker`, os trackers de Pet/Genus/Wing/Gear/Daevanion/Title, `SessionService`,
  `TrainingSession*`, `FieldBoss*`, `WalletTracker`, `CharacterRosterStore`, `ArmoryService`
  (`NcsoftArmoryClient`).
* **Conta e licença:** `ILicenseService`, `FirebaseAuthClient`, `FirebaseSessionStore`,
  `FirebaseAuthService`, `LicenseCacheManager`, `EntitlementJwtVerifier`, `EntitlementCacheManager`,
  `EntitlementClient("https://license.aionflex.gg")`, `EntitlementService` (também `IFeatureGate`),
  `EntitlementRefreshScheduler`.
* **Consentimento e upload:** `IConsentDialogPresenter`→`WpfConsentDialogPresenter` (UI),
  `ConsentService`, `UploadQueue`, `JwtTokenCache`, `ProfileUploadService`, `SnapshotBuilder`.
* **Sistema:** `IUpdateService`→`UpdateService`, `WindowTitleDetector`, `GameWindowMonitor`.
* **UI:** `MainViewModel`, `SettingsViewModel`, `HotkeyBindingsController`, `WindowsHubViewModel` e
  controladores de painel.
* PvP: `services.AddPvpServices(...)`, em `AionFlex.Application.Pvp/PvpServiceCollectionExtensions.cs`.

## Inicialização (`OnStartup`)

1. `SingleInstanceGate.TryAcquire("AionFlex_SingleInstance_Mutex", ..._Closing)`, com sinal
   `..._Show` para trazer a janela existente para frente. Usa mutex e eventos nomeados do Windows.
2. Serilog, `ConfigureServices` e `BuildServiceProvider`.
3. `EntitlementRefreshScheduler.Start()` (`:552`) e `ConsentService.GateAppStartup()` (`:560`).
4. Janela de startup/login (`StartupWindow`), dashboard, overlay, tray e hotkeys.
5. Inscrição em `featureGate.TierChanged` (`:760`), que liga e desliga recursos por plano.

## Implicação para o port

O ponto de troca é a composição DI. Um **novo host** (Avalonia) pode registrar os mesmos serviços
originais e trocar só as implementações dependentes de plataforma. Os pontos de troca são
`IPacketCaptureService`, `IConsentDialogPresenter` e as classes estáticas Windows-only listadas em
04, que precisam de outra estratégia (ADR-004).
