# Plano de ação — AionFlex Linux

| Fase | Objetivo | Estado | Critério de saída |
|---|---|---|---|
| 0 | Engenharia reversa: extrair, descompilar, mapear | ✅ Concluída | Achados 01–07 escritos. 1457/1457 arquivos com hash OK |
| 1 | Viabilidade: backend original rodando no Linux | ✅ Concluída (falta T5 ao vivo) | Pipeline montado no Linux. Captura própria escrita. **T5: DPS ao vivo com o jogo** |
| 2 | Plataforma Linux (seams + host) | ⏳ Próxima | ADR-004 decidido. HWID único, sessão persistente, detecção do jogo, login e entitlement funcionando headless |
| 3 | UI núcleo: Avalonia (.NET 10) | — | Overlay de DPS (1 tema) + Dashboard básico + login/consentimento + tray |
| 4 | UI completa | — | Todas as janelas de achados/07, 7 temas, PvP, Pets, BossGuide, atalhos globais, TTS |
| 5 | Empacotamento e distribuição | 🟡 Instalação local pronta (ADR-005). Falta: AUR/AppImage | Instalador que extrai do `.exe` do usuário, `.desktop`, setcap, PKGBUILD/AppImage sem binários proprietários |
| 6 | Manutenção | contínua | Processo de atualização por versão (checklist) em < 30 min |

Detalhes: [fase-2-plataforma.md](fase-2-plataforma.md), [fase-3-4-ui.md](fase-3-4-ui.md),
[fase-5-empacotamento.md](fase-5-empacotamento.md).

## Riscos

| Risco | Prob. | Impacto | Mitigação |
|---|---|---|---|
| Overlay topmost/click-through no Wayland | Alta | Alto | XWayland por padrão + regra KWin. Spike B-021 cedo |
| HWID no Linux não aceito ou conflitante no servidor de licença | Média | Alto | Fingerprint estável por máquina. Falar com o fabricante (B-030) |
| Mudança de API interna nos DLLs a cada versão | Alta | Médio | Checklist de atualização + diff automatizado de API (skill) |
| Questões de ToS/licença do fabricante | Média | Alto | Não redistribuir nada proprietário. Não contornar licença. Buscar aval do fabricante |
| Anti-cheat do jogo detectar captura | Baixa | Alto | Captura passiva no host, sem tocar no processo do jogo (igual ao Windows) |

## Log de sessões

| Data | Sessão | Resultado |
|---|---|---|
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
