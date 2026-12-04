# Myrkgard Companion

<p align="center">
  <img src="frontend/MyrkgardCompanion.App/Assets/myrkgard.png" alt="Myrkgard Companion" width="96" />
</p>

<p align="center">
  <strong>Medidor de DPS/HPS em tempo real, inspetor de GS/CP em salas e grupos, histórico de lutas com Recordes Pessoais (PB), modo treino A/B, Atlas interativo de Pets e agenda de eventos para AION 2 — nativo no Linux e Windows.</strong>
</p>

<p align="center">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white" />
  <img alt="Avalonia UI 12" src="https://img.shields.io/badge/Avalonia_UI-12.2-8B44AC" />
  <img alt="Linux & Windows" src="https://img.shields.io/badge/Plataformas-Linux_%7C_Windows-0E7A0D" />
  <img alt="Licença MIT" src="https://img.shields.io/badge/Licen%C3%A7a-MIT-E9C46A" />
</p>

<p align="center">
  <a href="#galeria">Galeria</a> •
  <a href="#funcionalidades">Funcionalidades</a> •
  <a href="#arquitetura-do-sistema">Arquitetura</a> •
  <a href="#instalação-e-uso">Instalação</a> •
  <a href="docs/architecture.md">Docs Técnicas</a> •
  <a href="docs/protocol.md">Protocolo</a> •
  <a href="docs/troubleshooting.md">Troubleshooting</a> •
  <a href="CONTRIBUTING.md">Contribuir</a>
</p>

---

## Visão Geral e Filosofia

O **Myrkgard Companion** é um companion desktop multiplataforma escrito **100% em código próprio** (`C# / .NET 10 + Avalonia UI 12`), desenhado para oferecer a melhor experiência em **duas telas simultâneas**:

1. **Overlay no monitor do jogo:** acompanha automaticamente o foco do AION 2 (some no Alt+Tab), possui modo **travado (click-through)**, opacidade ajustável e modos inteligentes de exibição (*Sempre visível*, *Combate ou aviso*, *Somente combate*, *Somente chefe* ou *Somente avisos*).
2. **Aplicação Desktop na segunda tela:** painel completo com combate espelhado ao vivo, **Sala & Grupo (GS / CP)**, **Histórico de Lutas** em SQLite, **Treino A/B**, **Atlas Interativo de Pets** com posição ao vivo e Kibelisks, além de **Eventos & Agenda**.

> **Captura estritamente passiva:** opera exclusivamente lendo pacotes TCP pela interface de rede via `libpcap` (Linux) ou `Npcap` (Windows). **Nunca** injeta código, **nunca** lê ou altera memória do processo e **nunca** modifica arquivos do jogo.

---

## Galeria

### Overlay em Jogo — Combate (DPS + Selo CP + Boss Guide) e Sala do Party Finder (GS / CP)

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/images/overlay-combat.png" alt="Overlay em combate com DPS, selos de CP, timer de Enrage e guia de mecânicas" />
      <br /><sub><b>Overlay em combate:</b> DPS/HPS em tempo real, selo de CP/GS, enrage e alerta de mecânicas</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/images/overlay-room.png" alt="Overlay automático de sala com Gear Score, Poder de Combate e status Pronto" />
      <br /><sub><b>Overlay automático na sala:</b> GS, CP, média da sala, ícone de classe, líder (★) e status Pronto</sub>
    </td>
  </tr>
</table>

### Aplicação Desktop (Segunda Tela) — Ao Vivo + Grupo & Atlas Interativo de Pets

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/images/dashboard-live.png" alt="Dashboard desktop com card de Grupo (GS/CP) e tabela de combate espelhada" />
      <br /><sub><b>Início &amp; Ao Vivo:</b> Grupo/Sala com média de GS e CP + tabela de combate espelhada</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/images/dashboard-pets.png" alt="Atlas interativo de Pets com mapa de spawns, Kibelisks e filtros" />
      <br /><sub><b>Atlas de Pets:</b> busca, filtros de coleção, mapa interativo com zoom/pan e Kibelisk mais próximo</sub>
    </td>
  </tr>
</table>

---

## Funcionalidades

