# 08 — Validação no Linux

Ambiente: Arch Linux, kernel 7.3.6, .NET runtime 10.0.14 (assemblies net8 via `RollForward=Major`),
libpcap 1.11.0, SharpPcap 6.3.0. Data: 2026-11-30.

## T1 — Os assemblies de backend originais carregam no Linux ✅

`AionFlex.Linux.Probe --self-test`:
```
Runtime 10.0.14 em Arch Linux; dados em .../bin/Release/net10.0/data
PacketParserFacade ready — DPS on capture thread, features on background thread
Pipeline construído: PacketParserFacade / DpsCalculator / LinuxPcapCaptureService
Self-test OK — snapshot vazio: 0 jogadores, alvo='All Targets'
```
O DI resolve `DataRepository`, `SkillRepository`, `MobRepository`, os 8 parsers, `PacketParserFacade`
e `DpsCalculator`, com os JSON de `data/` carregados.

## T2 — Captura original no Linux sem privilégio ⚠️ (esperado)

O `NpcapCaptureService` original encontra 10 devices e falha em todos: `PermissionDenied` em
eno1/any/lo/docker0/bluetooth-monitor/nflog/nfqueue, e *"link-layer protocol filtering not
implemented"* em bluetooth0 (DLT_BLUETOOTH_HCI_H4) e dbus-*. Ele continua rodando "cego", com
0 devices ativos.

## T3 — Seleção de interfaces do `LinuxPcapCaptureService` ✅

```
[x] eno1   [ ] any   [x] lo   [ ] docker0   [ ] bluetooth0   [ ] bluetooth-monitor
[ ] nflog  [ ] nfqueue  [ ] dbus-system  [ ] dbus-session
```
Sem privilégio, mostra uma mensagem clara: *"Sem permissão: conceda CAP_NET_RAW+CAP_NET_ADMIN..."*.

## T4 — Executável nativo (apphost) publicado ✅

`dotnet publish -r linux-x64 --self-contained false -o dist/probe` gera `dist/probe/AionFlex.Linux.Probe`,
que roda o self-test. É o alvo do `setcap` (`tools/linux/grant-capture.sh`).

## T5 — Captura ao vivo com o jogo ✅ (2026-11-30 21:53, executado pelo usuário)

`tools/linux/grant-capture.sh` → `getcap`: `cap_net_admin,cap_net_raw=eip`. Execução de ~55 s em mapa aberto:

* `LinuxPcapCaptureService` abriu **eno1** (Ethernet) e **lo** (Ethernet).
* `DpsPacketParser`: `🔒 Game stream locked to device: eno1`, fluxo `13328→34816`.
* **148 eventos de dano** decodificados (actor, target, skill, dano), incluindo skills do personagem
  local (códigos 14xxxxxx), dano recebido de NPC e EVADE.
* `NICKNAME EXTRACTED (0x04 0x8d)` com PlayerID, nickname e ServerId corretos (valores não
  registrados aqui por serem dados do usuário). Também apareceram `NPC SPAWN (40 36)` com NpcId e
  `SUMMON SPAWN (35 38)`.
* Estatísticas ao parar: `recebidos=3031, retrans=2, gaps=1, gapBytes=65483, descartados=0`.

### Problemas encontrados e corrigidos

1. **Tabela de DPS vazia** (`tempo: 0,0s`). **Causa:** o parser só *emite* `DamageEventParsed`. Quem
   grava em `IDataRepository` (de onde o `DpsCalculator` lê) é o **`MainViewModel` da UI**
   (`MainViewModel.cs:3397` `OnDamageEventParsed` → `:3454` `AppendDamageEvent`, `:3458`
   `AppendHealEvent` se `HealingPolicy.IsCountedDirectHeal`). **Correção:** o probe reproduz esse
   núcleo. O self-test ganhou uma verificação sintética (6×1000 → `TotalDamage=6000`,
   `BattleTimeMs=2500`, classe inferida "Ranger" pelos códigos de skill) ✅.
   ⚠️ O handler original também aplica filtros (BossOnly fora de instância, treino, boss labels,
   nomes de mob via `_entityNpcIdMap`). O host definitivo precisa portá-los (B-014).
2. **GAP de 65.483 bytes** no stream 39459→44970, que **não é do jogo**. Causa provável: segmento
   GRO/TSO no loopback maior que o snaplen padrão do SharpPcap (65536), com o payload truncado
   gerando um falso gap. **Correção:** `Snaplen = 262144` no `LinuxPcapCaptureService`.
   ⏳ Confirmar numa nova execução.

## T6 — Revalidar T5 com as correções ⏳

