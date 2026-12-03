# 05 — Captura e protocolo

## Captura (`NpcapCaptureService`, Infrastructure.PacketCapture)

* Enumera `LibPcapLiveDeviceList.Instance` e abre **todos** os devices. Modo `MaxResponsiveness`,
  read timeout de 10 ms, buffer de kernel de 64 MB via reflexão (`KernelBufferSize`).
* **Filtros BPF:**
  * loopback: `tcp` (para usuários de proxy/VPN que usam o loopback)
  * físicas: `tcp and not port 443 and not port 80 and not port 53 and not port 22`
* **Por pacote** (`ProcessCapturedPacket`):
  1. `Packet.ParsePacket(linkType, data).Extract<TcpPacket>()`.
  2. Opcional: `GameLatencyEstimator.Observe(...)`, que mede RTT por seq/ack.
  3. Um SYN sem ACK marca o par `(srcPort,dstPort)` como cliente→servidor, e os payloads desse par
     são **descartados**. Só o fluxo servidor→cliente chega ao parser (exceto se a captura começar
     com a conexão já aberta, sem ver o SYN).
  4. Dedupe por `(srcPort,dstPort)`: `nextExpectedSeq`. Um seq anterior já coberto conta como
     retransmissão e é descartado. Um seq adiante conta como GAP (log de aviso + contadores).
  5. `CapturedPayload(srcPort, dstPort, payload, deviceLabel)` vai para um `Channel` não limitado,
     com consumidor único que dispara `PayloadCaptured`.
* Watchdog: aos 180 s e depois a cada 600 s, se não chegou nenhum payload, registra um erro
  "blind capture" com as estatísticas do kernel por device (`CaptureWatchdog`).
* Também há um `RawSocketCaptureService` (raw socket do Windows, `SIO_RCVALL`), que **não está
  registrado** no DI. Pode ser ignorado.
* `PacketCaptureRecorder`, `LiveCaptureRunWriter` e `CaptureFileSlicer` gravam capturas para
  diagnóstico (`CaptureRunJson`).

### Diferenças no Linux (validadas, ver 08)

* A libpcap expõe `any`, `bluetooth0`, `bluetooth-monitor`, `nflog`, `nfqueue`, `dbus-system` e
  `dbus-session`. DBus e Bluetooth falham com *"link-layer protocol filtering not implemented"*.
* O `any` usa `DLT_LINUX_SLL` e repetiria cada pacote da NIC. Pelo dedupe de seq, a cópia viraria uma
  "retransmissão" falsa e inflaria as métricas.
* O PacketDotNet 1.4.7 entende `LinuxSll`, mas **não `LinuxSll2`**.
* **Nossa implementação** (`src/MyrkgardCompanion.Platform/Capture/LinuxPcapCaptureService.cs`) mantém
  o mesmo contrato e a mesma semântica (BPF, descarte cliente→servidor, dedupe, consumidor único).
  Ela abre só as interfaces físicas UP + `lo`, exclui pseudo-devices, docker, veth e bridges, aceita
  override via `MYRKGARD_CAPTURE_IFACES=eno1,lo` e recusa link-layers não suportados.

* **Snaplen:** o SharpPcap usa 65536 por padrão. No Linux, segmentos GRO/TSO de loopback passam disso
  e geram falsos GAPs no dedupe. O port usa 262144.
* **Ao vivo (achados/08 T5):** o parser "trava" o stream do jogo na NIC (`Game stream locked to
  device: eno1`). O fluxo servidor→cliente observado foi `13328→<porta local efêmera>`.

## Tráfego do jogo

* Servidor: porta remota **TCP 13328** (observada com `ss -tnp`, AION 2 via Proton). Também há
  conexões 443 (HTTPS, ignoradas pelo BPF) e um par em loopback 127.0.0.1 (IPC interno do cliente).
* Remontagem: `GameStreamReassembler` (inteiros *varint* em 7 bits, `GameStreamReassembler.cs:211`)
  e `FeatureStreamReassembler`.