| Módulo | O que oferece |
|---|---|
| **Medidor de DPS & HPS** | Dano, cura, DPS/HPS, contribuição `%`, taxas de crítico, back attack, perfect, double, DoT e multi-hit, com atribuição automática de invocações ao dono e clique na linha para **detalhamento por skill**. |
| **Escopo Estrito de Combate** | Filtro *"Medir só as lutas das quais eu participo"* (ignora brigas de estranhos por perto na cidade/campo, inclusive no medidor de cura) e *"Listar só jogadores identificados"* (evita linhas `#1234`), além de alternância **CHEFE / TODOS** e trava em alvo (`◀` / `▶`). |
| **GS & CP em Sala, Grupo e Aliança** | Ao entrar em uma sala do **Party Finder** ou formar **Grupo (4)** / **Aliança (8+)**, exibe automaticamente classe, líder (`★`), **Pronto**, nível, **Gear Score (GS)**, **Poder de Combate (CP)** e **média do grupo** — no overlay, no dashboard e como selo opcional (`CP`, `GS`, `GS + CP` ou `Ocultar`) nas linhas de DPS. |
| **Histórico SQLite & Recordes Pessoais (PB)** | Banco local em SQLite (`WAL`) com salvamento automático ao encerrar o combate ou zerar o medidor, busca por chefe/jogador, resumo copiável para o clipboard e banner dourado de **Novo Recorde Pessoal**. |
| **Treino A/B** | Grava sessões cronometradas no boneco/chefe e compara build/rotação **A vs. B** (DPS, dano total, duração, taxas e breakdown de skills). |
| **Guia de Chefes & Timer de Enrage** | Alerta em tempo real de mecânicas atuais e próximas (com destaque para mecânicas de *wipe*) e contagem regressiva de *enrage*. |
| **Atlas de Pets & Posição ao Vivo** | Catálogo com filtros (*Todos*, *Meus*, *Faltando*, *Quase lá*), mapa interativo com zoom/pan, spawns por pet, **Kibelisks** e marcador **"Onde estou"** atualizado passivamente pelo jogo. |
| **Eventos, Fendas & Agenda** | Contagem até a abertura/fechamento do portal da **Fenda Espaço-Temporal**, fuso por datacenter (`LA`, `NA`, `NAW`, `EU`, `AS`, `KR`, `TW`), integração com timers comunitários (`kisk.app`) e agenda própria. |
| **Modo Demonstração (`--demo`)** | Combate e grupo simulados de ponta a ponta (sem jogo aberto e sem privilégios de captura). |

---

## Arquitetura do Sistema

> Aprofundamento completo (threading, schema SQLite, interop Linux X11/XWayland e Windows Win32): **[`docs/architecture.md`](docs/architecture.md)**.

### Clean Architecture (Monorepo In-Process)

```mermaid
flowchart TB
    subgraph Frontend["Frontend · Avalonia UI 12 + CommunityToolkit.Mvvm"]
        OV["OverlayWindow<br/>(DPS/HPS, Sala GS/CP, Boss Banner)"]
        DB["DashboardWindow<br/>(Segunda Tela, Lutas, Treino A/B, Atlas Pets, Agenda)"]
        BD["BreakdownWindow & EventsWindow"]
        PLAT["Core/Platform<br/>Linux (X11/XWayland OSD + XShape)<br/>Windows (Win32 WS_EX_TRANSPARENT)"]
    end

    subgraph Application["Backend · Application Layer"]
        ING["CombatIngestionService<br/>(Channel assíncrono)"]
        STORE["CombatDataStore<br/>(Entidades, Nomes, Invocações, GS/CP)"]
        DPS["DpsCalculatorService<br/>(DPS/HPS, Escopo Estrito, Skills)"]
        PARTY["PartyService<br/>(Sala Party Finder + Grupo/Aliança)"]
        SESS["CombatSessionManager &<br/>TrainingSessionService"]
        AUX["BossEncounter · HpTracker<br/>Events · Pets · PlayerLocation"]
    end

    subgraph Domain["Backend · Domain Layer (Zero dependências externas)"]
        ENT["Entities & ValueObjects"]
        EVT["ProtocolEvents"]
        INT["Interfaces"]
    end

    subgraph Infrastructure["Backend · Infrastructure Layer"]
        PCAP["PcapCaptureService<br/>(SharpPcap · libpcap / Npcap)"]
        PROTO["GameStreamReassembler + Aion2PacketParser<br/>(Varint 4B-padded, LZ4, FieldReader Bit-Packed)"]
        DEC["Decoders<br/>(Combat, Entity, Position, Party, Force, DungeonRoom)"]
        SQLITE["SQLite (WAL)<br/>Fights · PBs · Training"]
        DATA["JSON Catalogs & KiskTimers"]
    end

    Frontend --> Application
    Frontend --> Domain
    Application --> Domain
    Infrastructure --> Domain
    Infrastructure --> Application

    PCAP --> PROTO --> DEC --> ING
    ING --> STORE
    ING --> PARTY
    ING --> AUX
    STORE --> DPS
    PARTY --> STORE
    DPS --> SESS --> SQLITE
    DATA --> DPS
    DATA --> AUX
```

