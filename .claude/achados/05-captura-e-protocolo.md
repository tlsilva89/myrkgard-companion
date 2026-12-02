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
