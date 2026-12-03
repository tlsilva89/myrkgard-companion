# Backlog

Status: `TODO` · `DOING` · `DONE` · `BLOCKED` · `OBSOLETO`. Prioridade: P0 (bloqueia a fase) … P3.

> **Revisão de 2026-12-02 (sessão #12):** o backend virou 100% próprio (ADR-001 substituído) e o projeto
> virou multiplataforma (ADR-006). Itens que só existiam para reaproveitar os DLLs `AionFlex.*` (HWID, DPAPI,
> Harmony, login/entitlement do AionFlex) foram marcados `OBSOLETO` e movidos para o fim, sem apagar o histórico.

## Multiplataforma e entrega (sessão #12)
| ID | P | Item | Status |
|---|---|---|---|
| B-076 | P1 | Suporte real a Windows: captura via Npcap (`PcapCaptureService`), overlay sem X11 (`Win32WindowInterop`), foco do jogo (`Win32ForegroundProbe`), config em pasta do Windows | DONE 2026-12-02 (achados/08 T19) |
| B-031 | P1 | CI (build + testes) sem artefatos proprietários: `.github/workflows/ci.yml` em Linux e Windows | DONE 2026-12-02 |
| B-081 | P0 | **Binário único** por sistema (frontend + backend, single-file, self-contained) gerado pelo CI; Release em tag `v*` com `SHA256SUMS.txt` | DONE 2026-12-02 |
| B-083 | P1 | Configuração portátil em `config/` ao lado do executável, com migração da pasta do usuário (`ConfigPaths`) | DONE 2026-12-02 |
| B-084 | P0 | **Overlay só aparece com o AION 2 em foco** (overlay + detalhamento + eventos); Painel sempre visível; opção "Esconder no Alt+Tab" removida | DONE 2026-12-02 |
| B-085 | P1 | Lembrar o modo Dano/Cura do overlay entre execuções (`HealingView`) | DONE 2026-12-02 |
| B-082 | P0 | **Validar no Windows com o AION 2 real**: processo `AION2`, captura via Npcap no Wi-Fi, overlay sobre o jogo e identidade local (`0x3336`) corrigida e validada em replay real | DONE 2026-12-02 |
| B-086 | P0 | Conferir o primeiro run do CI no GitHub (jobs Linux/Windows verdes, artefatos baixáveis) e criar a primeira tag de release (`v0.1.0` publicada; `v0.1.1` com fix `0x3336`) | DONE 2026-12-02 |
| B-087 | P1 | Log em arquivo (`<LocalAppData>/myrkgard-companion/logs`): um arquivo por dia, retenção de 7 dias, mesmo nível do console (`--verbose` → Debug) | DONE 2026-12-03 |
| B-088 | P2 | Linux pelo release: validar `setcap cap_net_raw,cap_net_admin+eip` direto no binário single-file self-contained (sem o launcher) | DONE 2026-12-02 (achados/08 T20) |
| B-090 | P1 | `PermissionHint` cita `packaging/setup-caps.sh`, que não existe no pacote de release: separar a dica do repositório (launcher) da do release (`setcap … +eip` no executável) | TODO |
| B-091 | P1 | Sem permissão de captura o app cai em demo só com um `warn` no log: avisar na interface que os números são simulados | TODO |
| B-092 | P2 | Levar o `steam-launch.sh` para o pacote de release (versão que acha o executável irmão, sem depender de `bin/`+`dist/app/`) | TODO |
| B-093 | P0 | Overlay voltava ao centro da tela a cada Alt+Tab e salvava essa posição por cima da do usuário (KWin recentra janela OSD a cada mapeamento) | DONE 2026-12-02 (achados/08 T21) |
| B-094 | P1 | Marcador "você está aqui" no mapa de pets: `PrepareEnterMap_NT` (mapa + posição) e `rangeBase` do `AbnormalAdd_NT` (posição a cada skill), com botão "Onde estou" | DONE 2026-12-02 (achados/05 §posição) |
| B-095 | P2 | Estimar a posição entre as referências (dead reckoning com `CharMoveStart/Stop` e facing), para o marcador andar junto enquanto se corre — hoje ele fica na última posição conhecida | TODO |
| B-097 | P1 | Overlay sob demanda: aparece ao começar o combate ou com aviso na tela e some 12 s depois (opção `OverlayOnlyWhenActive`) | DONE 2026-12-02 |
| B-098 | P2 | Mostrar CP e GS da party ao entrar em fila de DG/transcendência/raid (`PartyInfo_NT` 37376 e `PartyAddMember_NT` 37389 trazem `equipItemLevel` e `combatPower`) | TODO |
| B-099 | P3 | Linhas `#id` no medidor: entidades que entram em combate sem a identidade ter chegado (o pacote de identidade só vem quando elas aparecem para você). **O QuestLog tem o mesmo comportamento** — é limitação do protocolo, não defeito. Avaliar esconder/agrupar essas linhas | TODO |
| B-104 | P0 | Alinhamento dos quadros: tamanho é `varint − (4 − bytes do varint)`, não `−3` fixo. Recuperou 46% dos eventos de combate numa captura real (os números do medidor estavam subestimados) | DONE 2026-12-03 |
| B-107 | P1 | Configurações do overlay completas: modo de apresentação (sempre / combate / chefe / aviso / combate ou aviso), tempo para sumir, limite de linhas, trava e reposicionar; seções reorganizadas (Medidor / Overlay / Eventos / Idioma) | DONE 2026-12-03 |
| B-106 | P1 | Overlay responsivo: linhas acompanham a altura da janela, colunas numéricas somem quando estreita, e o aviso de chefe cede espaço para caberem ao menos 2 linhas | DONE 2026-12-03 |
| B-098 | P2 | Mostrar CP e GS da party ao entrar em fila de DG/transcendência/raid | 🟡 decodificadores + `PartyService` prontos e registrando no log; falta confirmar com pacote real e fazer a tela |
| B-108 | P1 | Segunda conexão na porta 13328 (`13328->57720`, formato diferente) é parseada como se fosse o fluxo do jogo e gera a maior parte dos opcodes inventados: identificar e ignorar | TODO |
| B-105 | P2 | Enquadramento ainda sem as duas defesas do app oficial: consumo exato do corpo pelo leitor e ressincronização exigindo dois quadros válidos seguidos | TODO |
| B-102 | P0 | Linhas `#1234` no medidor: só vira linha quem o jogo confirmou como jogador (como o app oficial); o próprio jogador é exceção | DONE 2026-12-03 |
| B-103 | P1 | Identidade do jogador guardada entre execuções (`identity.json`, 6 h): sem isso, reabrir o app no meio da sessão deixava o medidor sem saber quem é você até a próxima troca de mapa | DONE 2026-12-03 |
| B-101 | P0 | Medidor somava combates alheios ao redor (linhas `#id` com dano ínfimo sem o jogador estar lutando). Escopo "só as minhas lutas": um alvo só conta se eu (ou invocação minha) bati nele | DONE 2026-12-02 |
| B-100 | P1 | Fenda: o aviso contava a duração do evento (1 h) em vez do prazo do portal de entrada (10 min). Modelada a janela de entrada (`entryMinutes`), aviso agora é "FENDA FECHA EM mm:ss" e some quando o portal fecha; antecedência padrão 5 min | DONE 2026-12-02 |
| B-096 | P2 | Renomear decodificadores conforme os nomes reais das mensagens (`0x048D` é `CharDie_NT`, `0x008D` é `CharPointUpdate_NT`, `0x0438` é `SkillEffect_NT`): hoje os nomes do código enganam | TODO |
| B-089 | P2 | Instância única multiplataforma (mutex nomeado no Windows; lock em `$XDG_RUNTIME_DIR` no Linux). Substitui B-008 | TODO |
| B-090 | P3 | Documentar a origem dos catálogos JSON (`pet_atlas`, `boss_guides`…) antes de distribuí-los junto do binário (regra 2) | TODO |
| B-091 | P3 | Instalador Windows opcional (atalho no menu Iniciar, verificação do Npcap). Hoje: `.zip` portátil | TODO |

## Plataforma e captura
| ID | P | Item | Status |
|---|---|---|---|
| B-015 | P0 | Revalidar ao vivo com tabela de DPS preenchida e sem falso GAP (achados/08 T6). **Usuário:** `tools/linux/grant-capture.sh` | BLOCKED (sudo do usuário) |
| B-014 | P0 | Handlers de eventos no `CombatIngestionService`. **Feito:** dano, nickname, nome de mob, template de NPC, invocações, vida de entidades, HP. **Falta:** filtros BossOnly/instância, boss labels e links, troca de personagem, servidor local, enrage/stagger/buffs/defesa | DOING |
| B-004 | P1 | Detecção do jogo em execução (Linux `/proc/*/comm == AION2.exe`; Windows `Process.GetProcessesByName("AION2")`) para status no Painel | TODO |
| B-006 | P1 | Watchdog "blind capture" no `PcapCaptureService` (avisar quando nenhum pacote da porta 13328 chega) | TODO |
| B-011 | P2 | Testes xUnit da plataforma. **Feito:** seleção de interfaces Linux/Npcap (14 testes). **Falta:** dedupe TCP com pcap sintético | DOING |
| B-019 | P1 | Jogador local quando o app abre com o personagem já logado — **aviso entregue** (achados/08 T14) | DONE 2026-12-01 |
| B-077 | P2 | Cache de `entidade → nome` em disco para sobreviver a reinício no meio da sessão (com validação de servidor + TTL; risco de nome errado) | TODO |

## Lote 2 — chefes e mecânicas
| ID | P | Item | Status |
|---|---|---|---|
| B-050 | P1 | Banner de guia de chefe + chip de enrage | DONE 2026-11-30 |
| B-051 | P1 | Alerta de mecânica + "saia daí" (dano no chão): `MechanicAlertMonitor`, som, contexto de instância | TODO |
| B-052 | P2 | Medidor de stagger (`StaggerTracker`) — aba/painel | TODO |
| B-053 | P2 | TTS do guia de chefe (Linux: speech-dispatcher; Windows: `System.Speech`/SAPI) | TODO |

## Lote 3 — eventos e timers
| ID | P | Item | Status |
|---|---|---|---|
| B-060 | P1 | Janela de Eventos (regiões, agora/a seguir, fuso) + chip de alerta da Fenda | DONE 2026-12-01 |
| B-080 | P1 | Agenda de eventos pelo proxy do usuário (`KiskTimersService`) + aviso no overlay | DONE 2026-12-01 |
| B-061 | P1 | Banners de cerco/Abismo/Shugo/Invasão no overlay (`EventAlerts`) — implementar como recurso próprio (decisão B-045) | TODO |
| B-062 | P2 | Timers dinâmicos de chefe de campo (`FieldBossTimerTracker.KnownSpawnTimes` no agendador) | TODO |
| B-063 | P2 | Sons de alerta (Fenda/cerco/mecânica) — Linux speech-dispatcher/arquivo, Windows `SoundPlayer` | TODO |

## Lote 4b — recursos livres
| ID | P | Item | Status |
|---|---|---|---|
| B-070 | P1 | Painel do Myrkgard (Estado/Configurações/Sobre) + bandeja + idioma ligado | DONE 2026-12-01 |
| B-078 | P1 | Overlays somem quando o jogo perde o foco — hoje Linux X11 e Windows (ver B-084) | DONE 2026-12-02 |
| B-079 | P1 | Painel de pets: coleção ao vivo, quais faltam e onde achar | DONE 2026-12-01 |
| B-071 | P1 | Tema próprio centralizado (`Styles/Myrkgard*.axaml`) e remoção de estilos duplicados nas janelas | DOING (Dashboard migrado; faltam Overlay/Breakdown/Events) |
| B-072 | P1 | Atalhos globais (Alt+E/Alt+R): Linux portal GlobalShortcuts / X11; Windows `RegisterHotKey` | TODO |
| B-073 | P2 | Painel de Roster (personagens, kina, pontos) | TODO |
| B-074 | P2 | Sessão de farm (pets + drops) | TODO |
| B-075 | P2 | Party check | TODO |
| B-092 | P2 | Lutas salvas (`FightsViewModel`, SQLite) e Treino A/B (`TrainingViewModel`) já existem no código: revisar contra `plano-acao/lotes-funcionalidades.md` (lotes 5 e 6) e validar no jogo | TODO |

## UI (Avalonia, .NET 10)
| ID | P | Item | Status |
|---|---|---|---|
| B-021 | P0 | Spike: overlay transparente, topmost e click-through sobre o AION 2. Linux KDE (OSD) medido em T7/T8; Windows validado sem o jogo em T19. Falta a validação do usuário com o jogo | DOING |
| B-017 | P1 | Click-through do overlay: Linux XShape + Windows `WS_EX_TRANSPARENT` com ilha do cadeado. Falta validação do usuário no jogo | DOING |
| B-022 | P0 | Abstrações de UI. **Feito:** `IUiDispatcher`, `ClipboardService`, `IOverlayWindowInterop`, `IForegroundProbe` | DONE 2026-12-02 |
| B-024 | P0 | OverlayWindow + tema. Núcleo do medidor pronto (demo/ao vivo, arrastar, redimensionar, travar, zerar) | DOING |
| B-044 | P1 | Transparência ajustável (30–100%) **feita**; "esconder fora de combate" | DOING |
| B-016 | P1 | Persistir posição, tamanho e trava do overlay entre execuções (hoje em `config/` portátil) | DONE 2026-11-30 |
| B-018 | P2 | Seleção de alvo (atual / todos / chefe) e detalhamento por skill ao clicar na linha | DONE 2026-11-30 |
| B-043 | P2 | Temas adicionais do overlay (Asmodian, Legion, Abyss...) + seletor | TODO |
| B-029 | P2 | Demais janelas, temas, PvP, BossGuide + TTS | TODO |

## Empacotamento Linux (repositório + launcher)
| ID | P | Item | Status |
|---|---|---|---|
| B-040 | P0 | Launcher C com caps ambient + update.sh + setup-caps + install-desktop + steam-launch (ADR-005) | DONE 2026-11-30 |
| B-041 | P1 | Usuário colar a opção de inicialização da Steam (roteiro/05) e validar abrir/fechar junto com o jogo | TODO (usuário) |
| B-042 | P2 | Limpar capabilities ambient em processos filhos (antes de TTS/spd-say) | TODO |

## Decisões do usuário
| ID | P | Item | Status |
|---|---|---|---|
| B-045 | P1 | **Recursos marcados "Pro"** (`BossBannerViewModel` enrage, `EventsViewModel` banners de cerco/Abismo/Shugo/Invasão): **decidido em 2026-12-02 — implementar do zero como recurso próprio**, usando apenas código e fontes próprias/públicas (sem dados ou arquivos do AionFlex, regra 2 / achados/08 T16) | DONE 2026-12-02 (decisão; implementação em B-061 e lotes seguintes) |
| B-030 | P3 | Contato com os desenvolvedores do AionFlex (era para o port com DLLs originais). Rever se ainda faz sentido | TODO (rever) |

## Concluídos (histórico)
| ID | Item | Data |
|---|---|---|
| B-100 | Extrator Inno 6.7 (1457/1457, SHA-256 OK) | 2026-11-30 |
| B-101 | Descompilação completa + 9 achados | 2026-11-30 |
| B-102 | Probe headless com backend original no Linux | 2026-11-30 |
| B-103 | Serviço de captura Linux (seleção de interfaces) | 2026-11-30 |
| B-104 | Captura ao vivo validada com o AION 2 (Proton) + correção DPS/snaplen | 2026-11-30 |
| B-105 | Hosting compartilhado (pipeline + ingestão + demo) | 2026-11-30 |
| B-106 | Primeiro overlay Avalonia 12 + snapshot headless (`tools/ui-snapshot`) | 2026-11-30 |
| B-026 | Dashboard (entregue como B-070) | 2026-12-01 |
| B-028 | Atalhos globais (duplicado de B-072) | — |

## Obsoletos com o backend próprio (2026-12-02)
| ID | Item original | Motivo |
|---|---|---|
| B-010 | Decidir ADR-004 (recompilar / Harmony / fabricante) | Não há DLLs originais para contornar |
| B-002 | `LinuxMachineIdentity` (HWID) | Só existia para o vínculo de dispositivo do AionFlex |
| B-003 | `SecretStore` substituindo DPAPI | Idem (caches de sessão/licença do AionFlex) |
| B-005 | Aplicar seams Harmony/recompilação | Idem |
| B-007 | Host headless com login Firebase/entitlement/telemetria do AionFlex | Backend próprio não usa a conta do AionFlex |
| B-009 | Auditar `\` literal e `%LOCALAPPDATA%` nos DLLs | Sem DLLs originais |
| B-012 | Parse sequencial do `TSetupHeader` no extrator | Extração do instalador não faz mais parte do fluxo |
| B-013 | Desligar o `UpdateService` do AionFlex | Idem |
| B-020 | Carregar `AionFlex.dll` para reaproveitar VMs | Idem |
| B-023 | Port do `MainViewModel` | Coberto pelos serviços próprios (B-014) |
| B-025 | Startup/Login + Consent + VerificationCode do AionFlex | Sem conta do AionFlex |
| B-027 | Mapeamento Segoe MDL2 → Fluent UI Icons | A UI própria usa ícones vetoriais próprios (`PathIcon`) |
| B-008 | Instância única só Linux | Substituído por B-089 (multiplataforma) |