### Pipeline de Captura Passiva (TCP 13328)

```mermaid
sequenceDiagram
    autonumber
    participant Game as Servidor AION 2 (:13328 TCP)
    participant NIC as libpcap (Linux) / Npcap (Windows)
    participant Cap as PcapCaptureService
    participant Stream as GameStreamReassembler
    participant Parser as Aion2PacketParser
    participant App as Ingestion / Store / PartyService
    participant UI as Overlay & Dashboard (500ms)

    Game->>NIC: Segmentos TCP servidor → cliente
    NIC->>Cap: PacketCapture (snaplen 256 KB, filtro BPF)
    Note over Cap: Ignora fluxos cliente→servidor (SYN)<br/>Deduplica retransmissões por TCP Seq
    Cap->>Stream: CapturedPayload (Channel assíncrono)
    Stream->>Stream: Remonta quadros varint (actualLen = totalLen - (4 - varLen))
    alt Bloco comprimido (0xFF 0xFF + uint32 dsz)
        Stream->>Stream: Descomprime LZ4 e extrai sub-registros
    end
    Stream->>Parser: Quadros alinhados + opcode 2B
    Note over Parser: Aceita porta 13328 ou detecta túnel VPN<br/>Trava interface única (sem duplicação)
    Parser->>App: Eventos tipados (Damage, Nickname, LocalPlayer, Room, Party, Position)
    App->>UI: Snapshots imutáveis (DPS/HPS, Sala GS/CP, Mapa, Alertas)
```

### Ciclo de Vida de Sala, Grupo e Combate

```mermaid
stateDiagram-v2
    [*] --> Aguardando: App iniciado (overlay oculto no modo sob demanda)

    Aguardando --> EmSala: DungeonRoomInfo_NT (0x0297)
    EmSala --> EmSala: AddMember (0x0B97) / Ready (0x1697, 0x1597)
    EmSala --> Aguardando: Leave (0x1D97) / Kickout (0x2A97)
    EmSala --> EmGrupo: PartyInfo (0x0092) / ForceInfo (0x0296) + MapEntered (0x2136)

    Aguardando --> EmCombate: Jogador local ataca alvo (0x0438 / 0x0538)
    EmGrupo --> EmCombate: Jogador local ataca alvo (GS/CP enriquecidos)
    EmCombate --> EmCombate: Acumula dano/cura apenas nos alvos do jogador
    EmCombate --> LutaSalva: Ociosidade (12s) ou Reset manual
    LutaSalva --> Aguardando: Salva no SQLite + verifica Novo PB + limpa buffer
```

> Especificação completa do enquadramento varint, blocos LZ4, bit-packing de booleanos, tabela de opcodes e formato `.mcap`: **[`docs/protocol.md`](docs/protocol.md)**.

---

## Estrutura do Repositório

