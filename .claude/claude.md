# Myrkgard Companion — documento mestre

Medidor de DPS, agenda de eventos e companion do **AION 2** (NCSoft) para **Linux e Windows**.
Nasceu como port Linux do **AionFlex**, por engenharia reversa do instalador
`AionFlex-v2.221.2-Setup.exe` (fases 0–1, histórico em `achados/`).

**Nome e arquitetura: `myrkgard-companion` / Myrkgard Companion** (atualizado em 2026-12-02).
O projeto evoluiu para um **backend 100% próprio em Clean Architecture (.NET 10)** sem nenhuma
dependência de binários `AionFlex.*` (ADR-001 substituído), e é **multiplataforma** (ADR-006):
* `backend/src/MyrkgardCompanion.{Domain,Application,Infrastructure,Probe}` + `backend/tests/MyrkgardCompanion.UnitTests`
* `frontend/MyrkgardCompanion.App` (Avalonia 12 + CommunityToolkit.Mvvm, pasta `Core/` com `Config/`, `Components/`, `Platform/` (código nativo `Linux/` e `Windows/`), `Shared/`, `Services/`; backend acoplado in-process via DI)
* **Entrega = um executável único** por sistema (frontend + backend), gerado pelo GitHub Actions (`.github/workflows/ci.yml`).
* `launcher/myrkgard-companion.c` → `bin/myrkgard-companion` (instalação Linux pelo repositório), `Directory.Build.props` e `MyrkgardCompanion.slnx`.
Catálogos JSON opcionais (`skills.json`, `mobs.json`, `pet_atlas.json`, `boss_guides.json`, `event_schedules.json`) são carregados em runtime por `GameDataPathResolver` (`MYRKGARD_DATA_DIR`, `<AppBase>/data` ou `<LocalAppData>/myrkgard-companion/data`), com fallback embutido quando ausentes.
Configuração do usuário (posição do overlay, opções, agenda) fica em `config/` ao lado do executável (`ConfigPaths`).

> **Leia este arquivo inteiro antes de qualquer tarefa.** Ele é o índice e a fonte das regras do projeto.
> Toda descoberta, decisão ou mudança de plano precisa ser registrada na pasta certa (veja a seção
> "Onde registrar cada coisa"). O objetivo é que nenhuma informação se perca entre sessões.

---

## 1. Estado atual (atualize ao fim de cada sessão)

