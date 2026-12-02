# ADR-003 — Serviço de captura próprio para Linux

**Status:** Aceito e implementado (2026-11-30) · hoje `backend/src/MyrkgardCompanion.Infrastructure/Capture/PcapCaptureService.cs` (renomeado e estendido para Npcap/Windows em 2026-12-02, ADR-006)

## Contexto
O `NpcapCaptureService` original é `sealed`, abre todos os devices libpcap e quebra no Linux
(achados/05, 08 T2): pseudo-devices, `any` duplicando pacotes e link-layers sem suporte.

## Decisão
Escrevemos um `IPacketCaptureService` próprio, registrado no DI no lugar do original, com a
**mesma semântica** (BPF, descarte cliente→servidor por SYN, dedupe por seq, consumidor único,
estatísticas) e uma política de interfaces Linux (físicas UP + lo, sem pseudo-devices, override por
`MYRKGARD_CAPTURE_IFACES`). Privilégio: `CAP_NET_RAW,CAP_NET_ADMIN` via `setcap` **no executável do
port**, nunca no `dotnet` do sistema e nunca rodando como root.

## Consequências
* ✅ Sem duplicação e sem ruído de erros. Mensagem de permissão clara.
* ⚠️ Divergência de semântica é um risco: se o fabricante mudar a lógica de captura (ex.: dedupe),
  precisamos acompanhar. Item no checklist de atualização: diff de `NpcapCaptureService.cs`.
* Pendente: watchdog "blind capture" equivalente (backlog B-006).