```text
myrkgard-companion/
├── MyrkgardCompanion.slnx                        # Solution (.NET 10)
├── Directory.Build.props                         # Propriedades globais (net10.0, nullable, latest)
├── LICENSE                                       # Licença MIT + avisos de terceiros
├── CONTRIBUTING.md                               # Guia de contribuição e padrões de código
├── .github/workflows/ci.yml                      # CI/CD Linux + Windows (build, testes, pacotes e Release)
├── docs/
│   ├── architecture.md                           # Camadas, threading, SQLite ER e interop nativa
│   ├── protocol.md                               # Especificação do protocolo passivo TCP 13328 e .mcap
│   ├── troubleshooting.md                        # Guia de solução de problemas (Linux/Windows/VPN/Wayland)
│   └── images/                                   # Screenshots oficiais da UI
├── backend/
│   ├── src/
│   │   ├── MyrkgardCompanion.Domain/             # Entidades, enums (JobClass, GameRegion), eventos e interfaces
│   │   ├── MyrkgardCompanion.Application/        # DPS/HPS, PartyService, sessões, treino A/B, chefes, pets, eventos
│   │   ├── MyrkgardCompanion.Infrastructure/     # PcapCaptureService, parser TCP 13328, SQLite, JSON, KiskTimers
│   │   └── MyrkgardCompanion.Probe/              # CLI headless (--self-test, --list-devices, --record, --replay)
│   └── tests/
│       └── MyrkgardCompanion.UnitTests/          # Suíte xUnit (85 testes unitários)
├── frontend/
│   └── MyrkgardCompanion.App/                    # Desktop + Overlay em Avalonia UI 12 + CommunityToolkit.Mvvm
│       ├── Assets/                               # Ícone Myrkgard, ícones de classe e fontes SIL OFL
│       ├── Core/                                 # PetAtlasMapControl, Config, Platform/{Linux,Windows}, Services
│       ├── Styles/                               # Tema visual (MyrkgardTheme.axaml e MyrkgardControls.axaml)
│       ├── ViewModels/                           # Overlay, Dashboard, Breakdown, Fights, Training, Pets, Events, Schedule
│       └── Views/                                # Janelas AXAML
├── launcher/myrkgard-companion.c                 # Launcher Linux (elevação ambient de CAP_NET_RAW/CAP_NET_ADMIN)
├── packaging/                                    # Scripts de build/instalação Linux e wrapper Steam/Proton
└── tools/                                        # ui-snapshot (renderizador Skia headless) e grant-capture.sh
```

---

## Instalação e Uso

### Download de Releases (Recomendado)

Baixe o pacote do seu sistema na página **Releases** do GitHub. Cada pacote entrega **um único executável self-contained** (sem precisar instalar o runtime .NET):