| Item | Estado |
|---|---|
| Versão de referência | AionFlex **2.221.2** (Inno Setup 6.7.0, .NET 8.0.34 WPF self-contained) |
| SHA-256 do instalador | `ba9dbb89466a3208ff20b4bb37c4626421ebefbd31bb12779219e45763a7750d` |
| Fase | Fases 0–1 concluídas (RE + viabilidade). Backend próprio. UI em andamento (lotes). **Multiplataforma + CI entregues** (sessão #12, ADR-006). Ver `plano-acao/` |
| Extração / descompilação (histórico) | Extrator próprio `tools/inno67-extract/` (1457/1457 arquivos, SHA-256 OK). ILSpy 11.2 em `build/decompiled/` (não versionado). Usados só como referência de protocolo |
| Backend | ✅ Próprio (`backend/src/MyrkgardCompanion.*`), **75 testes xUnit verdes** + CI em Linux e Windows. Sessão #15: alinhamento de quadros corrigido (**+46% de eventos de combate** numa captura real), posição do jogador, escopo do medidor, identidade persistida e log em arquivo |
| Captura Linux | ✅ **Validada ao vivo com o AION 2** (148 eventos de dano, nickname e spawns decodificados). ⏳ Revalidar após correção de snaplen e DPS (achados/08 T6) |
| Captura Windows | ✅ **Validada ao vivo com o AION 2 real** (processo `AION2`, Npcap no Wi-Fi, DPS + nomes de jogadores + jogador local `0x3336` validados) |
| UI | 🟡 **Lotes 1, 2, 3 e 4b (parciais)**: overlay (dano/cura, Chefe/Todos, alvos, detalhamento por skill, transparência, persistência, click-through), guia de chefe + enrage, Eventos + alerta da Fenda, Painel + Configurações + bandeja + tema próprio, Pets (com marcador "você está aqui"), Lutas salvas e Treino. **Overlay só aparece com o AION 2 em foco**, com modo de apresentação configurável e layout responsivo. Próximo: atalhos globais, Roster, Party check |
| Entrega | ✅ **Binário único** por sistema (single-file). CI em `.github/workflows/ci.yml`: build/testes Linux+Windows, artefatos e Release em tag `v*`. Configuração portátil em `config/` ao lado do executável. **Log em arquivo** com retenção de 7 dias em `<LocalAppData>/myrkgard-companion/logs` |
| Instalação Linux | ✅ Launcher `bin/myrkgard-companion` (caps ambient), atalho no menu, update automático (roteiro/05). Ou o `.tar.gz` do release + `setcap` (roteiro/06) |
| Instalação Windows | ✅ `.zip` do release no GitHub (`v0.1.0` / `v0.1.1`) + Npcap (roteiro/06). Validado ao vivo com o AION 2 real |
| Decisões pendentes do usuário | Nenhuma pendente no momento (**B-045** decidido em 2026-12-02: implementar do zero como recurso próprio, sem dados/arquivos do AionFlex). ADR-004 obsoleto |

## 2. Regras do projeto (não negociáveis)

1. **Licenciamento intacto.** O AionFlex tem planos pagos (entitlement JWT em `license.aionflex.gg`,
   login Firebase, vínculo de dispositivo por HWID). O port **não contorna, não desativa e não falsifica**
   licença, entitlement, feature gate, HWID ou telemetria de consentimento. No Linux, o HWID precisa
   ser **único e estável por máquina**. Ver `achados/06-rede-backend-licenciamento.md`.
2. **Nada proprietário no git.** O instalador, os DLLs originais e o código descompilado ficam fora do
   versionamento (`build/`, `dist/`, `bin/`, `.claude/Reference/*.exe`). *Exceção:* as fontes **OFL**
   (Cinzel, Barlow Semi Condensed, Saira Condensed) em `frontend/MyrkgardCompanion.App/Assets/Fonts`, que são
   de terceiros, com licença livre e acompanhadas do texto da OFL (vai em `licenses/fonts/` junto do
   executável). O repositório e os pacotes do release guardam apenas código próprio, ferramentas e documentação.
3. **Código próprio e multiplataforma.** O backend é 100% próprio (ADR-001 substituído). Código que
   depende do sistema fica isolado (`Infrastructure/Capture`, `App/Core/Platform/{Linux,Windows}`) atrás
   de interfaces; o resto é .NET/Avalonia portável. Toda mudança precisa compilar e passar nos testes em
   Linux **e** Windows (CI). Ver ADR-006.
4. **Captura passiva somente.** O app só lê pacotes TCP (libpcap no Linux, Npcap no Windows). Nada de leitura ou escrita
   de memória do jogo, injeção ou automação. `data/memory_offsets.json` está marcado como STALE e não
   é usado pelo app. Não reative isso.
5. **Dados sensíveis.** A linha de comando do jogo (Steam/Proton) contém um token de login (`-lp:`).
   Esse token nunca entra em log, doc ou commit. O mesmo vale para tokens Firebase/JWT e HWIDs reais.
6. **Toda afirmação técnica cita a fonte**: arquivo descompilado + linha, offset no binário ou comando
   reproduzível.

## 3. Onde registrar cada coisa

| Pasta | O que vai lá | Convenção |
|---|---|---|
| `achados/` | Fatos descobertos na engenharia reversa (formato, arquitetura, protocolo, APIs) | `NN-tema.md`, índice em `00-indice.md` |
| `tech/` | Stack, decisões de arquitetura (ADRs), mapeamento Windows→Linux | `adr/ADR-NNN-titulo.md` |
| `plano-acao/` | Fases, entregáveis e critérios de saída | um arquivo por fase + `README.md` |
| `roteiro/` | Passo a passo reproduzível (comandos) para refazer cada etapa | `NN-etapa.md` |
| `backlog/` | Itens de trabalho priorizados (épicos/histórias) com status | `backlog.md` |
| `checklist/` | Listas de verificação: RE completa, atualização de versão, release | um por processo |
| `skills/` | Skills do Claude Code para tarefas recorrentes do projeto | `nome/SKILL.md` |
| `styles/` | Identidade visual extraída (cores, fontes, temas) e padrões de código | — |
| `Reference/` | Instaladores originais (somente leitura, fora do git) | `AionFlex-vX.Y.Z-Setup.exe` |

**Ao terminar uma sessão:** atualize a seção 1 deste arquivo, o status no `backlog/backlog.md` e o
log de sessões em `plano-acao/README.md`.

## 4. Layout do repositório

```
.claude/                                       documentação e histórico do projeto
Directory.Build.props                          propriedades comuns .NET 10
MyrkgardCompanion.slnx                         solução moderna (.slnx)
backend/src/MyrkgardCompanion.Domain/          núcleo puro (Entities, Enums, ValueObjects, Events, Interfaces)
backend/src/MyrkgardCompanion.Application/     serviços de aplicação (DPS/cura, ingestão, HP, chefe/enrage, eventos, pets, demo)
backend/src/MyrkgardCompanion.Infrastructure/  libpcap, protocolo TCP 13328 (varint/LZ4), repositórios JSON, localização, kisk.app
backend/src/MyrkgardCompanion.Probe/           host CLI headless (captura → parser → DPS no terminal)
backend/tests/MyrkgardCompanion.UnitTests/     testes unitários xUnit
frontend/MyrkgardCompanion.App/                UI Avalonia 12 / .NET 10 (executável único MyrkgardCompanion[.exe])
  Core/Config/                                 AppOptions, ConfigPaths (config portátil), stores JSON
  Core/Platform/                               OsdWindowSupport, OverlayPlatform, interfaces de overlay/foco
  Core/Platform/Linux/                         X11/XWayland: tipo OSD, XShape, WM_CLASS ativo
  Core/Platform/Windows/                       user32: NOACTIVATE/LAYERED/TRANSPARENT, processo em foco
  Core/{Components,Services,Shared}/           controles, serviços de UI (foco do jogo, clipboard), conversores
  ViewModels/ Views/ Styles/ Assets/           MVVM, janelas, tema Myrkgard, fontes OFL e ícones
launcher/myrkgard-companion.c                  launcher nativo Linux (caps ambient + update + exec do app) → bin/myrkgard-companion
packaging/                                     update.sh, setup-caps.sh, install-desktop.sh, steam-launch.sh (Linux)
tools/ui-snapshot/                             renderiza janelas da UI em PNG (headless) para verificação visual
tools/linux/                                   scripts de suporte Linux (grant-capture.sh)
tools/inno67-extract/                          extrator do instalador original (histórico da engenharia reversa)
.github/workflows/ci.yml                       CI: build/testes Linux+Windows, binários e Release em tag v*
dist/                                          saídas publicadas (gerado, fora do git)
```

## 5. Comandos rápidos

```bash
# 1. compilar e rodar testes unitários (sem root)
dotnet build MyrkgardCompanion.slnx -c Release
dotnet test MyrkgardCompanion.slnx -c Release
dotnet backend/src/MyrkgardCompanion.Probe/bin/Release/net10.0/MyrkgardCompanion.Probe.dll --self-test

# 2. instalação / uso diário (roteiro/05)
packaging/setup-caps.sh && packaging/install-desktop.sh    # uma vez
bin/myrkgard-companion                                     # ou pelo menu "Myrkgard Companion"

# 3. interface em desenvolvimento
dotnet run --project frontend/MyrkgardCompanion.App -c Release -- --demo   # sem jogo, sem root
bin/myrkgard-companion                                                     # ao vivo, via launcher

# 4. terminal / diagnóstico
tools/linux/grant-capture.sh probe && dist/probe/MyrkgardCompanion.Probe --events
dotnet backend/src/MyrkgardCompanion.Probe/bin/Release/net10.0/MyrkgardCompanion.Probe.dll --list-devices  # [x] = interfaces usadas

# 5. binário único (o mesmo que o CI gera) — roteiro/06
dotnet publish frontend/MyrkgardCompanion.App -c Release -r linux-x64 --self-contained true -o dist/release/linux-x64
dotnet publish frontend/MyrkgardCompanion.App -c Release -r win-x64   --self-contained true -o dist/release/win-x64

# 6. release: o GitHub Actions publica os binários ao receber uma tag
git tag v0.1.0 && git push origin v0.1.0
```

## 6. Ambientes de referência

* **Linux:** Arch Linux, KDE Plasma em **Wayland** (XWayland disponível), .NET SDK 10.0.114, libpcap 1.11.
  AION 2 roda via Steam/Proton 11.0 (AppId 3393110), processo `AION2.exe` dentro do container
  pressure-vessel, que **compartilha o namespace de rede do host**.
* **Windows:** Windows 11 (26100), .NET SDK 10.0.401, Npcap instalado. Validado: build, testes, Probe,
  seleção de interfaces, binário único, overlay (click-through, ilha do cadeado) e regra de foco com um
  processo `AION2.exe` simulado (achados/08 T19). Falta: AION 2 real.
* O servidor do jogo usa a porta remota TCP **13328**.
