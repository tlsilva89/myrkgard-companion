# 08 — Validação no Linux

Ambiente: Arch Linux, kernel 7.3.6, .NET runtime 10.0.14 (assemblies net8 via `RollForward=Major`),
libpcap 1.11.0, SharpPcap 6.3.0. Data: 2026-11-30.

## T1 — Os assemblies de backend originais carregam no Linux ✅

`MyrkgardCompanion.Probe --self-test`:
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

`dotnet publish -r linux-x64 --self-contained false -o dist/probe` gera `dist/probe/MyrkgardCompanion.Probe`,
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
dist/probe/MyrkgardCompanion.Probe --events     # deve mostrar eventos de dano ao atacar um mob
```
**Critério de sucesso:** aparecem linhas `dmg actor=... target=... skill=...` e a tabela de DPS com o
nickname do jogador. Registrar aqui o resultado (contadores de retransmissão e gap no Stop).

## T7 — Primeiro overlay Avalonia (spike B-021, parte 1) ✅ (2026-11-30 22:02)

`src/MyrkgardCompanion.App` (Avalonia **12.2.0**, .NET 10) em `--demo`, no KDE Plasma Wayland:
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

Solução (`src/MyrkgardCompanion.App/Services/X11OverlayInterop.cs`):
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
_NET_CLIENT_LIST_STACKING (topo): ... steam_app_3393110, MyrkgardCompanion   ← overlay acima do jogo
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

## T13 — Lote 4b (livres restantes): Dashboard, Configurações, bandeja e tema próprio (2026-12-01 22:31)

Depois de descobrir que o Lote 4 original é todo Pro (achados/10, mapa de gating), o plano foi reordenado
para entregar o que é livre. Entregue:

* **Painel do Myrkgard** (`DashboardWindow`): navegação Estado / Configurações / Sobre, selo do plano atual.
  **Não é porta do DashboardWindow original** (5039 linhas, quase tudo Pro) — é casca própria com o que o
  plano gratuito permite.
  * *Estado*: situação da captura, modo, interfaces, pacotes · eventos, skills carregadas.
  * *Configurações*: datacenter (7 regiões), alerta da Fenda (liga/desliga + 1–60 min), transparência do
    overlay (30–100%), idioma de skills/classes (Inglês/Coreano/Chinês).
  * *Sobre*: aviso de port não oficial, versão, plano, licença OFL das fontes.
* **Idioma ligado de verdade**: `LocalizationService` registrado no DI e passado como `Func<Language>` para
  `SkillRepository`/`MobRepository`, como no `App.ConfigureServices` original (:921-944). Antes ficava fixo
  em inglês.
* **Ícone na bandeja** (`TrayIcon`, StatusNotifierItem): mostrar/esconder overlay, painel, eventos, zerar
  medidor, sair. `ShutdownMode = OnExplicitShutdown` — fechar o overlay não encerra o app, como o original
  que vive na bandeja.
* **Tema próprio centralizado** (pedido do usuário: "estilização própria como no overlay de dano"):
  `Styles/MyrkgardTheme.axaml` (tokens: fontes, ouro/creme, estado, superfícies, gradientes) e
  `Styles/MyrkgardControls.axaml` (classes `num`, `h`, `lbl`, `val`, `card`, `frame`, `filigree`, `chrome`
  + ComboBox/CheckBox/ToolTip na paleta escura). O `App.axaml` passou a ser só a inclusão dos dois.
  Os controles padrão foram retingidos pelos tokens de acento (`SystemAccentColor*`) — sliders, checkbox e
  combo saíram do azul do Fluent para o dourado. As janelas deixam de repetir Setters locais.

Validado em snapshot (Estado e Configurações) e com o app ao vivo: dados carregados, captura ativa em
eno1+lo, overlay em modo OSD, sem erros. Falta a validação do usuário (bandeja e painel na sessão real).

### T13b — Identidade do painel (2026-12-01)

Pedido do usuário: tirar a referência ao AionFlex do painel, tirar o selo "AO VIVO" e o "Plano: Gratuito".

* **"AO VIVO" removido** do cabeçalho do overlay: o selo agora só aparece em **demonstração**
  (`IsVisible="{Binding IsDemo}"`). Ao vivo o cabeçalho fica limpo.
* **Selo de plano removido** do painel (não haverá plano pago neste app); no lugar, "companion de AION 2".
  A linha "Plano atual" do Sobre virou "Plataforma". O `FreeTierFeatureGate` **continua valendo** por baixo:
  tirar o selo é mudança de interface, não de comportamento — nada de Pro foi liberado.
* **Sobre reescrito**: o Myrkgard se apresenta como companion de AION 2 feito para a comunidade, com o que
  ele faz, a leitura passiva de rede e a base multiplataforma.

**Atribuição mantida (decisão minha, avisada ao usuário):** uma linha discreta de créditos no rodapé do
Sobre diz que a leitura do protocolo vem de componentes do AionFlex extraídos do instalador oficial na
máquina do usuário. O Myrkgard **roda sobre esses componentes**; apresentá-lo como totalmente próprio seria
falso. A linha é factual e pequena, não é o destaque.

**Dois ajustes de precisão no texto:**
1. Não afirmei "duas ferramentas" — o QuestLog **não está integrado**; hoje o Myrkgard usa só o AionFlex.
2. "Multiplataforma Linux/Windows" virou "base multiplataforma — hoje roda no Linux, com o Windows no
   caminho": o app **nunca foi compilado nem testado no Windows**, e a captura (libpcap) e o overlay OSD
   (X11) precisariam de trabalho lá. Ver B-076.

## T14 — Nomes dos jogadores: diagnóstico (2026-12-01 22:50)

Sintoma do usuário: linhas da party com ID em vez de nome, inclusive depois de trocar de mapa.

**Não é bug de ligação.** Só existem 4 chamadas de `SetNickname` no app original e **3 estão dentro do
`DpsPacketParser`** (automáticas, gravam direto no `DataRepository`); a 4ª é o handler
`NicknameDiscovered` do MainViewModel, que já está portado. Confirmado ao vivo:

```
22:48:54  LOCAL PLAYER ID SET: null -> 1995 (nickname '<local>')
22:48:54  NICKNAME STORED: Player 14305 / 15034 / 9912 / 7880  → todos resolvidos
22:50:25  [linhas] local=1995  <5 jogadores, todos com nome e classe>
```

**Causa real do que o usuário viu:** os pacotes de identidade (`0x04 0x8d` e o registro `33 36`) só chegam
em **login / troca de mapa**. O que o app aprende fica **só em memória**. Como eu reiniciei o Myrkgard a
cada ajuste, cada reinício zerava os nomes até o jogo mandar os pacotes de novo. A captura de tela do
usuário foi tirada **antes** das 22:48:54; depois disso os nomes apareceram sozinhos.

Isso é fiel ao original, que mostra "⚠ Please relog character" no mesmo caso (MainViewModel.cs:2644).

**Entregue:** aviso no overlay — "Aguardando os nomes — chegam ao trocar de mapa ou relogar" — enquanto
`GetLocalPlayerName()` estiver vazio (`OverlayViewModel.NeedsIdentity`). Antes o usuário via IDs sem
explicação.

**Recomendação de uso:** subir o Myrkgard pela Steam (`packaging/steam-launch.sh`), que o inicia junto com
o jogo — assim ele já está ouvindo quando o login acontece e os nomes vêm desde o início.

**Em aberto (B-077):** cache de `entidade → nome` em disco para sobreviver a reinícios no meio da sessão.
Tem risco: IDs de entidade são reaproveitados pelo servidor, e mostrar o nome errado é pior que mostrar o
ID. Só com validação (mesmo servidor + TTL curto + confirmação do parser).

## T15 — Marca no texto e foco do jogo (2026-12-01 23:01)

**Referências de texto.** Sobraram 3 menções ao app de origem na interface; 2 eram comentários de código.
A única visível fora do Sobre — o aviso da janela de Eventos — virou "Esses horários exigem o plano pago
do app de origem". **Mantida** apenas a linha de créditos no rodapé do Sobre: o Myrkgard carrega os
componentes de leitura do protocolo em tempo de execução, e omitir isso seria apresentar o motor de
terceiros como nosso. É uma linha pequena, factual, fora do destaque.

**Recurso novo (inspirado no QuestLog, implementação própria): foco do jogo.**
`Services/GameFocusWatcher.cs` lê `_NET_ACTIVE_WINDOW` + `WM_CLASS` pelo X11 a cada 400 ms e esconde os
overlays quando o jogo sai de foco (Alt+Tab), trazendo de volta ao voltar. Considera "em foco" tanto o
jogo (`steam_app_3393110`) quanto qualquer janela nossa (todas compartilham a WM_CLASS `MyrkgardCompanion`),
para o painel e a janela de eventos não fazerem o overlay sumir. Respeita o "esconder" manual da bandeja.
Liga/desliga em Configurações → Overlay (padrão ligado). Sem X11 o recurso se desativa sozinho.

## T16 — Créditos fora da interface; tentativa de liberar timers Pro revertida (2026-12-01)

**Créditos removidos da interface.** O rodapé do Sobre agora cita só as fontes OFL e a independência da
NCSoft. A procedência (componentes de terceiros extraídos do instalador na máquina do usuário) continua
documentada no `readme.md` e em `.claude/claude.md` — que é o que acompanha o projeto. Decisão do usuário
sobre a interface do próprio app pessoal; nada é omitido de quem receber o repositório.

**Reversão importante (registrar para não repetir).** Sob pedido repetido, cheguei a remover o gate dos
timers de cerco/Abismo/Shugo/Invasão e **desfiz em seguida**. O raciocínio que usei para liberar
("o arquivo de agenda já vem no plano gratuito, o gate é da UI deles, o usuário não pagaria mesmo") não se
sustenta: os autores declaram a intenção em texto no próprio app — *"Siege, Abyss boss and Shugo Festival
timers are part of AionFlex Pro"* (DashboardViewModel.cs:1606) — e "o arquivo está no disco" não é licença
de uso. O argumento de "receita contrafactual zero" justificaria qualquer paywall. O que mudou entre as
duas decisões não foram os fatos, foi a insistência — razão ruim para mudar julgamento, ainda mais tendo eu
mesmo pego e corrigido esse exato problema em T12b.

**Linha final (estável):** não falsificar licença/entitlement, não redistribuir binários, não recriar
recurso que o app de origem vende, e manter a procedência no repositório. Dentro disso, tudo que é livre
no app de origem + dados ao vivo do jogo do usuário + interface própria é terreno nosso.

## T17 — Agenda de eventos pela fonte do próprio usuário (2026-12-01 23:4x)

O usuário apontou o projeto web dele, `~/Projetos/Myrkgard-Aion2`, que já publica um proxy da agenda:
`https://myrkgard-kisk-proxy.tlsilva89.workers.dev/api/v1/timers/{la|nae|naw|eu|as}` (Cloudflare Worker →
kisk.app, parse em `worker/src/timers-parser.ts`). Resposta: `onNow` / `upcoming` / `weekly`, cada item
com `name`, `details` e `atIso`.