| Sistema | Pacote | Pré-requisito |
|---|---|---|
| **Windows 10/11 (x64)** | `MyrkgardCompanion-<versão>-win-x64.zip` | [Npcap](https://npcap.com) |
| **Linux (x64)** | `MyrkgardCompanion-<versão>-linux-x64.tar.gz` | `libpcap` e X11/XWayland para o overlay |

### Windows 10/11

1. Instale o **[Npcap](https://npcap.com)** mantendo **desmarcada** a opção *"Restrict Npcap driver's access to Administrators only"*.
2. Extraia o `.zip` em uma pasta com permissão de escrita (ex.: `Documentos\MyrkgardCompanion`) e abra `MyrkgardCompanion.exe`.
3. Use o AION 2 em **Janela sem bordas (Borderless)** ou **Janela**.

### Linux (Binário Único)

```bash
tar xzf MyrkgardCompanion-<versão>-linux-x64.tar.gz
cd MyrkgardCompanion-<versão>-linux-x64

# Concede permissão de captura passiva sem rodar como root (1 única vez por atualização)
sudo setcap cap_net_raw,cap_net_admin=eip ./MyrkgardCompanion

# Inicia Dashboard + Overlay
./MyrkgardCompanion
```

### Linux pelo Repositório + Steam/Proton

```bash
./packaging/update.sh           # publica dist/app/MyrkgardCompanion
./packaging/setup-caps.sh       # compila bin/myrkgard-companion e aplica CAP_NET_RAW/CAP_NET_ADMIN
./packaging/install-desktop.sh  # adiciona "Myrkgard Companion" ao menu de aplicativos
```

Para abrir e fechar o Companion automaticamente junto com o AION 2 na **Steam**, adicione às *Opções de inicialização*:

```bash
/caminho/para/myrkgard-companion/packaging/steam-launch.sh gamemoderun %command%
```

---

## Diagnóstico CLI (Probe) e Gravação `.mcap`

```bash
# Validar carga de dados + pipeline interno (sem root)
dotnet run --project backend/src/MyrkgardCompanion.Probe -c Release -- --self-test

# Listar interfaces libpcap/Npcap e quais serão capturadas ([x])
dotnet run --project backend/src/MyrkgardCompanion.Probe -c Release -- --list-devices

# Gravar payloads TCP de uma sessão real para depuração offline
./bin/myrkgard-companion --probe --events --record=/tmp/sessao.mcap

# Reproduzir um arquivo .mcap offline pelo parser (sem root e sem jogo)
dotnet run --project backend/src/MyrkgardCompanion.Probe -c Release -- --replay=/tmp/sessao.mcap --events
```

---

## Opções de Linha de Comando e Variáveis de Ambiente

### Flags (`MyrkgardCompanion`)

| Flag | Efeito |
|---|---|
| `--demo` | Executa com combate e grupo simulados (sem jogo e sem captura). |
| `--verbose` | Logs em nível `Debug` no terminal e no arquivo de log diário. |
| `--overlay-mode=normal` | Força janela comum no X11/XWayland em vez do modo `osd`. |

### Variáveis de Ambiente

| Variável | Descrição | Padrão |
|---|---|---|
| `MYRKGARD_GAME_PORT` | Porta TCP principal do servidor de jogo. | `13328` |
| `MYRKGARD_CAPTURE_IFACES` | Interfaces específicas separadas por vírgula (ex.: `eno1,tun0` ou `"Ethernet"`). | Auto-seleção |
| `MYRKGARD_CONFIG_DIR` | Pasta de configuração (`overlay.json`, `identity.json`, eventos). | `./config/` ou XDG/`%APPDATA%` |
| `MYRKGARD_DATA_DIR` | Pasta opcional de catálogos JSON do jogo (skills, mobs, pets, guias). | `~/.local/share/myrkgard-companion/data` |
| `MYRKGARD_TIMERS_URL` | URL alternativa para timers comunitários de eventos. | Proxy padrão |
| `MYRKGARD_SKIP_UPDATE` | No launcher Linux, pula o rebuild automático (`1`). | `0` |

---

## Configuração, Dados e Logs

- **Modo portátil automático:** se a pasta do executável permitir escrita, salva configurações em `./config/`; caso contrário usa `~/.config/myrkgard/` (Linux) ou `%APPDATA%\myrkgard\` (Windows).
- **SQLite e logs diários com rotação:** `~/.local/share/myrkgard-companion/` (Linux) ou `%LOCALAPPDATA%\myrkgard-companion\` (Windows).

Problemas com VPN, Wayland, Npcap ou identificação do personagem? Consulte **[`docs/troubleshooting.md`](docs/troubleshooting.md)**.

---

## Build, Testes e Releases

Requisitos: **.NET 10 SDK** (e `gcc` no Linux para o launcher).

```bash
dotnet build MyrkgardCompanion.slnx -c Release
dotnet test MyrkgardCompanion.slnx -c Release --no-build
dotnet run --project frontend/MyrkgardCompanion.App -c Release -- --demo

# Executável único self-contained (igual ao CI/Release)
dotnet publish frontend/MyrkgardCompanion.App -c Release -r linux-x64 --self-contained true -o dist/release/linux-x64
dotnet publish frontend/MyrkgardCompanion.App -c Release -r win-x64   --self-contained true -o dist/release/win-x64
```

Enviar uma tag `vX.Y.Z` dispara automaticamente o workflow [`.github/workflows/ci.yml`](.github/workflows/ci.yml), executando testes em Linux e Windows, empacotando ambos os binários com `SHA256SUMS.txt` e publicando a Release no GitHub.

---

## Privacidade e Fair Play

- **Somente leitura passiva da rede:** zero injeção, zero leitura/escrita de memória, zero automação no jogo.
- **100% local:** histórico de lutas, PBs, treinos A/B e preferências ficam apenas na sua máquina (SQLite + JSON).
- **Zero coleta de credenciais:** nunca lê a linha de comando do processo do jogo nem tokens de login.

---

## Licenças e Créditos

- **Código-fonte:** [MIT License](LICENSE) — desenvolvido por [Thiago Luciano](https://github.com/tlsilva89).
- **Fontes:** *Cinzel*, *Barlow Semi Condensed* e *Saira Condensed* sob **SIL Open Font License 1.1** (`frontend/MyrkgardCompanion.App/Assets/Fonts/`).
- **Aviso legal:** *AION 2*, nomes de classes, habilidades, monstros e ícones relacionados pertencem à **NCSOFT Corporation**. Projeto independente da comunidade, sem afiliação ou endosso da NCSOFT.
