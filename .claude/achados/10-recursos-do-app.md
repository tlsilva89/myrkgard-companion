# 10 — Inventário de recursos do AionFlex 2.221.2 (e status no port Linux)

Fontes: `AionFlex/AionFlex.UI.Views/HelpWindow.xaml` (texto de ajuda oficial), `Core.Models/Feature.cs`
(recursos liberados por plano), namespaces de Core/Application/UI (achados/03, 07) e as 58 views.

## Planos

> **Regra no port:** enquanto o entitlement não estiver ligado (B-045), vale o comportamento do plano
> gratuito. O overlay mostra no máximo **5 linhas**, como o original sem `PartyOverlay`
> (`OverlayViewModel.cs:2264`: `PartyOverlay ? 10 : 5`).

* `EntitlementSnapshot.Free(...)` = plano `free` **sem nenhuma feature da lista abaixo**. O servidor de
  licença envia no JWT a lista de features liberadas (`FeatureKeys`). A ajuda marca alguns recursos como **(Pro)**.
* Features controladas (`Feature.cs`): `PartyOverlay, SessionHistory, PersonalBests, Training,
  AccuracyAnalytics, DefenseAnalytics, DamageTaken, SkillRotation, CrossSession, PerBossHistory,
  Checklist, DataUploadToggle, UpdateChannelLatest, PlayerDetails, PvpMode, MechanicsAlerts,
  OverlayAppearance, EventAlerts, LootEnergy, GearInspect, StaggerMeter`.

Legenda do port: ✅ funciona · 🟡 parcial · ⬜ não portado

| Área | Recurso | Detalhe (do app original) | Port |
|---|---|---|---|
| **Medidor** | DPS em tempo real por jogador | Captura passiva, por jogador da party | ✅ |
| | Modo Chefe / Todos os alvos | Alterna dano só no chefe ou em tudo; setas para trocar de alvo | ✅ Lote 1 |
| | Breakdown por skill | Clique na linha: dano, hits, crítico e % por skill (`BreakdownWindow`) | ✅ Lote 1 |
| | Medidor de cura | Botão ✚: healers por cura/s, breakdown por skill | ✅ Lote 1 (sem breakdown de cura) |
| | Dano recebido / defesa / precisão | `DamageTaken`, `DefenseAnalytics`, `AccuracyAnalytics` (Pro) | ⬜ |
| | Detecção de combate e wipe | Ponto verde em combate. Reset automático em chefe novo ou chefe curado | ⬜ (B-014) |
| | Personal Best por chefe | Card "Novo recorde pessoal" no overlay | ⬜ |
| | Comparar dois jogadores | Fixar o breakdown de um e abrir o de outro, lado a lado | ⬜ |
| | Copiar resumo | Atalho que copia o resumo de dano para a área de transferência | ⬜ |
| **Overlay** | Sempre no topo sem roubar foco | | ✅ (OSD, T8) |
| | Travar / click-through | Cadeado no cabeçalho; travado, os cliques atravessam | ✅ (falta validação do usuário) |
| | Mover/redimensionar, posição salva | Segurar Alt destrava; posição e tamanho persistidos | ✅ Lote 1 (sem o atalho Alt) |
| | Transparência 30–100% | Ajuste em tempo real | ✅ Lote 1 (menu do botão direito) |
| | 7 temas + densidades | Abyss, Aether, Asmodian, Elyos, Legion, Prism, Relic; Compact/Micro (`OverlayAppearance`, Pro) | 🟡 (visual próprio inspirado no Elyos) |
| | Esconder fora de combate (Pro) | Some após 10 s–2 min sem combate | ⬜ |
| | Barra de procs | Buffs de proc com tempo e acúmulos; estilos Halo, Sigils, Lane, Wings, Classic | ⬜ |
| | Barra de cooldowns | Cooldowns das suas skills com redução e resets do servidor | ⬜ |
| | Floater de AP ganho | `ApGainFloaterWindow` | ⬜ |
| **Chefes e mecânicas** | Guia de chefe | Banner com mecânicas, TTS opcional (`BossGuide*`, `MechanicsAlerts`) | ✅ Lote 2 (banner; TTS deferido) |
| | Enrage / stagger | Timer de enrage, medidor de stagger (`StaggerMeter`) | 🟡 Lote 2 (enrage = chip Pro bloqueado; stagger deferido) |
| | Perigos no chão | Alerta sonoro (`gtfo.mp3`) | ⬜ |
| | Painel de mecânicas | `MechanicsPanelWindow`, `mechanics_sheets.json` | ⬜ |
| **Eventos** | Fenda Espaço-Temporal | Contagem regressiva + banner de alerta configurável | ✅ Lote 3 (livre) |
| | Cerco de Artefato / chefes do Abismo (Pro) | Banners vermelho/violeta, horários do próprio jogo | 🟡 Lote 3 (listados na janela; banners são Pro) |
| | Chefes de mundo e de campo | Timers diários e semanais (`FieldBossPanel`, `field_bosses.json`) | 🟡 Lote 3 (na agenda; timers dinâmicos deferidos) |
| | Fuso local por região | Coreia, Taiwan, Global/EU | ✅ Lote 3 (7 datacenters) |
| **Sessões** | Lutas de chefe salvas automaticamente | Por personagem: instância, data, kill. Busca, cópia e exclusão | ⬜ |
| | Histórico por chefe e entre sessões | `PerBossHistory`, `CrossSession`, `SkillRotation` | ⬜ |
| | Relatório de luta | `FightReportView`, `DamagePerTargetWindow`, `TargetDetailWindow` | ⬜ |
| **Treino** | Modo treino em boneco | Durações ∞/30s/1m/2m/3m/5m, só o seu dano, comparação de sessões (`Training`) | ⬜ |
| **PvP (beta)** | Placar PvP ao vivo | Todos os oponentes: HP, burst, dano dado e recebido, kills | ⬜ |
| | Detalhe por oponente | Crítico, costas, multi-hit, maior hit, por skill | ⬜ |
| | Rivais e sessões PvP | `PvpRivalsPanel`, `PvpSessionViewer`, death recap, boards Duel/Rift/Rift II | ⬜ |
| **Personagem** | Detalhes do jogador / inspeção de gear | Stats, equipamento, armory oficial NCSoft (`PlayerDetails`, `GearInspect`) | ⬜ |
| | Daevanion, asas, títulos, Genus | Parsers e trackers dedicados | ⬜ |
| | Calibração de stats | `StatCalibrationWindow` | ⬜ |
| | Party check | Verifica a party (`PartyCheckWindow`) | ⬜ |
| **Pets** | Atlas de pets e farming | Mapas, ícones, almas, níveis, sessão de farm (`PetAtlasWindow`, `FarmingPanel`) | ⬜ |
| **Conta/rotina** | Checklist diário/semanal | Por personagem, reset por servidor (`Checklist`) | ⬜ |
| | Roster de personagens | Carteira, tickets de conteúdo, energia de loot (`LootEnergy`) | ⬜ |
| **Sistema** | Login, plano e licença | Firebase + entitlement JWT | ⬜ (ADR-004) |
| | Upload de perfil/sessões (com consentimento) | `api-profile.aionflex.gg` | ⬜ |
| | Atalhos globais | Reset, copiar, configurações, armar treino, dashboard, destravar | ⬜ (B-028) |
| | Idiomas de skills/classes | Inglês, coreano, chinês | ⬜ (dados prontos nos JSON) |
| | Bandeja do sistema | Menu do tray | ⬜ |
| | Auto-update | | ✅ (próprio: launcher + update.sh) |

