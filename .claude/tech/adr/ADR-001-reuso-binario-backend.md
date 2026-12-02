# ADR-001 — Reusar os assemblies originais de backend

**Status:** ⛔ SUBSTITUÍDO (2026-12-02). O projeto passou a ter backend 100% próprio (`backend/src/MyrkgardCompanion.*`), sem carregar DLLs `AionFlex.*`. Mantido como histórico. Ver ADR-006.

~~Aceito (2026-11-30) · Validação: achados/08 T1~~

## Contexto
Core, Application e Infrastructure têm como alvo `net8.0` puro e somam ~890 arquivos C#. O parsing
de protocolo (`DpsPacketParser`, com 7224 linhas) muda a cada patch do AION 2, e o fabricante lança
versões com frequência (2.221.x). Recompilar a partir do descompilado criaria um fork que
desatualiza logo e que exigiria redistribuir código derivado de software proprietário.

## Decisão
O port carrega os **DLLs originais** extraídos do instalador do próprio usuário e não altera os
arquivos. Código novo só para host/DI, adaptadores Linux e UI.

## Consequências
* ✅ Atualizar = extrair o novo instalador e recompilar o host. O parsing fica sempre fiel ao oficial.
* ✅ O repositório não contém código nem binários proprietários.
* ⚠️ O host depende da API pública interna dos DLLs (construtores, eventos). Mudanças do fabricante
  podem quebrar a compilação. Mitigação: checklist de atualização + diff de API
  (`skills/atualizar-versao`).
* ⚠️ Pontos estáticos Windows-only dentro dos DLLs (W1–W3) não são trocáveis por DI → ADR-004.
