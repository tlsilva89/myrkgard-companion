# Especificação do Protocolo Passivo (AION 2 · TCP 13328)

Este documento descreve o enquadramento binário, a compressão LZ4, o serializador com bit-packing e os opcodes decodificados pelo parser próprio do **Myrkgard Companion** (`backend/src/MyrkgardCompanion.Infrastructure/Protocol/`).

> **Escopo:** leitura 100% passiva do fluxo TCP **servidor → cliente**. Fluxos cliente → servidor são descartados imediatamente após a detecção do pacote `SYN` em `PcapCaptureService`.

---

## 1. Enquadramento de Quadros (`GameStreamReassembler`)

No fluxo TCP do AION 2 (porta padrão `13328`, configurável via `MYRKGARD_GAME_PORT`), cada quadro é prefixado por um **varint sem sinal de 7 bits** (`totalLen`) ocupando `varLen ∈ [1, 4]` bytes.

### Regra de Padding Implícito de 4 Bytes
O servidor calcula `totalLen` como se o campo de cabeçalho ocupasse sempre 4 bytes fixos, mesmo quando o varint usa menos bytes. Portanto, o comprimento real do quadro no fio é:

```text
padding   = 4 - varLen
actualLen = totalLen - padding
```

Exemplos práticos:
- `varLen = 1` (`totalLen < 128`): `actualLen = totalLen - 3` (inclui o delimitador padrão `0x06 0x00 0x36`, cujo `actualLen = 3`).
- `varLen = 2` (`128 ≤ totalLen < 16384`): `actualLen = totalLen - 2`.
- `varLen = 3` (`totalLen ≥ 16384`): `actualLen = totalLen - 1`.

```text
+-------------------+--------+--------+-------------------------+
| varint (1..4 B)   |  opHi  |  opLo  |       body (...)        |
+-------------------+--------+--------+-------------------------+
|<------------------ actualLen = totalLen - (4 - varLen) ------>|
```

> **Convenção de Opcodes no parser:** os 2 bytes de opcode imediatamente após o varint são lidos em **Big-Endian** (`BinaryPrimitives.ReadUInt16BigEndian`) como chave do dicionário `_decoders`. O valor em Little-Endian equivalente corresponde aos bytes invertidos (`0x0297` BE ⇔ `0x9702` LE = `38658`).

---

## 2. Blocos Comprimidos em LZ4 (`0xFF 0xFF`)

Quando os 2 bytes após o varint são `0xFF 0xFF`, o quadro representa um lote comprimido em **LZ4**:

```text
+-------------------+------+------+------------------+------------------------+
| varint (1..4 B)   | 0xFF | 0xFF | uint32 LE (dsz)  |   LZ4 compressed ...   |
+-------------------+------+------+------------------+------------------------+
                                                      |<-- compLen bytes ---->|
```

Após descomprimir exatamente `dsz` bytes com `LZ4Codec.Decode`, o buffer resultante contém uma sequência contígua de registros no mesmo formato varint da seção 1, que são extraídos e despachados individualmente.

---

## 3. Serialização Binária e Bit-Packing de Booleanos (`FieldReader`)

Os tipos estruturais usados em pacotes de sala, grupo, aliança e spawn de personagem seguem a seguinte convenção em Little-Endian:

| Tipo | Representação no fio |
|---|---|
| `U8` / `U16` / `I32` / `I64` / `F32` | Inteiros e floats Little-Endian de 1, 2, 4 ou 8 bytes |
| `Varint` / `Varint64` | Base-128 (7 bits por byte, MSB `0x80` = continuação) |
| `Text` | `Varint(byteLength)` + bytes UTF-8 (NUL `\0` final opcional) |
| `List<T>` | `Varint(count)` + `count` elementos `T` |
| `Map<K,V>` | `Varint(count)` + `count` pares `(K, V)` |
| **`Bool`** | **Bit-packing global no pacote (ver abaixo)** |

### Como funciona o Bit-Packing de `Bool`
A **primeira** chamada de `Bool()` em um pacote aloca **1 byte** na posição atual do cursor (`_bitBytePos = _pos++`) e lê o bit `0`. As próximas 7 chamadas de `Bool()` **dentro do mesmo pacote** — mesmo havendo inteiros, strings ou elementos de lista lidos no meio — consomem os bits `1..7` **daquele mesmo byte reservado anteriormente**. Somente na 9ª chamada de `Bool()` um novo byte é consumido do fluxo.

```text
Exemplo em DungeonRoomInfo_NT (0x0297):
  public (campo do cabeçalho)   → byte B0, bit 0
  members[0].ready              → byte B0, bit 1  (não avança _pos!)
  members[0].login              → byte B0, bit 2  (não avança _pos!)
  members[1].ready              → byte B0, bit 3  (não avança _pos!)
  ...
  9º bool do pacote             → aloca novo byte B1, bit 0
```

---

## 4. Tabela de Opcodes Suportados