## Navegação do Dashboard (rótulos de `DashboardWindow.xaml`, 5039 linhas)

* **Início:** busca global (Ctrl K), "Coming up" (próximos eventos), "Your areas" e "Upgrade to Pro".
* **Fights (lutas salvas):** lista com arquivamento, cópia como texto e exclusão. Abas Damage, Share,
  Active, Crit, Biggest hit, Deaths e Stagger. Painéis Defense e Accuracy. Damage source, Top skills e
  **Skill Rotation**. Hit composition (crit, back attack, smite, perfect). Tier breakdown.
  **Avoidance/Mitigation** (block, endure, parry, evade, resist; dano absorvido; golpes recebidos).
* **PvP:** PvP fights e Rivals.
* **Training:** runs nomeadas com duração, "Your best" e "Latest", arquivados, **comparação A/B**
  (DPS por skill, hits/min, variação, copiar comparação).
* **Mechanics:** guias por chefe e por classe, com notas do jogador.
* **Pets:** "What all your pets add" (bônus somados) e "Farm next" (o que farmar depois).
* **Roster:** personagens da conta, Kina (vinculado e negociável), Abyss Points, Odyle comprado e
  transformado, Nightmare, Ascension Trial.
* **Timers:** "On now", "Today on the clock", "Your alerts".
* **Checklist:** diário e semanal por personagem, "left in the game".
* **Logs/Captures:** pasta de logs, níveis Trace–Error, capturas gravadas e limpeza.
* **Settings:** *Layout & behaviour* (densidade das linhas, transparência, barras relativas ao 1º,
  total na cópia, cadeado, esconder fora de combate), *Theme* (tema do overlay, estilo do board PvP
  Duel/Abyss Rift/Abyss Rift II/Classic, floater de AP), *Colours & shape* (cor por classe, dourado
  ou cor única; fundo, acento e texto; raio; barra em gradiente ou sólida; fonte Default/Clean/Gaming;
  elementos visíveis), *Your windows* (proc bar Halo/Sigils/Lane/Wings, ícones, opacidade, debuffs
  no alvo; skill timers; cooldowns), *Language & region*, *Shortcuts*, *Saving fights* (auto-salvar,
  guardar wipes, arquivar antigos), *On the overlay* (alertas de Spacetime Rift, Artifact Siege,
  chefes do Abismo/Reshanta, Shugo Festival, Dimensional Invasion), *Boss mechanics* ("Get out of
  there": dano no chão; painel de chefes de campo com alerta de respawn; enrage com som; guia de
  chefe por voz ou som, em janela própria ou no overlay, tamanho, volume, velocidade, wipe-only ou
  todas as mecânicas, barras de tempo das próximas mecânicas, notas), *Character profile* (upload),
  *Account* (plano, tempo restante, e-mail, chave de licença, mover licença para outro PC, sair).