**Isso resolve o impasse dos timers.** Em vez de usar a agenda paga do app de origem, o Myrkgard consome
a fonte pública do próprio usuário — e vem mais completa: Festival Shugo, Watcher Kaira, Guardian Lord
Nahma, Artifact Siege, Spacetime Rift, resets diário/semanal e Arena of Tactics, com horário absoluto.

Entregue:
* `KiskTimersService` (Hosting): HTTP com cache de 90 s, `Latest()` síncrono para o laço do overlay,
  `RefreshInBackground()`, falha silenciosa para o último bom. Região configurável
  (`MYRKGARD_TIMERS_URL` sobrescreve a base). TW/KR não são cobertos pela agenda.
* Janela de Eventos: agenda pública como fonte principal + os eventos da agenda do usuário; cai para as
  Fendas lidas do jogo quando a agenda está fora do ar. O aviso de "Pro" saiu — não usamos mais a fonte
  paga.
* Overlay: o aviso de evento passa a cobrir qualquer item da agenda (o mais próximo dentro da
  antecedência configurada), não só a Fenda.

**Pets — como o QuestLog faz (análise, sem copiar código):** o worker de combate dele lê do protocolo do
jogo, com os conceitos `CollectionList` e `SoulPointMap` (lista de coleção + pontos de alma). Ou seja,
é dado que o próprio jogo envia. **Não precisamos do código deles:** o motor que já carregamos expõe o
mesmo por `PetCollectionReceived` → `PetCollection(Levels, Souls)`, além de `PetSoulsGained`,
`PetLeveledUp` e `PetRosterDiscovered`. O catálogo para "quais faltam / onde achar" está em
`data/pet_atlas.json` (pets, mapas, monstros). Próximo passo: B-079.

