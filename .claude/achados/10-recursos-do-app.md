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
| | Modo Chefe / Todos os alvos | Alterna dano só no chefe ou em tudo; setas para trocar de alvo | ⬜ (B-018) |
| | Breakdown por skill | Clique na linha: dano, hits, crítico e % por skill (`BreakdownWindow`) | ⬜ |
| | Medidor de cura | Botão ✚: healers por cura/s, breakdown por skill | ⬜ |
| | Dano recebido / defesa / precisão | `DamageTaken`, `DefenseAnalytics`, `AccuracyAnalytics` (Pro) | ⬜ |
| | Detecção de combate e wipe | Ponto verde em combate. Reset automático em chefe novo ou chefe curado | ⬜ (B-014) |
| | Personal Best por chefe | Card "Novo recorde pessoal" no overlay | ⬜ |
| | Comparar dois jogadores | Fixar o breakdown de um e abrir o de outro, lado a lado | ⬜ |
| | Copiar resumo | Atalho que copia o resumo de dano para a área de transferência | ⬜ |
| **Overlay** | Sempre no topo sem roubar foco | | ✅ (OSD, T8) |
| | Travar / click-through | Cadeado no cabeçalho; travado, os cliques atravessam | ✅ (falta validação do usuário) |
| | Mover/redimensionar, posição salva | Segurar Alt destrava; posição e tamanho persistidos | 🟡 (move/resize sim, persistir não: B-016) |
| | Transparência 30–100% | Ajuste em tempo real | ⬜ |
| | 7 temas + densidades | Abyss, Aether, Asmodian, Elyos, Legion, Prism, Relic; Compact/Micro (`OverlayAppearance`, Pro) | 🟡 (visual próprio inspirado no Elyos) |
| | Esconder fora de combate (Pro) | Some após 10 s–2 min sem combate | ⬜ |
| | Barra de procs | Buffs de proc com tempo e acúmulos; estilos Halo, Sigils, Lane, Wings, Classic | ⬜ |
| | Barra de cooldowns | Cooldowns das suas skills com redução e resets do servidor | ⬜ |
| | Floater de AP ganho | `ApGainFloaterWindow` | ⬜ |
| **Chefes e mecânicas** | Guia de chefe | Banner com mecânicas, TTS opcional (`BossGuide*`, `MechanicsAlerts`) | ⬜ |
| | Enrage / stagger | Timer de enrage, medidor de stagger (`StaggerMeter`) | ⬜ |
| | Perigos no chão | Alerta sonoro (`gtfo.mp3`) | ⬜ |
| | Painel de mecânicas | `MechanicsPanelWindow`, `mechanics_sheets.json` | ⬜ |
| **Eventos** | Fenda Espaço-Temporal | Contagem regressiva + banner de alerta configurável | ⬜ |
| | Cerco de Artefato / chefes do Abismo (Pro) | Banners vermelho/violeta, horários do próprio jogo | ⬜ |
| | Chefes de mundo e de campo | Timers diários e semanais (`FieldBossPanel`, `field_bosses.json`) | ⬜ |
| | Fuso local por região | Coreia, Taiwan, Global/EU | ⬜ |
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
