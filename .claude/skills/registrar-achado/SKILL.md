---
name: registrar-achado
description: Registra uma descoberta de engenharia reversa do AionFlex na estrutura .claude (achados, índice, backlog, checklist). Use sempre que descobrir um fato novo sobre o binário, protocolo, APIs, UI ou comportamento no Linux, para que nenhuma informação se perca entre sessões.
---

# Registrar um achado

1. Decida o arquivo em `.claude/achados/`: se o tema já existe (01–09), acrescente uma seção. Se for
   tema novo, crie `NN-tema.md` com o próximo número e inclua-o em `00-indice.md`.
2. Formato obrigatório de cada fato:
   * **o quê** (afirmação objetiva)
   * **fonte** (`arquivo.cs:linha` do descompilado, offset no binário, ou comando reproduzível)
   * **impacto no port** (nenhum / adaptar / bloqueia)
3. Se o fato gera trabalho, crie o item em `.claude/backlog/backlog.md` (próximo `B-0NN`).
4. Se muda uma decisão, atualize ou crie o ADR em `.claude/tech/adr/`.
5. Se fecha um item de cobertura, marque `.claude/checklist/engenharia-reversa.md`.
6. Nunca registre tokens, HWIDs reais, e-mails ou a linha de comando do jogo (`-lp:`).