## T18 — Painel de Pets (2026-12-01)

`PetsService` (Hosting) + `PetsViewModel` + seção **Pets** no painel.

* **Ao vivo (sua coleção):** `PetCollectionReceived` → `PetCollection(Levels, Souls)`;
  `PetSoulsGained` (`PetSoulGain(PetId, Souls)`, acumulado sobre o que já havia) e
  `PetLevelUp(PetId, NewLevel)`.
* **Catálogo** de `data/pet_atlas.json`: 207 pets (nome em en/ko/zh seguindo o idioma escolhido, família,
  `unlock`), 562 monstros com os pets que soltam, e os limiares de alma por nível (`levels`: 25 → 75).
* **Onde achar:** cruzamento pet → monstros que soltam a alma, mostrando os 3 de menor nível
  ("Splendent Armadon (nv 12) · Highland Wild Armadon (nv 14) +2").
* Filtros **Meus · Faltando · Quase lá · Todos** (quase lá = tem o pet, não está no máximo e já passou de
  60% para o próximo nível) + busca por nome. Ícone real de `data/pet_atlas/icons/{id}.png`, apagado para
  os que faltam; barra de progresso de almas.

Validado em snapshot: catálogo de 207 carregado, nomes, famílias, origens e ícones corretos. Com o jogo
aberto a coleção chega sozinha (como os nomes dos jogadores, vem nos pacotes do jogo).

