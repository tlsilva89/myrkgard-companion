# Arquitetura do Myrkgard Companion

Este documento detalha as decisões arquiteturais, o modelo de concorrência, a persistência em SQLite e a camada de interoperação nativa (Linux/Windows) do **Myrkgard Companion**.

---

## 1. Visão em Camadas (Clean Architecture)

O projeto é organizado como um **monorepo .NET 10** com fronteiras estritas de dependência. O frontend (`Avalonia 12`) consome o backend **in-process via Dependency Injection**, eliminando latência de IPC/HTTP e permitindo distribuir um **único executável self-contained** por plataforma.

```mermaid
flowchart LR
    subgraph UI["Frontend (MyrkgardCompanion.App)"]
        V["Views (AXAML)"]
        VM["ViewModels (MVVM)"]
        PLAT["Core/Platform<br/>(Linux X11 / Windows Win32)"]
    end

    subgraph APP["Application (MyrkgardCompanion.Application)"]
        SVC["Services<br/>DpsCalculator · PartyService<br/>CombatSessionManager · Training<br/>BossEncounter · Pets · Events"]
    end

    subgraph DOM["Domain (MyrkgardCompanion.Domain)"]
        MOD["Entities · Enums · ValueObjects<br/>ProtocolEvents · Interfaces"]
    end

    subgraph INFRA["Infrastructure (MyrkgardCompanion.Infrastructure)"]
        CAP["PcapCaptureService<br/>(libpcap / Npcap)"]
        PROT["GameStreamReassembler<br/>Aion2PacketParser · Decoders"]
        DB["SQLite (WAL)<br/>Fights · PBs · Training"]
        CAT["JSON Repositories & KiskTimers"]
    end

    V --> VM --> SVC
    VM --> PLAT
    SVC --> MOD
    INFRA --> MOD
    INFRA --> APP
```

### Regra de dependência
- **Domain:** zero dependências externas (somente BCL do .NET 10). Define todas as interfaces (`IPacketCaptureService`, `IPacketParser`, `ICombatDataStore`, `IDpsCalculator`, repositórios).
- **Application:** depende exclusivamente de `Domain` + `Microsoft.Extensions.Logging.Abstractions`. Contém toda a lógica de domínio e agregação.
- **Infrastructure:** implementa captura de pacotes (`SharpPcap` + `PacketDotNet`), protocolo binário (`K4os.Compression.LZ4`), SQLite (`Microsoft.Data.Sqlite` + `SQLitePCLRaw.lib.e_sqlite3`) e catálogos JSON. Registra tudo via `AddMyrkgardBackend()`.
- **Frontend (`MyrkgardCompanion.App`):** interface MVVM com `Avalonia 12` e `CommunityToolkit.Mvvm`. Os `ViewModels` nunca importam tipos de janela ou P/Invoke; toda interop nativa fica isolada em `Core/Platform/{Linux,Windows}/`.

---

## 2. Modelo de Concorrência e Threading

A captura de rede e o cálculo de estatísticas nunca bloqueiam a thread de UI:

```mermaid
flowchart TD
    T1["Thread libpcap / Npcap<br/>(OnPacketArrival callback)"]
    CH1["Channel&lt;CapturedPayload&gt;<br/>(PcapCaptureService · Unbounded)"]
    T2["Consumer Task<br/>(PayloadCaptured)"]
    CH2["Channel&lt;CapturedPayload&gt;<br/>(CombatIngestionService · SingleReader)"]
    T3["Parser + Ingestion Worker<br/>(GameStreamReassembler → Decoders → Store)"]
    T4["PeriodicTimer 500ms<br/>(OverlayViewModel.ComputeFrame)"]
    UI["Avalonia UI Thread<br/>(IUiDispatcher.Post → Apply)"]

    T1 -->|"TCP seq dedup + filtro SYN"| CH1 --> T2 --> CH2 --> T3
    T3 -->|"ConcurrentDictionary + lock fino"| T4 --> UI
```

