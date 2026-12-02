# Myrkgard Companion — documento mestre

Port Linux nativo do **AionFlex** (medidor de DPS e companion do **AION 2**, da NCSoft), feito por
engenharia reversa do instalador Windows `AionFlex-v2.221.2-Setup.exe`. O fabricante não publica
uma versão para Linux.

**Nome e arquitetura: `myrkgard-companion` / Myrkgard Companion** (atualizado em 2026-12-02).
O projeto evoluiu para um **backend 100% próprio em Clean Architecture (.NET 10)** sem nenhuma
dependência de binários `AionFlex.*`:
* `backend/src/MyrkgardCompanion.{Domain,Application,Infrastructure,Probe}` + `backend/tests/MyrkgardCompanion.UnitTests`
* `frontend/MyrkgardCompanion.App` (Avalonia 12 + CommunityToolkit.Mvvm, pasta `Core/` centralizando `Config/`, `Components/`, `Layout/`, `Shared/`, `Models/`, `Services/`, acoplado in-process via DI)
* `launcher/myrkgard-companion.c` → `bin/myrkgard-companion`, `Directory.Build.props` e `MyrkgardCompanion.slnx`.
Catálogos JSON opcionais (`skills.json`, `mobs.json`, `pet_atlas.json`, `boss_guides.json`, `event_schedules.json`) são carregados em runtime por `GameDataPathResolver` (`MYRKGARD_DATA_DIR`, `<AppBase>/data` ou `~/.local/share/myrkgard-companion/data`), com fallback embutido quando ausentes.

> **Leia este arquivo inteiro antes de qualquer tarefa.** Ele é o índice e a fonte das regras do projeto.
> Toda descoberta, decisão ou mudança de plano precisa ser registrada na pasta certa (veja a seção
> "Onde registrar cada coisa"). O objetivo é que nenhuma informação se perca entre sessões.

---

## 1. Estado atual (atualize ao fim de cada sessão)

| Item | Estado |
|---|---|
| Versão de referência | AionFlex **2.221.2** (Inno Setup 6.7.0, .NET 8.0.34 WPF self-contained) |
| SHA-256 do instalador | `ba9dbb89466a3208ff20b4bb37c4626421ebefbd31bb12779219e45763a7750d` |
| Fase | **Fase 1 concluída.** Fase 3 (UI) iniciada a pedido do usuário, em paralelo à Fase 2 (plataforma). Ver `plano-acao/` |
| Extração | Extrator próprio `tools/inno67-extract/`: 1457/1457 arquivos com SHA-256 conferido |
| Descompilação | ILSpy 11.2. 182.820 linhas C#, 58 XAML, em `build/decompiled/` (não versionado) |
| Backend original no Linux | ✅ Core/Application/Infrastructure (net8.0) carregam e montam o pipeline sem mudanças |
| Captura Linux | ✅ **Validada ao vivo com o AION 2** (148 eventos de dano, nickname e spawns decodificados). ⏳ Revalidar após correção de snaplen e DPS (achados/08 T6) |
| UI | 🟡 **Myrkgard — Lotes 1, 2, 3 e 4b (parciais)**: overlay (dano/cura, Chefe/Todos, alvos, detalhamento por skill, transparência, persistência, click-through), guia de chefe + enrage (Pro), Eventos + alerta da Fenda, **Painel + Configurações + bandeja + tema próprio**. Próximo: atalhos globais, Roster/Pets/Party check. Ver `plano-acao/lotes-funcionalidades.md` |
| Instalação | ✅ **Instalado como o QuestLog**: launcher `bin/myrkgard-companion` (caps ambient), atalho no menu, update automático. Integração com a Steam: o usuário precisa colar a opção de inicialização (roteiro/05) |
| Decisões pendentes do usuário | ADR-004 (como substituir os pontos Windows-only). Ver `tech/adr/` |

## 2. Regras do projeto (não negociáveis)

1. **Licenciamento intacto.** O AionFlex tem planos pagos (entitlement JWT em `license.aionflex.gg`,
   login Firebase, vínculo de dispositivo por HWID). O port **não contorna, não desativa e não falsifica**
   licença, entitlement, feature gate, HWID ou telemetria de consentimento. No Linux, o HWID precisa
   ser **único e estável por máquina**. Ver `achados/06-rede-backend-licenciamento.md`.
2. **Nada proprietário no git.** O instalador, os DLLs originais e o código descompilado ficam fora do
   versionamento (`build/`, `dist/`, `bin/`, `.claude/Reference/*.exe`). *Exceção:* as fontes **OFL**
   (Cinzel, Barlow Semi Condensed, Saira Condensed) em `src/MyrkgardCompanion.App/Assets/Fonts`, que são
   de terceiros, com licença livre e acompanhadas do texto da OFL. O repositório guarda apenas código
   próprio, ferramentas e documentação. Na instalação, os binários originais são extraídos do
   instalador do próprio usuário.
3. **Reuso binário primeiro.** Os assemblies de backend originais são reutilizados como estão. Só se
   escreve código novo para (a) host/composição, (b) adaptadores Linux dos pontos Windows-only e
   (c) a UI. Assim, atualizar para uma nova versão do AionFlex se resume a extrair de novo. Ver ADR-001.
4. **Captura passiva somente.** O app original só lê pacotes TCP (libpcap). Nada de leitura ou escrita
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
frontend/MyrkgardCompanion.App/                UI Avalonia 12 / .NET 10 com pasta Core/ (executável MyrkgardCompanion)
launcher/myrkgard-companion.c                  launcher nativo (caps ambient + update + exec do app) → bin/myrkgard-companion
packaging/                                     update.sh, setup-caps.sh, install-desktop.sh, steam-launch.sh
tools/ui-snapshot/                             renderiza janelas da UI em PNG (headless) para verificação visual
tools/linux/                                   scripts de suporte Linux (grant-capture.sh)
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
```

## 6. Ambiente de referência

Arch Linux, KDE Plasma em **Wayland** (XWayland disponível), .NET SDK 10.0.114 (roda assemblies net8
via `RollForward=Major`), libpcap 1.11. AION 2 roda via Steam/Proton 11.0 (AppId 3393110), processo
`AION2.exe` dentro do container pressure-vessel, que **compartilha o namespace de rede do host**.
O servidor do jogo usa a porta remota TCP **13328**.