* **Frames de túnel** (`PacketParsing.Dps/TunnelFrameUnwrapper.cs`, 822 linhas):
  * `FrameHeaderBytes=4`, `SignatureBytes=7`, `FrameMarker=0x01`, `ConnectionIdBytes=16`
  * tags: `TagFlag=1`, `TagShort=5`, `TagLong=9`; tipos: `Kind=1`, `Direction=2`, `Connection=3`,
    `Sequence=34`, `GameBytes=35`; `KindData=9`
  * Limites: 256 streams e 256 conexões rastreadas, reorder hold de 5 s, 4 MiB e 4096 frames retidos,
    8 legs por conexão.
* Compressão de payload: **LZ4** (K4os).
* `DpsPacketParser.cs` (7224 linhas) é o núcleo: identidade de entidades, eventos de dano/cura/DoT,
  multi-hit, flags especiais, direção, modificadores. Emite `DamageEvent`
  (`Core.Models/DamageEvent.cs`: Actor, Target, Damage, SkillCode, Type, MultiHit*, Flags, IsDoT,
  IsHeal, Direction, Modifier, ChainIndex...).
* Diagnóstico de protocolo: `ProtocolHealthMonitor` (assinaturas vistas), `RejectedRecordDump` e
  amostras `DecodeMiss` enviadas na telemetria.

## Conclusão para o port

Como o parsing é a parte que **mais muda a cada patch do jogo**, ele deve continuar sendo o binário
original. Atualizar o port = extrair o novo instalador (ADR-001).


## Posição do jogador e nomes das mensagens (2026-12-02, sessão #14)

Levantado para marcar "você está aqui" no mapa de pets. Duas capturas reais (`--record`, 90 s e 125 s)
mais a leitura do **registro de mensagens do QuestLog** (app oficial, Electron: `app.asar` →
`.output/electron/workers/aion-2/combat.cjs`), que traz 144 mensagens com nome, opcode e layout de
campos. Nada do código deles foi copiado: o que se usou foram **fatos de protocolo** (número do opcode
e ordem dos campos), reimplementados em `Protocol/Decoders/PositionDecoders.cs`.

### Os opcodes são little-endian
Nosso parser lê o opcode como **uint16 big-endian** (`Aion2PacketParser`), então o número que aparece
nos nossos logs é o do jogo com os bytes trocados: nosso `0x1C37` é o `14108` do jogo (`0x371C`).
Tradução dos que já usávamos e dos vizinhos observados:

| Nosso | Jogo | Mensagem |
|---|---|---|
| `0x3336` | 13875 | `MyCharAppear_NT` — jogador local (id + nome) |
| `0x2136` | 13857 | `PrepareEnterMap_NT` — **mapId + posição de chegada** |
| `0x1A37` | 14106 | `CharMoveStop_NT` |
| `0x1B37` | 14107 | `CharMoveStart_NT` |
| `0x1C37` | 14108 | `CharMoveUpdateSnapshot_NT` |
| `0x3D37` | 14141 | `CharWarpEnter_NT` |
| `0x0238` | 14338 | `SkillStart_NT` |
| `0x0438` | 14340 | `SkillEffect_NT` (o nosso decodificador de dano) |
| `0x0538` | 14341 | `SkillEffectByAbnormal_NT` |
| `0x0638` | 14342 | `SkillEnd_NT` |
| `0x0938` | 14345 | `SkillCastingStart_NT` |
| `0x2A38` | 14378 | `AbnormalAdd_NT` — **traz `rangeBase`, a posição de quem lançou** |
| `0x2B38` | 14379 | `AbnormalChange_NT` |
| `0x2C38` | 14380 | `AbnormalRemoveList_NT` |
| `0x3538` | 14389 | `TargetUpdate_NT` |
| `0x4A36` | 13898 | `CharStatsUpdate_NT` |
| `0x4236` | 13890 | `NpcDisappear_NT` |
| `0x048D` | 36100 | `CharDie_NT` (nosso `NicknameRecordDecoder` tira o nome daqui) |
| `0x008D` | 36096 | `CharPointUpdate_NT` |
| `0x338A` | 35379 | `GuildDescUpdate_NT` |