### Combate
| Opcode (BE) | Decodificador | Função |
|---|---|---|
| `0x0438` | `DamageRecordDecoder` | Dano direto / cura direta, flags (`Critical`, `BackAttack`, `Parry`, `Block`, `Perfect`, `Double`), multi-hit e deduplicação por `(actor, target, skill, counter, damage)` em janela de 400 ms |
| `0x0538` | `DotRecordDecoder` | Ticks de dano/cura contínuo (`DoT` / `HoT`) |
| `0x0938` | `SkillCastRecordDecoder` | Conjuração de skill (usado pelo guia de mecânicas de chefe) |
| `0x3D38` | `BatchContainerDecoder` | Container com múltiplos sub-registros embutidos (recursão limitada a profundidade 3) |

### Entidades, Identidade e Posição
| Opcode (BE) | Decodificador | Função |
|---|---|---|
| `0x3336` | `LocalPlayerRecordDecoder` | `MyCharAppear_NT` — `EntityId`, apelido e `equipItemLevel` (GS) do jogador local (suporta todas as combinações de `detailFlags`, incluindo `overrideRace` em instâncias cross-server) |
| `0x4536` | `CharAppearRecordDecoder` | `CharAppear_NT` — apelido confirmado de jogadores no campo de visão |
| `0x4436`, `0x048D` | `PlayerInfoRecordDecoder`, `NicknameRecordDecoder` | Descoberta adicional de apelidos confirmados |
| `0x4036`, `0x4136` | `NpcSpawnRecordDecoder` | Associação `EntityId → NpcTemplateId` |
| `0x4236` | `EntityRemovalRecordDecoder` | Remoção/despawn de entidade |
| `0x3538` | `SummonSpawnRecordDecoder` | Vínculo `SummonId → OwnerId` para atribuir dano de invocações ao dono |
| `0x008D` | `HpUpdateRecordDecoder` | Atualização de HP atual |
| `0x2136` | `EnterMapRecordDecoder` | `PrepareEnterMap_NT` — `MapId` e coordenadas `(X, Y, Z)` de entrada |
| `0x2A38` | `AbnormalPositionRecordDecoder` | `AbnormalAdd_NT` — posição `(X, Y, Z)` de quem lançou a skill via `rangeBase` |
| `0x1A37`–`0x1C37` | `CharMoveRecordDecoder` | Movimentação de entidades vizinhas |

### Sala (Party Finder), Grupo (Party) e Aliança (Force)
| Opcode (BE) | Decodificador | Função |
|---|---|---|
| `0x0297` | `DungeonRoomInfoRecordDecoder` | Snapshot completo da sala: `RoomId`, `Title`, `LeaderDbid`, lista de membros (`GS`, `CP`, `pcId`, `level`, `ready`) filtrando slots vazios (`dbid == 0`) |
| `0x0B97` | `DungeonRoomAddMemberRecordDecoder` | Novo membro entrou na sala |
| `0x1597`, `0x1697` | `DungeonRoomReadyResult/ReadyRecordDecoder` | Confirmação de status **Pronto** (local e de outros membros) |
| `0x1D97`, `0x2A97` | `DungeonRoomLeaveResult/KickoutRecordDecoder` | Saída ou expulsão da sala |
| `0x0092` | `PartyInfoRecordDecoder` | Snapshot do grupo (com suporte completo às listas opcionais `focusTarget`, `targetMarkerList`, `worldMarkerList`, `scanList`) |
| `0x0D92`, `0x2292` | `PartyMemberRecordDecoder` | Entrada ou reconexão de membro no grupo |
| `0x1C92`, `0x2C96` | `PartyMemberStatusRecordDecoder` | Atualização de `GS`, `CP`, nível e legião em grupo ou aliança |
| `0x1192` | `PartyLeaderRecordDecoder` | Troca de líder do grupo |
| `0x1392`, `0x1992`, `0x1F92`, `0x1F93` | `PartyLeave*RecordDecoder` | Saída, expulsão ou dissolução do grupo |
| `0x0296`, `0x0A96`, `0x1B96`, `0x1D96`, `0x1E96`, `0x2296`, `0x0C96`, `0x1A96`, `0x2E96` | `Force*RecordDecoder` | Composição completa e atualizações de alianças/raids (8+ jogadores) |

### Mapeamento de Classe por `pcId`
Nos pacotes de sala, grupo e aliança, os valores `1..4` são reservados e cada classe jogável ocupa um bloco de 4 valores (raça × gênero) a partir de `5` (`(pcId - 5) / 4`):

| Faixa `pcId` | Classe (`JobClass`) |
|---|---|
| `5..8` | Gladiator |
| `9..12` | Templar |
| `13..16` | Ranger |
| `17..20` | Assassin |
| `21..24` | Spiritmaster |
| `25..28` | Sorcerer |
| `29..32` | Cleric |
| `33..36` | Chanter |
| `37..40` | Fighter |

---

## 5. Formato de Captura Offline `.mcap` (`CaptureRecorder`)

Para depuração e testes de regressão offline sem depender do jogo aberto nem de privilégios de captura, o Probe grava payloads TCP no formato binário compacto `.mcap`:

```text
Cabeçalho do arquivo (6 bytes):
  [4B] Magic   = "MCAP" (ASCII)
  [2B] Version = 1 (uint16 LE)

Registros repetidos até EOF:
  [8B] TimestampMs     (int64 LE, Unix epoch ms)
  [2B] SourcePort      (uint16 LE)
  [2B] DestinationPort (uint16 LE)
  [4B] PayloadLength   (int32 LE)
  [NB] PayloadBytes    (bytes crus do segmento TCP)
```