Republicar remove as capabilities. O usuário roda de novo:
```bash
tools/linux/grant-capture.sh
dist/probe/AionFlex.Linux.Probe --events     # deve mostrar eventos de dano ao atacar um mob
```
**Critério de sucesso:** aparecem linhas `dmg actor=... target=... skill=...` e a tabela de DPS com o
nickname do jogador. Registrar aqui o resultado (contadores de retransmissão e gap no Stop).

## T7 — Primeiro overlay Avalonia (spike B-021, parte 1) ✅ (2026-11-30 22:02)

`src/AionFlex.Linux.App` (Avalonia **12.2.0**, .NET 10) em `--demo`, no KDE Plasma Wayland:
```
[overlay] janela=XID XDG_SESSION_TYPE=wayland transparência=Transparent topmost=True
```
* O Avalonia 12 usou **X11 via XWayland** (`XID`) por padrão, mesmo em sessão Wayland.
* A transparência por pixel foi concedida (`ActualTransparencyLevel=Transparent`) e `Topmost=True`.
* Snapshot headless (`tools/ui-snapshot`, Skia, 400×300): cabeçalho dourado, selo DEMO, tempo,
  DPS total, linhas com ícone de classe original (`data/textures/classes/*.png`), barra por classe,
  DPS, dano e participação. 4 linhas a partir do pipeline real (DataRepository → DpsCalculator).
* ⏳ Falta validar pelo usuário: (a) overlay **por cima do AION 2** em janela sem bordas;
  (b) arrastar, redimensionar e travar; (c) modo ao vivo com `tools/linux/grant-capture.sh app`.
* ❌ Ainda não implementado: **click-through** (o mouse "atravessar" o overlay). Ver B-017.

## T8 — Overlay sobre o AION 2 em tela cheia (spike B-021, parte 2) ✅ empilhamento / ⏳ interação

Situação: o AION 2 é uma janela XWayland (`WM_CLASS steam_app_3393110`, título `AION2`) com
`_NET_WM_STATE_FULLSCREEN`, e estava **ativa**. No KWin, uma janela fullscreen ativa fica na
*ActiveLayer*, **acima** de janelas "manter acima" (*AboveLayer*). Por isso só `Topmost` não basta.

Solução (`src/AionFlex.Linux.App/Services/X11OverlayInterop.cs`):
* Antes do map, `_NET_WM_WINDOW_TYPE = [_KDE_NET_WM_WINDOW_TYPE_ON_SCREEN_DISPLAY, _NET_WM_WINDOW_TYPE_NOTIFICATION]`
  (o KWin põe OSD acima de ActiveLayer e não dá foco).
* Click-through quando travado: XShape `ShapeInput` só com o retângulo do botão 🔒 (equivale ao
  `WS_EX_TRANSPARENT` + `OverlayUnlockButtonWindow` do original).
* O KWin não move janelas "especiais", então arrastar e redimensionar são feitos pelo app
  (`Position`/`Width`/`Height`). `--overlay=normal` volta ao comportamento comum.

Medição (2026-11-30 22:1x, `--demo` com o jogo aberto):
```
[overlay] janela=XID xid=0x3c00010 modo=osd ... transparência=Transparent topmost=True escala=1
_NET_WM_WINDOW_TYPE = _KDE_NET_WM_WINDOW_TYPE_ON_SCREEN_DISPLAY, _NET_WM_WINDOW_TYPE_NOTIFICATION
_NET_ACTIVE_WINDOW antes=0x6800003 (AION2) depois=0x6800003   ← não roubou foco
_NET_CLIENT_LIST_STACKING (topo): ... steam_app_3393110, AionFlexLinux   ← overlay acima do jogo
```
⏳ Validar pelo usuário: overlay visível durante o jogo, arrastar/redimensionar, travar → cliques
atravessam para o jogo, 🔒 continua clicável, e o modo ao vivo mostrando o personagem.

## T9 — Nomes ausentes no overlay ao vivo (2026-11-30 22:18) ✅ corrigido

**Sintoma (print do usuário):** linhas com IDs numéricos (15389, 37118, 41023...) em vez de nomes,
todas com o mesmo ícone de classe.

**Causa:** o parser só **emite** eventos de identidade. Quem os grava no `DataRepository` é o
`MainViewModel` (35 assinaturas, `MainViewModel.cs:2859-2922`). Sem esses handlers:
* `NicknameDiscovered` não gravava o nome do jogador (`OnNicknameDiscovered`, `:4185`);
* `NpcTemplateDiscovered` não marcava as entidades como NPC. O original registra NpcId e nome do
  mob (ou `NPC #id`) **para o `DpsCalculator` filtrar NPCs das linhas**, então os mobs viravam "jogadores";