### O servidor não reenvia o movimento do próprio jogador
Medido: nas duas capturas, o id local (`MyCharAppear_NT`) **nunca** aparece nos `CharMove*` — eles só
falam das outras entidades. Faz sentido: o cliente simula o próprio personagem e é ele quem reporta a
posição ao servidor (o sentido cliente→servidor usa outro enquadramento e não é decodificável pelo
parser atual). O QuestLog resolve igual: estima a posição entre uma referência e outra.

Fontes reais da posição do jogador local, as duas implementadas:
1. `PrepareEnterMap_NT` — exata, no login, em cada teleporte e em cada troca de mapa, **com o mapId**;
2. `rangeBase` do `AbnormalAdd_NT` quando `casterKey` é o jogador — atualiza a cada efeito que ele
   aplica. Na captura de 125 s deu **73 atualizações** (~0,6/s em combate).

### Layouts (validados byte a byte contra a captura)
```text
PrepareEnterMap_NT  [int32 ticket][int32 mapId][int64 gameTime][float X][float Y][float Z][float dir]…
CharMove*           [varint key][byte flags][byte isRunning se flags&1][float X][float Y][float Z][u16 moveDir][u16 rotateDir]…
AbnormalAdd_NT      [varint key][byte quantidade] e, por efeito:
                    [byte flags][varint uid][int32 abnormalId][int64 durationMs][int64 expireTime]
                    [varint casterKey se flags&1][byte nível][int32 skillId se flags&2][byte readyToRemove]
                    [varint multiplyCasterKey se flags&4][int32 multiplyValue se flags&8]
                    [float X][float Y][float Z] se flags&16
```
Coordenadas em **centímetros** nos eixos do mundo (UE5), as mesmas do atlas de pets: a conversão para a
imagem do mapa é a já usada nos spawns, `u = 0,5 + x / (canvasPx × 100)`.

### Mapas vistos
`1110` = `World_D_A` (mundo asmodiano, bate com o atlas) e `510038` (instância, sem mapa no atlas — e por
isso sem marcador). O atlas só tem `1010`, `1110`, `20` e `22`.


### Apelidos e por que aparecem linhas `#id` (sessão #14)
`CharAppear_NT` (nosso `0x4536`) é a fonte do apelido, e o começo dela basta:
`[varint key][uint32 flags][byte descFlags][string nickname se descFlags&1][int32 pcId]`, com string =
varint de tamanho + UTF-8 (NUL final opcional). Trocamos a heurística que varria os 24 primeiros bytes
por essa leitura estruturada — nas três capturas as duas acham **exatamente os mesmos nomes**
(29, 58 e 13), então não é ganho de cobertura, é só base sólida (e abre caminho para classe/nível).

**As linhas `#1234` não são defeito de decodificação.** A identidade só chega quando a entidade
*aparece* para você; quem já estava em volta quando o app abriu nunca manda `CharAppear_NT`, e por isso
fica sem nome até a próxima troca de mapa (quando todos reaparecem). O **QuestLog tem o mesmo
comportamento**, confirmado pelo usuário. Mitigação possível, B-099.

### Party: nome + CP + GS num pacote só (ainda não implementado, B-098)
`PartyInfo_NT` (37376, nosso `0x0092`) e `PartyAddMember_NT` (37389, nosso `0x0D92`) carregam, por
membro (struct `co`):
```text
[byte flags][byte number][int32 key][u16 bornServerId][u16 currentServerId][string gameAccountId]
[int64 dbid][string nickname][int32 pcId][varint64 hp][varint64 hpMax][int32 mp…dpMax ×6]
[int64 mapKey][int32 subzoneId][float X][float Y][float Z][byte live]
[string guildName se flags&1][int32 guildEmblemId se flags&2][int32 level][int32 conquerorLevel]
[int32 equipItemLevel]  ← GS
[byte canTakeDropItem][byte login][lista rebirthSkill se flags&4]
[int64 combatPower]     ← CP
[byte networkLatencyState]
```
`PartyInfo_NT` embrulha isso em `Io`, com quatro listas opcionais (`focusTarget`, `targetMarkerList`,
`worldMarkerList`, `scanList`) antes de `members`. `PartyAddMember_NT` e `PartyReconnectMember_NT`
(37410, nosso `0x2292`) trazem **um** `co` direto, sem embrulho — é por onde começar.
Nenhuma das três apareceu nas capturas feitas até agora: elas só vêm quando o grupo se forma ou muda,
então validar exige gravar no momento de entrar na fila/grupo.


