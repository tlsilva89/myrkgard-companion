# Fase 2 — Plataforma Linux

> **Histórico (2026-12-02).** Este plano era para rodar os DLLs originais do AionFlex (seams HWID/DPAPI/
> janela via ADR-004). Com o backend 100% próprio ele deixou de valer. A fase 2 foi cumprida de outro
> jeito: plataforma Linux + Windows no código próprio, ver `tech/adr/ADR-006-multiplataforma-binario-unico.md`
> e o backlog (seção "Multiplataforma e entrega").

**Pré-requisitos:** T5 (DPS ao vivo) validado e ADR-004 decidido.

## Entregáveis
1. `MyrkgardCompanion.Platform`:
   * `Capture/LinuxPcapCaptureService` ✅ + watchdog de "blind capture" (B-006)
   * `Identity/LinuxMachineIdentity`: SHA-256 de `machine-id` + `product_uuid`, cacheado, estável (B-002)
   * `Security/SecretStore`: libsecret via DBus, com fallback AES-GCM e chave no keyring (B-003)
   * `Game/ProcGameDetector`: `/proc/*/comm`, caminho do exe sem cmdline sensível (B-004)
   * `SingleInstance`: lock + socket em `$XDG_RUNTIME_DIR` (B-008)
   * `Seams/`: patches Harmony (se ADR-004 = B), com autoverificação no startup (B-005)
2. `MyrkgardCompanion.Host`: composição DI espelhando `App.ConfigureServices`, sem UI. Inclui login
   Firebase, entitlement, consentimento (presenter de console provisório) e telemetria.
3. Testes: `tests/MyrkgardCompanion.Platform.Tests` (xUnit) para seleção de interfaces, dedupe TCP
   (pcap sintético), identidade estável e secret store.

## Critério de saída
`myrkgard-companion --headless` faz login, obtém o entitlement (plano correto) e mostra o DPS ao vivo.
O login persiste entre execuções.