- **Sem polling de rede:** o `PcapCaptureService` opera por eventos do driver (`OnPacketArrival`) com `snaplen = 256 KB` (evita truncamento GRO/TSO no loopback) e buffer de kernel de `64 MB`.
- **Estado thread-safe:** `CombatDataStore`, `PartyService`, `HpTrackerService` e `PlayerLocationService` usam estruturas concorrentes e snapshots imutáveis (`DpsSnapshot`, `RosterSnapshot`), garantindo leituras livres de *race conditions* a cada 500 ms.

---

## 3. Persistência Local (SQLite · WAL)

O banco local (`companion.db`) usa modo `WAL` (`PRAGMA journal_mode = WAL`) com criação idempotente de schema na inicialização (`SqliteCompanionDatabase`):

```mermaid
erDiagram
    fights {
        TEXT id PK
        TEXT started_at_utc
        INTEGER duration_ms
        TEXT target_name
        INTEGER target_npc_id
        INTEGER is_boss
        INTEGER is_demo
        INTEGER total_group_damage
        REAL group_dps
        REAL local_player_dps
        INTEGER local_player_damage
        INTEGER is_new_pb
        TEXT participants_json
    }

    personal_bests {
        TEXT target_key PK
        TEXT target_name
        INTEGER job
        REAL best_dps
        INTEGER best_damage
        INTEGER duration_ms
        TEXT achieved_at_utc
        TEXT fight_id FK
    }

    training_runs {
        TEXT id PK
        TEXT label
        TEXT started_at_utc
        INTEGER target_duration_sec
        INTEGER actual_duration_ms
        INTEGER total_damage
        REAL dps
        INTEGER total_hits
        INTEGER crit_hits
        INTEGER back_hits
        TEXT skills_json
    }

    fights ||--o{ personal_bests : "origina"
```

---

## 4. Interoperação Nativa por Plataforma

| Recurso | Linux (`Core/Platform/Linux/`) | Windows (`Core/Platform/Windows/`) |
|---|---|---|
| **Overlay sobre o jogo** | X11/XWayland com `_NET_WM_WINDOW_TYPE_NOTIFICATION` (tipo OSD no KWin, fica acima até de fullscreen) | Win32 `HWND_TOPMOST` + `WS_EX_NOACTIVATE` (jogo em modo Borderless/Janela) |
| **Modo travado (click-through)** | `XShapeCombineRectangles(ShapeInput)` mantendo uma "ilha clicável" apenas sobre o botão de cadeado | `WS_EX_TRANSPARENT` + `WS_EX_LAYERED` com `WM_NCHITTEST` seletivo no cadeado |
| **Detecção de foco do jogo** | `X11ForegroundProbe` inspecionando `_NET_ACTIVE_WINDOW` e `WM_CLASS` (`steam_app_3393110`, `aion2`) | `Win32ForegroundProbe` via `GetForegroundWindow` + nome do processo (`AION2`) |
| **Captura sem root/admin** | `CAP_NET_RAW` + `CAP_NET_ADMIN` (via `setcap` ou elevação *ambient* no launcher `bin/myrkgard-companion`) | Driver `Npcap` instalado sem restrição exclusiva a administradores |

---

## 5. Projeção do Atlas de Pets

O controle customizado `PetAtlasMapControl` converte coordenadas de mundo do AION 2 (centímetros UE5, com `+X` Leste e `+Y` Sul) para coordenadas normalizadas `(u, v) ∈ [0, 1]` sobre a textura de cada mapa:

```text
u = 0.5 + worldX / (canvasPx * 100.0)
v = 0.5 + worldY / (canvasPx * 100.0)
```

A posição do próprio jogador (`PlayerLocationService`) é combinada a partir de duas fontes passivas:
1. `PrepareEnterMap_NT` (`0x2136`) — mapa e ponto exato de chegada no login, teleporte ou troca de mapa.
2. `AbnormalAdd_NT` (`0x2A38`) — campo `rangeBase` dos efeitos lançados pelo próprio jogador, atualizando o marcador ao vivo a cada skill usada.
