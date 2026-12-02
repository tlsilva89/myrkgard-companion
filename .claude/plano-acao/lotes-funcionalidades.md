# Lotes de funcionalidades (pedido do usuário em 2026-11-30: "todas as funcionalidades, por lotes, PvE primeiro")

Inventário completo e localização da lógica: `achados/10-recursos-do-app.md`.

> **Atualização 2026-12-02:** não existe mais `IFeatureGate`/entitlement no código (backend próprio). O que
> continua bloqueado como "Pro" na interface aguarda a decisão **B-045**. O código já tem Lutas salvas e
> Treino A/B (lotes 5 e 6 parciais, B-092). O overlay agora só aparece com o AION 2 em foco (B-084).
Regra 1: recursos controlados por `Feature` só aparecem com o entitlement ligado (B-045 / ADR-004).
Até lá, o `FreeTierFeatureGate` responde "não" para todos e o recurso fica oculto ou bloqueado, como no plano gratuito.

| Lote | Escopo (PvE primeiro) | Plano | Estado |
|---|---|---|---|
| **1 — Medidor completo** | Controle de plano (free); overlay persistente (posição, tamanho, trava, transparência); modo Chefe/Todos + troca de alvo + nome do mob; **detalhamento por skill** ao clicar; **medidor de cura** | livre | ✅ entregue 2026-11-30 (achados/08 T10); aguardando teste do usuário no jogo |
| 2 — Chefes e mecânicas | **Guia de chefe (banner)** ✅ livre; **enrage** ✅ (chip bloqueado Pro). Deferido: alerta de mecânica/TTS, "saia daí", stagger (Pro, +som/instância) | `MechanicsAlerts`/`StaggerMeter` (Pro) | 🟡 parcial 2026-11-30 (achados/08 T11) |
| 3 — Eventos e timers | **Janela de Eventos** ✅ (livre: lista, regiões, fuso, "agora"/"a seguir") + **chip de alerta da Fenda** ✅ livre. Deferido: banners Pro de cerco/Abismo, timers dinâmicos de chefe de campo, sons | Fenda **livre**; `EventAlerts` (Pro) só para os banners de cerco/Abismo | 🟡 parcial 2026-12-01 (achados/08 T12) |
| 4 — Janelas de combate | Barra de procs (5 estilos), timers de skill, cooldowns, floater de AP | ❌ **TUDO Pro** (`DefenseAnalytics`; AP = `PvpMode`) — verificado 2026-12-01 | ⬜ bloqueado por B-045 |
| 5 — Sessões e progresso | Lutas salvas, histórico por chefe, recorde pessoal, relatório de luta, defesa/precisão, rotação | `SessionHistory`/`PerBossHistory`/`DefenseAnalytics`/`AccuracyAnalytics`/`SkillRotation` (Pro) | ⬜ |
| 6 — Treino | Boneco de treino, runs, comparação A/B, comparar dois jogadores | `Training` (Pro) | ⬜ |
| 7 — Personagem e rotina | Roster/carteira, checklist, pets/farm, detalhes do jogador, inspeção de gear, party check | `Checklist`/`PlayerDetails`/`GearInspect` (Pro) | ⬜ |
| **4b — Livres restantes (reordenado)** | **Painel + Configurações + bandeja + idioma + tema próprio** ✅. Falta: atalhos globais, Roster, Pets/farm, Party check | livre | 🟡 parcial 2026-12-01 (achados/08 T13) |
| 8 — Dashboard e sistema | Busca Ctrl K, temas de overlay | `OverlayAppearance` (Pro) | ⬜ |
| 9 — Conta | Login Firebase, plano/entitlement, upload com consentimento | — | ⬜ depende do ADR-004 |
| 10 — PvP | Placar, rivais, sessões PvP, boards | `PvpMode` (Pro) | ⬜ |
