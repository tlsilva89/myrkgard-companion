# Backlog

Status: `TODO` · `DOING` · `DONE` · `BLOCKED`. Prioridade: P0 (bloqueia a fase) … P3.

## Fase 1 — Viabilidade
| ID | P | Item | Status |
|---|---|---|---|
| B-001 | P0 | Validar captura ao vivo com o jogo (achados/08 T5) | DONE 2026-11-30 |
| B-015 | P0 | Revalidar ao vivo com tabela de DPS preenchida e sem falso GAP (achados/08 T6). **Usuário:** `tools/linux/grant-capture.sh` | BLOCKED (sudo do usuário) |

## Fase 2 — Plataforma
| ID | P | Item | Status |
|---|---|---|---|
| B-010 | P0 | Decidir ADR-004 (A recompilar / B Harmony / C fabricante) | BLOCKED (decisão do usuário) |
| B-002 | P0 | `LinuxMachineIdentity`: HWID único e estável (machine-id + product_uuid) | TODO |
| B-003 | P0 | `SecretStore` (libsecret/KWallet via DBus) substituindo DPAPI nos 3 caches | TODO |
| B-005 | P0 | Aplicar os seams (Harmony ou recompilação) com autoverificação no startup | TODO |
| B-004 | P1 | `ProcGameDetector` (/proc/*/comm == AION2.exe) no lugar de `WindowTitleDetector` | TODO |
| B-006 | P1 | Watchdog "blind capture" no `LinuxPcapCaptureService` | TODO |
| B-007 | P1 | Host headless completo (login Firebase, entitlement, consentimento, telemetria) | TODO |
| B-008 | P2 | Instância única (lock + socket em `$XDG_RUNTIME_DIR`) | TODO |
| B-009 | P2 | Auditar caminhos com `\` literal e `%LOCALAPPDATA%` nos DLLs | TODO |
| B-011 | P2 | Testes xUnit da plataforma (seleção de interface, dedupe com pcap sintético) | TODO |
| B-012 | P3 | Extrator: parse sequencial completo do `TSetupHeader` (hoje é por varredura) | TODO |
| B-014 | P0 | Portar os handlers de eventos do `MainViewModel` para o `CombatIngestionService`. **Feito:** dano, nickname, nome de mob, template de NPC, invocações, vida de entidades, HP. **Falta:** filtros BossOnly/instância, treino, boss labels e links, troca de personagem, servidor local, enrage/stagger/buffs/defesa | DOING |
| B-019 | P1 | Jogador local quando o app abre com o personagem já logado — **aviso entregue** (achados/08 T14) | DONE 2026-12-01 |
| B-077 | P2 | Cache de `entidade → nome` em disco para sobreviver a reinício no meio da sessão (com validação de servidor + TTL; risco de nome errado) | TODO |
| B-013 | P3 | Desligar o `UpdateService` e substituir por aviso + `update <setup.exe>` | TODO |

## Lote 2 — chefes e mecânicas
| ID | P | Item | Status |
|---|---|---|---|
| B-050 | P1 | Banner de guia de chefe + chip de enrage (Pro bloqueado) | DONE 2026-11-30 |
| B-051 | P1 | Alerta de mecânica + "saia daí" (dano no chão): `MechanicAlertMonitor`, som (speech-dispatcher/arquivo), contexto de instância. Pro (MechanicsAlerts) | TODO |
| B-052 | P2 | Medidor de stagger (`StaggerTracker`) — aba/painel. Pro (StaggerMeter) | TODO |
| B-053 | P2 | TTS do guia de chefe via speech-dispatcher (substitui System.Speech). Pro | TODO |

## Lote 4b — livres restantes
| ID | P | Item | Status |
|---|---|---|---|
| B-070 | P1 | Painel do Myrkgard (Estado/Configurações/Sobre) + bandeja + idioma ligado | DONE 2026-12-01 |
| B-071 | P1 | Tema próprio centralizado (`Styles/Myrkgard*.axaml`) e remoção de estilos duplicados nas janelas | DOING (Dashboard migrado; faltam Overlay/Breakdown/Events) |
| B-078 | P1 | Overlays somem quando o jogo perde o foco (`GameFocusWatcher`, X11) | DONE 2026-12-01 |
| B-079 | P1 | Painel de pets: coleção ao vivo, quais faltam e onde achar | DONE 2026-12-01 |
| B-080 | P1 | Agenda de eventos pelo proxy do usuário (`KiskTimersService`) + aviso no overlay | DONE 2026-12-01 |
| B-072 | P1 | Atalhos globais (portal GlobalShortcuts / X11) — equivalem ao Alt+E/Alt+R do QuestLog | TODO |
| B-076 | P2 | Suporte real a Windows (hoje só Linux): captura via Npcap e overlay sem o X11OverlayInterop. Só então o Sobre pode falar em Windows como pronto | TODO |
| B-073 | P2 | Painel de Roster (personagens, kina, pontos) — livre | TODO |
| B-074 | P2 | Pets e sessão de farm — livre | TODO |
| B-075 | P2 | Party check — livre | TODO |

## Lote 3 — eventos e timers
| ID | P | Item | Status |
|---|---|---|---|
| B-060 | P1 | Janela de Eventos (regiões, agora/a seguir, fuso) + chip de alerta da Fenda | DONE 2026-12-01 |
| B-061 | P1 | Banners Pro de cerco/Abismo/Shugo/Invasão no overlay (`EventAlerts`) | TODO (aguarda B-045) |
| B-062 | P2 | Timers dinâmicos de chefe de campo (`FieldBossTimerTracker.KnownSpawnTimes` no agendador) | TODO |
| B-063 | P2 | Sons de alerta (Fenda/cerco/mecânica) via speech-dispatcher ou arquivo | TODO |

## Fase 3/4 — UI (Avalonia, .NET 10)
| ID | P | Item | Status |
|---|---|---|---|
| B-021 | P0 | **Spike:** overlay transparente, topmost e click-through sobre o AION 2 no KDE Wayland/XWayland. Transparência e topmost OK (T7). Tipo OSD fica acima do jogo fullscreen ativo sem roubar foco (T8). Falta a validação visual e de interação do usuário | DOING |
| B-020 | P2 | Spike: carregar `AionFlex.dll` original para reaproveitar VMs puros | TODO |
| B-022 | P0 | Projeto `MyrkgardCompanion.App` + abstrações de UI (`IUiDispatcher` feito; faltam dialog, clipboard e imagem) | DOING |
| B-023 | P0 | Port do `MainViewModel` (dividido em serviços) | TODO |
| B-024 | P0 | OverlayWindow + 1 tema. Núcleo do medidor pronto (demo/ao vivo, arrastar, redimensionar, travar, zerar) | DOING |
| B-045 | P0 | **Ligar o `IFeatureGate` (entitlement) na UI.** Até lá, o port aplica o comportamento do plano gratuito (ex.: 5 linhas no overlay; com `PartyOverlay`, 10) e não expõe recursos Pro. Depende do ADR-004 | TODO |
| B-043 | P2 | Temas adicionais do overlay (Asmodian, Legion, Abyss...) a partir das specs do Core original + seletor | TODO |
| B-044 | P1 | Transparência ajustável (30–100%) **feita**; "esconder fora de combate" é Pro (aguarda B-045) | DOING |
| B-016 | P1 | Persistir posição, tamanho e trava do overlay entre execuções | DONE 2026-11-30 (Lote 1) |
| B-017 | P1 | Click-through do overlay no X11/XWayland (XShape; travado = só o 🔒 clicável). Implementado, falta validação do usuário | DOING |
| B-018 | P2 | Seleção de alvo (atual / todos / chefe) e detalhamento por skill ao clicar na linha | DONE 2026-11-30 (Lote 1) |
| B-025 | P0 | Startup/Login + Consent + VerificationCode | TODO |
| B-026 | P1 | Dashboard | TODO |
| B-027 | P1 | Mapeamento Segoe MDL2 → Fluent UI Icons (140 usos) | TODO |
| B-028 | P1 | Atalhos globais (portal GlobalShortcuts) | TODO |
| B-029 | P2 | Demais janelas, 7 temas, PvP, Pets, BossGuide + TTS | TODO |

## Fase 5 — Empacotamento
| ID | P | Item | Status |
|---|---|---|---|
| B-040 | P0 | Launcher C com caps ambient + update.sh + setup-caps + install-desktop + steam-launch (ADR-005) | DONE 2026-11-30 |
| B-041 | P1 | Usuário colar a opção de inicialização da Steam (roteiro/05) e validar abrir/fechar junto com o jogo | TODO (usuário) |
| B-042 | P2 | Limpar capabilities ambient em processos filhos (antes de TTS/spd-say) | TODO |

## Transversal
| ID | P | Item | Status |
|---|---|---|---|
| B-030 | P1 | Contatar os desenvolvedores do AionFlex: apresentar o port, pedir aval, interfaces para HWID e secure store, flag de plataforma na telemetria | TODO |
| B-031 | P2 | Inicializar git + CI (build + testes) sem artefatos proprietários | TODO |

## Concluídos
| ID | Item | Data |
|---|---|---|
| B-100 | Extrator Inno 6.7 (1457/1457, SHA-256 OK) | 2026-11-30 |
| B-101 | Descompilação completa + 9 achados | 2026-11-30 |
| B-102 | Probe headless com backend original no Linux | 2026-11-30 |
| B-103 | `LinuxPcapCaptureService` (seleção de interfaces Linux) | 2026-11-30 |
| B-104 | Captura ao vivo validada com o AION 2 (Proton) + correção DPS/snaplen | 2026-11-30 |
| B-105 | `MyrkgardCompanion.Hosting` (pipeline + ingestão + demo compartilhados) e `AionFlex.Original.props` | 2026-11-30 |
| B-106 | Primeiro overlay Avalonia 12 + snapshot headless (`tools/ui-snapshot`) | 2026-11-30 |