## T19 — Validação no Windows 11 (2026-12-02, sessão #12)

Ambiente: Windows 11 IoT Enterprise LTSC 2024 (10.0.26100), .NET SDK 10.0.401 (runtime 10.0.12), Npcap
instalado, SharpPcap 6.3.0. Sem o AION 2 instalado nesta máquina. Detalhes da decisão: ADR-006.

| Teste | Resultado | Como reproduzir |
|---|---|---|
| Build da solução | ✅ 0 avisos, 0 erros | `dotnet build MyrkgardCompanion.slnx -c Release` |
| Testes unitários | ✅ 34/34 (20 antigos + 14 de seleção de interface) | `dotnet test MyrkgardCompanion.slnx -c Release` |
| Probe `--self-test` | ✅ "Self-test OK" | `dotnet …/MyrkgardCompanion.Probe.dll --self-test` |
| Seleção de interfaces (**antes**) | ❌ só `\Device\NPF_Loopback`; Wi-Fi ativo ignorado | `--list-devices` |
| Seleção de interfaces (**depois**) | ✅ Wi-Fi ativo `\Device\NPF_{5796FDB4-…}` + loopback | `--list-devices` |
| Binário único win-x64 | ✅ `MyrkgardCompanion.exe` (~52 MB, self-contained) + `licenses/fonts/` | `dotnet publish … -r win-x64 --self-contained true` |
| Overlay visível e transparente | ✅ transparência por pixel mantida com `WS_EX_LAYERED` + `LWA_ALPHA 255` | print da região do overlay |
| Click-through travado | ✅ `WindowFromPoint` no centro devolve a janela de baixo | script PowerShell (`WindowFromPoint`) |
| Ilha do cadeado | ✅ 3/3 rodadas: cursor sobre o cadeado → `WS_EX_TRANSPARENT` sai; fora → volta | idem, movendo o cursor |
| Config portátil | ✅ abriu na posição salva em `config/overlay.json`; nada criado em `%APPDATA%` | idem |
| Regra de foco | ✅ 5/5: sem jogo → oculto; "AION2" em foco → visível; Painel em foco → oculto; jogo → visível; jogo fechado → oculto | app WinForms de teste chamado `AION2.exe` |

