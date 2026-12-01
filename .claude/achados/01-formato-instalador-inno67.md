# 01 — Formato do instalador (Inno Setup 6.7.0)

**Arquivo:** `.claude/Reference/AionFlex-v2.221.2-Setup.exe`, 109.451.488 bytes, PE32 i386 GUI, 11 seções.
**SHA-256:** `ba9dbb89466a3208ff20b4bb37c4626421ebefbd31bb12779219e45763a7750d`
**Implementação:** `tools/inno67-extract/inno67_extract.py`
**Fonte de verdade das structs:** `jrsoftware/issrc` na tag `is-6_7_0`, `Projects/Src/Shared.Struct.pas`
(clone esparso em `$SCRATCH/tools/issrc`).

## Identificação

| Assinatura | Offset | Observação |
|---|---|---|
| `Inno Setup Setup Data (6.7.0)` | 0xB530C (no stub) e **0x66EF307** (Offset0) | SetupID de 64 bytes |
| `Inno Setup Messages (6.5.0) (u)` | 0xB534C | |
| `rDlPtS\xCD\xE6\xD7\x7B\x0B\x2A` | **0x107A38** | Offset table do SetupLdr |
| `zlb\x1A` | **0x108A00** (Offset1) | Primeiro chunk de dados |

## Por que o innoextract não funciona

O innoextract 1.9 e o master (commit `6e9e34e`, de fev/2025) reconhecem até `6.4.0.1`
(`src/setup/version.cpp:188`). A partir da 6.5, o formato mudou:

1. A offset table passou para a **versão 2**, com campos Int64.
2. Entrou o **`TSetupEncryptionHeader`** (com CRC) entre o SetupID e o primeiro bloco.
3. O `StoredSize` do bloco comprimido passou para **Int64**.
4. O `TSetupFileLocationEntry` ganhou campos Int64 e flags novas.
5. O header (setup-0) agora fica **no fim** do arquivo (Offset0 > Offset1).

## Offset table (v2) em 0x107A38

```
+0x00  12 bytes  ID "rDlPtS" CD E6 D7 7B 0B 2A
+0x0C  u32       Version = 2
+0x10  i64       TotalSize       = 0x0685EB85
+0x18  i64       OffsetEXE       = 0x0671B3A4  (setup.e32 comprimido)
+0x20  u32       UncompressedSizeEXE = 0x0045C558
+0x24  u32       CRCEXE          = 0x13EB5941
+0x28  i64       Offset0         = 0x066EF307  (header / setup-0)
+0x30  i64       Offset1         = 0x00108A00  (dados / setup-1)
+0x38  u32       reservado
+0x3C  u32       TableCRC = CRC32(bytes 0x00..0x3B) = 0xDC4FCD7A ✔
```

## Setup-0 em Offset0 (0x66EF307)

```
+0     64 bytes  SetupID "Inno Setup Setup Data (6.7.0)" + zeros
+64    u32       CRC32 do registro seguinte (49 bytes) ✔
+68    49 bytes  TSetupEncryptionHeader (packed):
                   u8   EncryptionUse   (0=euNone ← este instalador; 1=euFiles; 2=euFull)
                   16   KDFSalt
                   i32  KDFIterations   (=220000)
                   24   BaseNonce {i64 RandomXorStartOffset; i32 FirstSlice; i32[3] Remaining}
                   i32  PasswordTest
+117   bloco comprimido #1  → header principal (593.347 bytes descomprimidos)
       bloco comprimido #2  → TSetupFileLocationEntry[] (129.673 bytes = 1457 × 89)
```

### Bloco comprimido (TCompressedBlockReader, 6.5+)

```
u32  CRC32(dos 9 bytes seguintes)
i64  StoredSize   (inclui os CRCs dos sub-blocos)
u8   Compressed   (1 = LZMA1)
repetir: u32 CRC32 + até 4096 bytes de dados
```

O payload concatenado é um **LZMA1 raw**: 1 byte de props (lc/lp/pb) + u32 dict_size + stream.
Em Python: `lzma.LZMADecompressor(FORMAT_RAW, filters=[{id: FILTER_LZMA1, ...}])`.

## Serialização das entradas (header principal)

* `String` (Delphi Unicode): `i32 nBytes` + UTF-16LE. `AnsiString`: `i32 n` + bytes.
* Para cada registro, primeiro vêm as N strings e as M AnsiStrings, depois os campos fixos do record packed.
* `TSetupFileEntry` (6.7): 15 Strings, 1 AnsiString (`ISSigAllowedKeys`), `Hash[32]`, `Typ:u8`,
  `MinVersion[10]`, `OnlyBelowVersion[10]`, `LocationEntry:i32`, `Attribs:i32`, `ExternalSize:i64`,
  `PermissionsEntry:i16`, `Options: set de 8 bytes` (57 flags com padding), `FileType:u8`.
* O extrator localiza os `TSetupFileEntry` por varredura (SourceFilename vazio + DestName que começa
  com `{`) e os valida pelo intervalo de `LocationEntry`. Resultado: 1457 entradas, sem colisão.
  *Melhoria futura:* fazer o parse sequencial completo do `TSetupHeader` (backlog B-012).

## TSetupFileLocationEntry (89 bytes, packed)

```
i32 FirstSlice, i32 LastSlice
i64 StartOffset        (relativo a Offset1; aponta para "zlb\x1A")
i64 ChunkSuboffset     (offset do arquivo dentro do chunk descomprimido)
i64 OriginalSize
i64 ChunkCompressedSize
u8[32] SHA256Sum       (do arquivo original, depois de desfeito o filtro)
u64 TimeStamp (FILETIME)
u32 FileVersionMS, u32 FileVersionLS
u8  Flags: bit0 VersionInfoValid, bit1 TimeStampInUTC, bit2 CallInstructionOptimized,
           bit3 ChunkEncrypted, bit4 ChunkCompressed
```

## Chunks de dados

* `zlb\x1A` + payload **LZMA2 raw**: 1 byte de dicionário (0x16 → 8 MiB) + stream LZMA2
  (o primeiro controle é 0xE2). Compressão sólida: vários arquivos por chunk.
* Arquivos com flag `CallInstructionOptimized` (EXE/DLL) passam pelo filtro de CALL/JMP do Inno 5.3.9+:
  para cada `E8/E9` que não cruza um bloco de 64 KiB e cujo byte alto do endereço é 00 ou FF, o
  endereço relativo de 24 bits é convertido de volta (`rel - (offset+5)`) e o byte alto é invertido
  quando o bit 23 está ligado. É um port de `innoextract/src/stream/exefilter.hpp`
  (`inno_exe_decoder_5200(flip_high_byte=true)`).

## Resultado

```
SetupID: Inno Setup Setup Data (6.7.0)
location entries: 1457  file entries: 1457
compressão de chunks: lzma2
OK: 1457  falhas de hash: 0     (≈3 s)
```

O `_manifest.txt` (tamanho, SHA-256 e destino) e o `_setup0_header.bin` (header descomprimido) ficam
gravados em `build/extracted/`.