### Agenda da Fenda (conferida com o QuestLog, sessão #14)
`spacetime-rift: { times: a cada 180 min a partir de 02:00, durationMinutes: 60, entryMinutes: 10 }`.
São **duas** janelas: o evento roda por 1 h, mas o **portal de entrada fecha em 10 min**. Nós só
tínhamos a duração, e por isso o aviso contava até 1 h ("FENDA ABERTA 50:09"). Agora `RiftOccurrence`
tem `LocalEntryEnd`/`IsEntryOpen`, o aviso conta até o portal fechar e some depois — e a lista de
eventos só marca "AGORA" enquanto dá para entrar. Cadência e duração batem com o que já tínhamos.


### Alinhamento dos quadros: o campo de tamanho ocupa 4 bytes (sessão #14)
O cortador usava `tamanho do quadro = varint − 3`, fixo. O certo, conferido com o enquadramento do
QuestLog, é **`varint − (4 − bytes do varint)`**: o campo de tamanho ocupa 4 bytes no fio mesmo quando
o varint usa menos, e o valor conta esse preenchimento. Com varint de 1 byte as duas contas dão o
mesmo; com 2 ou 3 bytes a antiga cortava 1 ou 2 bytes a mais, o fluxo saía do lugar e os quadros
seguintes viravam registros com opcodes inexistentes — levando junto os pacotes legítimos que estavam
ali (foi assim que `MyCharAppear_NT` sumiu e o medidor passou a filtrar por um id morto).

Medido nas capturas reais, mesma entrada, só trocando a regra:

| Captura | Quadros | Opcodes decodificados | Eventos de combate |
|---|---|---|---|
| `tp1` antes | 23.835 | 9.984 | 3.111 |
| `tp1` depois | 33.293 | **14.179** | **4.536 (+46%)** |
| `dg1` / `luta1` | praticamente iguais | iguais | iguais |

E não é lixo: a tabela de jogadores do `tp1` continua com os **mesmos 8 nomes**, todos com mais dano
(Maids 1,16 M → 2,99 M), e o tempo de luta passou de 55,2 s para 59,9 s. O que voltou é dano que a
gente estava perdendo — ou seja, os números do medidor estavam **subestimados**.

Teto por quadro subiu de 16 KB para 64 KB, igual ao do app oficial (neutro nas medições, mas evita
descartar bundle grande).

O que o QuestLog ainda faz e nós não: exigir que o leitor consuma o corpo **exatamente** (`exact`) e,
ao ressincronizar, exigir **dois quadros válidos seguidos**. A cauda de opcodes inexistentes continua,
só que agora ela convive com o fluxo bom em vez de engolir pedaços dele.


### O jogo usa duas conexões na porta 13328 (sessão #15)
Numa captura de 10 minutos apareceram **duas** conexões vindas da porta do jogo: `13328->52350`
(401 KB, o fluxo que decodificamos) e `13328->57720` (178 KB, bytes em formato diferente — não casa com
o enquadramento varint+opcode). O parser aceita as duas por serem da porta do jogo, e a segunda vira
registro inventado: é a maior fonte da cauda de opcodes inexistentes. Investigar o que é a segunda
conexão (e provavelmente ignorá-la) fica como trabalho.

### Grupo: CP e GS (sessão #15)
Decodificadores escritos a partir do layout documentado acima: `0x0092` (PartyInfo_NT, grupo inteiro),
`0x0D92` (PartyAddMember_NT) e `0x2292` (PartyReconnectMember_NT), todos com a estrutura de membro
(`key`, apelido, classe, nível, `equipItemLevel` = GS, `combatPower` = CP). Cada membro recebido é
registrado no log, porque esses pacotes **só passam quando o grupo se forma ou muda**: três capturas de
rede (90 s, 2 min e 10 min) não os pegaram, e os nomes dos companheiros não aparecem nem nos bytes
crus — não é perda do parser, é janela de tempo. O `PartyInfo_NT` desiste quando o cabeçalho anuncia as
listas opcionais (alvo focado, marcadores, varredura), cujo layout ainda não foi conferido.
