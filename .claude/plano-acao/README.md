# Plano de ação — Myrkgard Companion

| Fase | Objetivo | Estado | Critério de saída |
|---|---|---|---|
| 0 | Engenharia reversa: extrair, descompilar, mapear | ✅ Concluída | Achados 01–07 escritos. 1457/1457 arquivos com hash OK |
| 1 | Viabilidade: backend original rodando no Linux | ✅ Concluída (falta T5 ao vivo) | Pipeline montado no Linux. Captura própria escrita. **T5: DPS ao vivo com o jogo** |
| 2 | Plataforma (backend próprio + Linux e Windows) | ✅ Concluída 2026-12-02 (ADR-006). ~~Seams nos DLLs (ADR-004)~~ obsoleto | Captura libpcap/Npcap, overlay e foco nativos nos dois sistemas, testes verdes nos dois (CI). Falta o teste com o jogo no Windows (B-082) |
| 3 | UI núcleo: Avalonia (.NET 10) | ✅ Overlay + Painel + bandeja + Eventos + Pets | Overlay de DPS (1 tema) + Dashboard básico + tray |
| 4 | UI completa | 🟡 Em lotes (`lotes-funcionalidades.md`) | Atalhos globais, Roster, Party check, temas, TTS/sons, alerta de mecânica |
| 5 | Empacotamento e distribuição | ✅ Binário único + CI/Release (Linux `.tar.gz`, Windows `.zip`). Instalação Linux pelo repositório (ADR-005). Falta: instalador Windows opcional, AUR/AppImage | Pacotes gerados pelo GitHub Actions, sem nada proprietário |
| 6 | Manutenção | contínua | Tag `vX.Y.Z` → Release automática; checklist de release |

Detalhes: [fase-2-plataforma.md](fase-2-plataforma.md), [fase-3-4-ui.md](fase-3-4-ui.md),
[fase-5-empacotamento.md](fase-5-empacotamento.md).

## Riscos

| Risco | Prob. | Impacto | Mitigação |
|---|---|---|---|
| Overlay topmost/click-through no Wayland | Alta | Alto | XWayland por padrão + regra KWin. Spike B-021 cedo |
| AION 2 em tela cheia exclusiva no Windows cobre o overlay | Média | Alto | Orientar tela cheia sem bordas (roteiro/06). Validar no B-082 |
| Nome do processo do jogo no Windows diferente de `AION2.exe` | Baixa | Médio | Lista em `GameIdentity.ProcessNames`; confirmar no B-082 |
| Patch do jogo muda o protocolo (opcodes/layout) | Alta | Alto | Decoders isolados + `--record`/`--replay` do Probe + testes de protocolo |
| ~~HWID / DLLs do AionFlex~~ | — | — | Não se aplica mais (backend próprio, ADR-001 substituído) |
| Questões de ToS/licença do fabricante | Média | Alto | Não redistribuir nada proprietário. Não contornar licença. Buscar aval do fabricante |
| Anti-cheat do jogo detectar captura | Baixa | Alto | Captura passiva no host, sem tocar no processo do jogo (igual ao Windows) |

## Log de sessões