* `SummonDetected` não registrava invocações, e o dano delas não somava ao dono.

**Correção:** `CombatIngestionService` agora porta `OnNicknameDiscovered`, `OnMobNameDiscovered`,
`OnNpcTemplateDiscovered` (identificação), `OnSummonDetected`, `EntityLifeRebaser`
(`SummonAppeared`/`NpcAppeared`/`EntityRemoved`) e `HpTracker` (`HpUpdateEventParsed`).

**Validação ao vivo (45 s, `--verbose`, log `[linhas]`):** uma linha só, a do personagem do usuário,
com nickname e classe corretos (Elementalist). NPCs filtrados, invocações somadas ao dono, nenhum erro.

**Limitação observada:** `GetLocalPlayerEntityId() = null` quando o app abre com o personagem já
logado. O `LocalPlayerDiscovered` só chega no login ou na troca de mapa (o original mostra
"⚠ Please relog character"). Sem isso, a borda dourada de "seu personagem" fica desligada. Ver B-019.

## T10 — Lote 1 (medidor completo) e dois achados de inicialização (2026-11-30 22:40)

**Achado A — repositórios de dados não eram carregados.** O app original dispara `ReloadAsync()` de cada
repositório no `App.OnStartup` (`App.xaml.cs:230-538`: skills, detalhes de skill, coeficientes, pets,
genus, asas, Daevanion, títulos, itens, mecânicas, mobs...). Sem isso, `SkillRepository.GetSkillName`
devolve o **código numérico** e `MobRepository` não resolve nomes de mob. **Correção:**
`PipelineStartup.LoadGameDataAsync` (Hosting), chamado por App, Probe e ui-snapshot (7.099 skills em ~80 ms).

**Achado B — caminhos relativos.** Os repositórios usam `Path.Combine("data", "skills.json")`, relativo
ao **diretório de trabalho**. Pelo menu ou launcher, o cwd é `$HOME`. **Correção:**
`Environment.CurrentDirectory = AppContext.BaseDirectory` na inicialização (validado rodando de `/tmp`).

**Achado C — snapshot de cura.** `HealingSnapshotBuilder.Build` (Core.Combat) agrega cada cura como
`SkillRole.Dps`, então o total fica em `PlayerStatistics.TotalDamage` e não em `HealAmount`. Só contam
curas com código em `HealingPolicy.ProvenDirectHealCodes` (ex.: 17100000 Healing Light).

**Entregue no Lote 1** (snapshots headless em demo + overlay ao vivo iniciado sem erros):
* `FreeTierFeatureGate` (IFeatureGate = plano gratuito) + linhas limitadas por `PartyOverlay` (5/10).
* Preferências persistidas em `~/.config/myrkgard/overlay.json` (posição, tamanho, trava, transparência, modo).
* Barra de alvo: ◀ ▶ (alvos conhecidos + "automático"), chip **TODOS/CHEFE** (`SetBossOnlyMode`), nome do
  mob via `GetMobName`. Em modo Chefe sem chefe, a lista fica vazia, como no original.
* Botão ✚ → medidor de cura (HPS, participação por curador).
* Clique na linha → **detalhamento por skill** (ícone real, nome, hits, crítico, DPS, dano, %, tooltip com
  faixa, média, costas, perfeito, duplo, multi-hit), ao vivo, em janela OSD ao lado do overlay.
* Menu do botão direito: modos, transparência 30–100%, zerar, travar.

## T11 — Lote 2 (guia de chefe + enrage) (2026-11-30 22:55)

Entregue (snapshot headless com encontro de exemplo + overlay ao vivo iniciado sem erros):
* **Banner de guia de chefe** sobre o overlay (livre — no original é só `Settings.BossGuideEnabled`, sem Feature):
  mecânica atual (título Cinzel + ação, vermelho se Wipe, âmbar se Esquiva) e até 3 próximas com "em Xs".
  Porta de `BossGuideMonitor` (Core/Application), `boss_guides.json` carregado (3 guias, sem erro).
* **Timer de enrage** como chip, **bloqueado "Enrage timer · Pro"** sem entitlement (gated por `MechanicsAlerts`,
  `EnrageTimerPresenter.Present(state, entitled)` — MainViewModel.cs:2345). Com Pro acende sozinho.