## Onde está a lógica de cada recurso (define o esforço de port)

**A. Motor pronto nos DLLs originais que o Myrkgard já carrega** (falta registrar no DI, ligar aos
eventos do parser e fazer a UI):

| Recurso | Classe(s) | Assembly |
|---|---|---|
| Lutas salvas | `SessionService` | Infrastructure.Sessions |
| Treino + comparação A/B | `TrainingSessionManager`, `TrainingComparisonEngine` | Application.Training |
| Recorde pessoal | `PersonalBestService` | Application.PersonalBest |
| Procs / buffs da party | `BuffTracker`, `PartyBuffTracker` | Application.Buffs |
| Stagger | `StaggerTracker` | Application.Stagger |
| Defesa / precisão | `DefenseTracker`, `FightAnalysisBuilder` | Application.Defense, Core.Combat |
| Fenda, cerco, Abismo | `EventSchedulerService` | Application.RiftScheduler |
| Chefes de campo | `FieldBossTimerTracker` | Application.FieldBosses |
| Guia de chefe / mecânicas / enrage | `BossGuideMonitor`, `BossGuideAnnouncer`, `MechanicAlertMonitor`, `BossEnrageTimer` | Application.BossGuides/Mechanics, Core.BossGuides |
| "Saia daí" (dano no chão) | `GroundHazardAlertPolicy` | Core.Combat |
| Cooldowns | `SkillCooldownRepository` | Application.Skills |
| Checklist | `ChecklistService` | Application.Checklist |
| Roster / carteira | `CharacterRosterStore`, `WalletTracker` | Application.Roster/Wallet |
| Pets / farm | `PetCollectionStore`, `FarmingSession` | Application.Pets |
| Inspeção de gear | `ArmoryService` | Application.Armory |
| PvP | `PvpEngine` (+ `AddPvpServices`) | Application.Pvp |

**B. Cola na UI original (AionFlex.dll, WPF), que precisa ser reescrita:** `MainViewModel`
(orquestração), `ProcBarController`, `SkillTimerController`, `CooldownController`,
`FieldBossController`, `AlertSoundController`, `BossGuideController`, `PartyCheckPanelController`,
`RosterPanelController`, `PetFarmingController`, `GearTabController`, `HotkeyBindingsController`
(todos em `AionFlex.UI.Services`) e todas as janelas.

**C. Dependem de login/licença (ADR-004 / B-045):** tudo que é Pro ou controlado por `Feature`,
upload de perfil e entitlement.


## Mapa de gating por recurso (verificado no código, 2026-12-01)

Fonte: `IsEnabled(Feature.X)` nos ViewModels e nos `*Controller.IsAvailable` de `AionFlex.UI.Services`.

| Recurso | Feature que controla | Livre? |
|---|---|---|
| Medidor de DPS, linhas da party | `PartyOverlay` (5 linhas grátis, 10 com Pro) | ✅ parcial |
| Detalhamento por skill, medidor de cura, Chefe/Todos | — | ✅ livre |
| Guia de chefe (banner) | — (só `Settings.BossGuideEnabled`) | ✅ livre |
| **Fenda Espaço-Temporal** (alerta + horários) | — | ✅ livre |
| Roster, Pets/farm, Party check, Hotkeys, Checklist (VM) | — nos controllers | ✅ livre |
| Timer de enrage, alertas de mecânica, "saia daí" | `MechanicsAlerts` | ❌ Pro |
| **Barra de procs, timers de skill, cooldowns** | `DefenseAnalytics` | ❌ Pro |
| **Floater de AP** | `PvpMode` | ❌ Pro |
| Timers de cerco/Abismo/Shugo/Invasão (página) | `PerBossHistory` | ❌ Pro |
| Banners de alerta desses eventos + chefes de campo | `EventAlerts` | ❌ Pro |
| Lutas salvas / histórico | `SessionHistory` | ❌ Pro |
| Treino e comparação A/B | `Training` | ❌ Pro |
| Defesa / precisão / rotação | `DefenseAnalytics` / `AccuracyAnalytics` / `SkillRotation` | ❌ Pro |
| Stagger | `StaggerMeter` | ❌ Pro |
| Detalhes do jogador, página de Pets | `PlayerDetails` | ❌ Pro |
| Inspeção de gear | `GearInspect` | ❌ Pro |
| Checklist (página do Dashboard) | `Checklist` | ❌ Pro |
| Temas de overlay | `OverlayAppearance` | ❌ Pro |
| PvP | `PvpMode` | ❌ Pro |

**Consequência para o plano de lotes:** o Lote 4 inteiro (procs, cooldowns, timers de skill, AP) é Pro.
O que resta de livre: Roster, Pets/farm, Party check, atalhos globais, bandeja, idioma e a casca do
Dashboard com Configurações.