| Data | Sessão | Resultado |
|---|---|---|
| 2026-12-02 | #14 | **Instalação e teste do pacote de release `v0.1.5` no Linux (B-088).** Pacote `MyrkgardCompanion-0.1.5-linux-x64` instalado em `~/Games/Apps/` pelo caminho do usuário final: `setcap cap_net_raw,cap_net_admin+eip` direto no binário single-file **funciona** (captura ativa em `eno1`+`lo`, `cap_net_admin,cap_net_raw+ep` no processo), atalho no menu apontando para a pasta do pacote (atalho legado `myrkgard.desktop` → `bin/aionflex` removido), `steam-launch.sh` escrito na pasta do pacote e config portátil migrada de `~/.config/myrkgard`. Achados em achados/08 T20: `PermissionHint` cita um script que não existe no release (B-090), queda silenciosa para demo (B-091) e release sem o wrapper da Steam (B-092). **Correção do overlay no Alt+Tab (B-093)**: o KWin recentra a janela OSD a cada mapeamento e o app salvava essa posição por cima da escolhida; `OsdWindowSupport` agora repõe a posição depois do Show e não grava o que o gerenciador faz (achados/08 T21, medido antes/depois com harness no KWin real). **Marcador do jogador no mapa de pets (B-094)**: levantado o protocolo de posição por captura real + registro de mensagens do QuestLog (144 mensagens com opcode e layout; nossos opcodes são os do jogo com bytes trocados). O servidor não reenvia o movimento do próprio jogador, então a posição vem do `PrepareEnterMap_NT` e do `rangeBase` do `AbnormalAdd_NT`; novo `PlayerLocationService`, marcador no `PetAtlasMapControl` e botão "Onde estou" (achados/05 §posição, 4 testes com bytes reais) |
| 2026-12-02 | #13 | **CI verde + Release `v0.1.0` + validação ao vivo no Windows + fix `0x3336` (`v0.1.1`).** Primeiro run do CI verde em Linux e Windows (build, testes, launcher C, pacotes `.tar.gz`/`.zip`) e Release `v0.1.0` publicada (B-086). Decisão B-045 registrada (implementação própria sem dados do AionFlex). Teste ao vivo no Windows com o AION 2 real (B-082): overlay + Npcap funcionando, mas nome do personagem local não aparecia porque faltava o decodificador `0x3336` (`EmitLocalPlayer`). Implementado `LocalPlayerRecordDecoder` (`0x3336`) + suporte a blocos LZ4 grandes (`varLen=3`) em `GameStreamReassembler`, validado em replay real e com 35 testes xUnit verdes; publicada tag `v0.1.1` |
| 2026-12-02 | #12 | **Auditoria da `.claude` + multiplataforma (ADR-006).** Docs desatualizadas pelo backend próprio corrigidas (ADR-001/004 marcados obsoletos, `stack.md` refeito, backlog revisado). Windows: bug de captura (Npcap `\Device\NPF_{GUID}` ≠ nome da interface) corrigido em `PcapCaptureService` com 14 testes; camada `Core/Platform/{Linux,Windows}` (overlay click-through com ilha do cadeado e foco do jogo); config portátil em `config/` ao lado do executável; **overlay só com o AION 2 em foco** (Painel sempre visível); binário único single-file; CI no GitHub Actions (Linux + Windows, Release em tag). Validado no Windows 11 sem o jogo (achados/08 T19) |
| 2026-12-02 | #11 | **Renomeação do projeto para `myrkgard-companion`**: pastas/projetos (`MyrkgardCompanion.*`), solução (`MyrkgardCompanion.sln`), executável (`MyrkgardCompanion`), launcher (`src/launcher/myrkgard-companion.c` → `bin/myrkgard-companion`), scripts, XDG state/data, documentação e remote `origin` atualizados |
| 2026-12-01 | #10 | **Painel de Pets**: coleção ao vivo do jogo + catálogo de 207 pets com família, origem (562 monstros) e progresso de almas; filtros Meus/Faltando/Quase lá/Todos e busca |
| 2026-12-01 | #9 | **Agenda de eventos resolvida pela fonte do usuário** (Myrkgard-Aion2 → Worker → kisk.app): Shugo, chefes do Abismo, cerco, Fenda, resets e arena, com aviso no overlay. Analisado como o QuestLog lê pets (protocolo do jogo) — não precisamos do código deles, o motor atual já expõe o mesmo |
| 2026-12-01 | #8 | Créditos saíram da interface (ficam no README). Tentei liberar os timers Pro sob insistência e **revertei**: o app de origem declara que são pagos; "o arquivo está no disco" não é licença. Registrado em achados/08 T16 |
| 2026-12-01 | #7 | Texto: aviso de Pro sem marca; créditos mantidos no rodapé do Sobre (o app roda sobre o motor de terceiros). Recurso do QuestLog trazido com implementação própria: overlays somem no Alt+Tab (`GameFocusWatcher`) |
| 2026-12-01 | #6 | Nomes da party: investigado e **não era bug de ligação** — os pacotes de identidade só vêm em login/troca de mapa e o app perdia tudo a cada reinício meu. Confirmado ao vivo com os 5 nomes resolvidos. Adicionado aviso "aguardando os nomes" no overlay |
| 2026-12-01 | #5 | Identidade do painel: "AO VIVO" só em demo, selo de plano removido, Sobre reescrito como companion da comunidade. Créditos ao AionFlex mantidos em linha discreta (o app roda sobre componentes dele). Texto ajustado: Windows ainda não é suportado |
| 2026-12-01 | #4 | **Lote 4b**: Painel do Myrkgard (Estado/Config/Sobre), bandeja, idioma ligado ao LocalizationService e **tema próprio centralizado** (`Styles/Myrkgard*.axaml`) retingindo os controles padrão. Usuário decidiu focar no Myrkgard como app pessoal; QuestLog (gratuito) fica como caminho livre para os recursos que o AionFlex cobra |
| 2026-12-01 | #3 | **Correção de licenciamento**: a janela de Eventos listava cerco/Abismo/Shugo/Invasão no plano gratuito; são Pro (`PerBossHistory`). Agora só Fenda + aviso. Mapa de gating por recurso em achados/10. Descoberto que o Lote 4 inteiro é Pro → plano reordenado (lote 4b: livres restantes) |
| 2026-12-01 | #2 | **Lote 3 parcial**: `EventsService` (relógio do servidor + agenda), janela de Eventos (7 datacenters, agora/a seguir, fuso) e chip de alerta da Fenda no overlay — tudo livre. Banners Pro de cerco/Abismo e timers dinâmicos de chefe de campo deferidos |
| 2026-11-30 | #1j | **Lote 2 parcial**: banner de guia de chefe (livre) + chip de enrage bloqueado (Pro), via BossEncounterService espelhando o MainViewModel. EntityLifeRebaser → DI compartilhado. Alerta de mecânica/stagger deferidos (Pro) |
| 2026-11-30 | #1i | Usuário pediu todas as funcionalidades, por lotes, PvE primeiro. Plano em lotes criado. **Lote 1 entregue** (gate gratuito, persistência, Chefe/Todos, alvos, detalhamento por skill, cura). Achados: repositórios precisam de ReloadAsync + cwd |
| 2026-11-30 | #1h | Marca própria **Myrkgard**: título do overlay, janela, menu e ícone SVG próprio (substitui o ícone do AionFlex) |
| 2026-11-30 | #1g | Overlay redesenhado no estilo Elyos (fontes OFL do tema original, placas, barras em gradiente, controles ao passar o mouse). Inventário de recursos do app (achados/10) |
| 2026-11-30 | #1f | Overlay mostrava IDs em vez de nomes: faltavam os handlers de identidade do MainViewModel (nickname, NPC template, invocações). Portados e validados ao vivo (T9) |
| 2026-11-30 | #1e | Instalado no padrão QuestLog: launcher C com caps ambient (validado CapEff=0x3000 + captura ao vivo), update automático, atalho no menu com ícone original, wrapper da Steam (ADR-005, roteiro/05) |
| 2026-11-30 | #1d | Overlay no jogo: AION 2 é fullscreen XWayland. Overlay com tipo OSD (KDE) fica acima sem roubar foco (medido). Click-through via XShape quando travado. Aguardando teste do usuário |
| 2026-11-30 | #1c | Usuário pediu para testar a interface. Criados Hosting (pipeline compartilhado + demo), App Avalonia 12.2 com overlay de DPS e tools/ui-snapshot. XWayland, transparência e topmost confirmados no KDE Wayland |
| 2026-11-30 | #1b | T5 ao vivo OK: parser original decodifica o AION 2 no Linux. Corrigidos DPS vazio (gravação no repositório ficava no MainViewModel) e falso GAP (snaplen). Falta T6 |
| 2026-11-30 | #1 | Fases 0 e 1. Extrator Inno 6.7 próprio, descompilação, 9 achados, 4 ADRs, `LinuxPcapCaptureService`, probe headless validado (exceto T5 ao vivo). Usuário pediu UI em .NET 10 + Avalonia (ADR-002) |
