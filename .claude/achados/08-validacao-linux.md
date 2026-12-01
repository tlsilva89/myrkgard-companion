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