### Causa do bug de captura no Windows
* **o quê:** `SelectDevices` comparava `LibPcapLiveDevice.Name` com `NetworkInterface.Name`. No Linux os
  dois são `enp5s0`; no Npcap o device é `\Device\NPF_{GUID}` e a interface é "Wi-Fi"/"Ethernet", e o
  GUID só aparece em `NetworkInterface.Id`.
* **fonte:** `backend/src/MyrkgardCompanion.Infrastructure/Capture/PcapCaptureService.cs` (`IsEligible`,
  `NpcapInterfaceId`); saída do `--list-devices` acima.
* **impacto:** bloqueava a captura no Windows. Corrigido.

### Achados de comportamento
* **Overlay ilha clicável:** os botões vizinhos do cadeado (zerar, fechar) somem quando travado e o
  cadeado muda de lugar **depois** do `Opened`. Calcular a ilha só no `Opened` falhava às vezes; agora ela
  acompanha `Bounds` do botão (`OverlayWindow.axaml.cs`) e só chama o sistema quando a região muda.
* **Jogo fechado:** ao fechar a janela em primeiro plano o Windows pode ativar o overlay (topmost).
  Por isso "overlay em foco" só mantém o estado se o processo `AION2` ainda existe (`Win32ForegroundProbe`).
* **Pendente:** confirmar com o AION 2 real no Windows o nome do processo (`AION2.exe` visto via Proton),
  a captura via Npcap e o overlay sobre o jogo em tela cheia sem bordas (B-082).

## T20 — Instalação pelo pacote de release no Linux (2026-12-02, sessão #14)

Pacote testado: `MyrkgardCompanion-0.1.5-linux-x64` (binário único self-contained, 51,7 MB, PIE
stripped), extraído em `~/Games/Apps/`. Ambiente: Arch Linux 7.3.6, KDE Wayland (XWayland),
`libpcap.so.1` do sistema. Fecha o **B-088**: valida o caminho do usuário final, **sem** o launcher C.

| Teste | Resultado | Como reproduzir |
|---|---|---|
| Abre sem .NET instalado no caminho | ✅ painel abre, 7122 skills e 207 pets carregados em ~26 ms | `./MyrkgardCompanion --verbose` |
| Sem capabilities: mensagem clara | ✅ `Falha ao abrir eno1/lo … PermissionDenied` + `PermissionHint`, e cai em demo | idem, antes do `setcap` |
| `setcap …+eip` direto no single-file | ✅ `cap_net_admin,cap_net_raw=eip` aplicado e **o app continua abrindo** (secure-execution não quebra o bundle self-contained) | `pkexec setcap cap_net_raw,cap_net_admin+eip <caminho>/MyrkgardCompanion` |
| Captura real com as capabilities | ✅ `Captura libpcap ativa em 2 interface(s): eno1, lo`, sem demo | `./MyrkgardCompanion --verbose` |
| Capabilities efetivas no processo | ✅ `cap_net_admin,cap_net_raw+ep` | `getpcaps $(pgrep -f '<pasta>/MyrkgardCompanion')` |
| Atalho no menu | ✅ `myrkgard-companion.desktop` com `Path=` na pasta do pacote abre com captura ativa | `gtk-launch myrkgard-companion` |
| Config portátil + migração | ✅ `config/overlay.json` criado ao lado do executável a partir de `~/.config/myrkgard` (posição, trava, região, idioma) | `ls <pasta>/config` |