* Arquitetura: `BossEncounterService` (Hosting) replica as assinaturas e o loop do MainViewModel
  (BossSkillCastEventParsed→OnSkillCast, DamageEventParsed→OnDamage+OnDamageEvent, HpTracker.BossHpReset→OnBackToFull,
  EntityLifeRebaser.LifeRebased→OnLifeRebased, BossEnrageDetected→OnBossEnrage). `EntityLifeRebaser` virou
  singleton de DI (compartilhado com a ingestão). Chefe atual = alvo do `DpsCalculator`; o monitor resolve o
  NpcId e devolve `BossGuideView.Empty` quando não há guia.
* Modo demo: `DemoCombatSource.SampleEncounter` mostra um encontro de exemplo (o pipeline real fica vazio sem
  um chefe de verdade).

**Deferido dentro do Lote 2** (ambos Pro, exigem mais infraestrutura): alerta sonoro de mecânica / "saia daí"
(`MechanicAlertMonitor` + sistema de som + contexto de instância) e medidor de stagger (`StaggerTracker`).
Registrados no backlog. Precisa de validação do usuário com um chefe que tenha guia.

## T12 — Lote 3 (eventos e timers) (2026-12-01 21:54)

Entregue (snapshots headless em demo + overlay ao vivo iniciado sem erros):
* **Janela de Eventos** (livre de ver): seletor de datacenter (7 regiões, `GameRegionExtensions.All`),
  seções "ACONTECENDO AGORA" e "A SEGUIR" com nome, local, dia/hora local e contagem ("em 1h07"),
  cor por tipo (Fenda/Cerco/Abismo/Chefe de campo/Shugo/Invasão) e rodapé com o fuso do servidor.
  Abre pelo botão de calendário no cabeçalho do overlay. Janela OSD (fica sobre o jogo).
* **Chip de alerta da Fenda Espaço-Temporal** no overlay (**livre** — `UpdateRiftAlert`, MainViewModel.cs:2160,
  não tem Feature gate): "Fenda em MM:SS" e "FENDA ABERTA MM:SS", com antecedência configurável (padrão 10 min).
* `EventsService` (Hosting): porta do relógio do servidor (MainViewModel.cs:2091-2112) —
  `DataRepository.GetServerClock` → `SetLiveServerClock`; `TryTakeStableServerClock` → `SetRememberedServerClock`.
  Sem relógio, a agenda fica vazia e a janela mostra o mesmo aviso do original ("entre uma vez neste datacenter").
* Preferências novas em `~/.config/myrkgard/overlay.json`: `Region` (padrão **LA** = Global · América do Sul),
  `RiftAlertEnabled`, `RiftAlertMinutes`.
* `event_schedules.json` carregado ao vivo: **TW=14, Global=10** eventos.
* Demo: `EventsService.SeedDemoClock` fixa um relógio lembrado (offset local) para a agenda mostrar exemplos;
  ao vivo o relógio vem do jogo.

**Importante — a lista é livre, os BANNERS de alerta de cerco/Abismo são Pro** (`Feature.EventAlerts`,
MainViewModel.cs:2489). Só a Fenda é livre. Os alertas Pro ficam para o entitlement (B-045).
**Deferido:** timers dinâmicos de chefe de campo (`FieldBossTimerTracker.KnownSpawnTimes`, hoje passo `null`)
e alertas sonoros. Precisa de validação do usuário com o jogo aberto (o relógio do servidor vem do jogo).

### T12b — CORREÇÃO de licenciamento na janela de Eventos (2026-12-01)

Ao preparar o Lote 4 descobri que **eu havia liberado conteúdo Pro sem querer** no T12. Evidência no
original: a página de Timers do Dashboard fica sob `ProBlurOverlay IsLocked="{Binding IsEventsLocked}"`
(DashboardWindow.xaml:2978), com `IsEventsEnabled => IsEnabled(Feature.PerBossHistory)`
(DashboardViewModel.cs:627) e a nota *"Siege, Abyss boss and Shugo Festival timers are part of AionFlex Pro"*
(:1606). Só a **Fenda** é livre (o `UpdateRiftAlert` não tem gate).

Minha janela listava cerco, Abismo, Shugo e Invasão no plano gratuito. **Corrigido:** `EventsService`
agora filtra por `Feature.PerBossHistory` — sem Pro devolve **apenas as Fendas** (que vêm de outro caminho,
`GetUpcomingRifts`, grade de 3 em 3 h, e não do `event_schedules.json`) e marca `ProTimersLocked`, com a
janela mostrando o aviso "CERCO, ABISMO, SHUGO E INVASÃO · PRO". Validado em snapshot: lista só Fendas.

**Lição para os próximos lotes:** verificar o gate de CADA recurso antes de construir, não por lote.
Vários `IsAvailable` ficam nos *controllers* da UI (`AionFlex.UI.Services`), não no Core.