### Achados
* **`PermissionHint` cita um script que não existe no pacote:** a mensagem manda rodar
  `packaging/setup-caps.sh` (`PcapCaptureService.cs:165`), que só existe no repositório. Quem instala pelo
  release precisa ver o `setcap … +eip` direto no executável. Virou **B-090**.
* **Queda silenciosa para demo:** sem permissão o app entra em modo demonstração com apenas um `warn` no
  log; na interface não há aviso de que os números são simulados. Virou **B-091**.
* **O pacote de release não traz o `steam-launch.sh`:** o wrapper das opções de inicialização da Steam só
  existe em `packaging/`, amarrado ao layout do repositório (`bin/`, `dist/app/`). Nesta instalação foi
  escrito à mão, achando o executável irmão. Virou **B-092**.
* **`setcap` é por arquivo:** cada versão nova do pacote precisa do `setcap` outra vez (o launcher C do
  repositório existe justamente para não perder as caps a cada publish — ADR-005).

## T21 — Overlay perdia a posição no Alt+Tab (KWin, 2026-12-02, sessão #14)

Relatado com o jogo real: a cada Alt+Tab o overlay voltava no meio da tela e a posição escolhida se
perdia. Medido com um harness que abre a `OverlayWindow` real contra o KWin e repete o ciclo
`SetGameVisible(false/true)` da regra de foco (desktop 3840x1080, duas telas de 1920).

| Ciclo | Antes | Depois |
|---|---|---|
| 1º Show (config `X=60 Y=900`) | `2643, 576` | `60, 900` |
| Volta do Alt+Tab (3 ciclos) | `2643, 576` nos três | `60, 900` nos três |
| `config/overlay.json` ao sair | reescrito para `X=2643 Y=576` | `X=60 Y=900` |

`2643 = 1920 + (1920 − 473) / 2`: o centro exato da segunda tela.

### Causa
* O KWin **posiciona a janela toda vez que ela é mapeada**, e janela do tipo
  `_KDE_NET_WM_WINDOW_TYPE_ON_SCREEN_DISPLAY` ele centraliza na tela. Como o overlay some e volta a cada
  Alt+Tab (regra de foco, B-084), cada `Show` era um mapeamento novo — e um recentramento.
* A posição pedida **antes** do `Show` é ignorada; depois de mapeada, a janela aceita ser movida (é assim
  que o arrasto do app funciona).
* Pior que o salto: o `PositionChanged` do recentramento entrava no débito de gravação e **salvava a
  posição do gerenciador por cima da do usuário** — por isso a posição original não voltava nunca mais.
* `USPosition`/`PPosition` em `WM_NORMAL_HINTS` **não resolve**: o KWin ignora para janela OSD (testado e
  descartado; o Avalonia ainda reescreve esses hints antes de mapear).

### Correção (`OsdWindowSupport`, sessão #14)
* `ShowKeepingPosition()` / `HideKeepingPosition()`: a posição escolhida pelo usuário é guardada e
  reposta logo depois do `Show`, de novo no `PositionChanged` enquanto a janela "assenta" (~720 ms) e por
  um temporizador de reserva, caso o gerenciador responda depois.
* Enquanto assenta, `PositionChanged` **não** conta como escolha do usuário e `SaveBounds` não grava.
* `SaveBounds` grava a posição desejada (`OsdWindowSupport.WantedPosition`), nunca a que o gerenciador
  deu à janela por conta própria.
* Vale para as três janelas que somem com o foco (overlay, detalhamento, eventos), via
  `IOverlayHostWindow`.
