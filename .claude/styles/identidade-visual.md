# Identidade visual do AionFlex (extraída dos 58 XAML)

Fonte: contagem de cores e fontes em `build/decompiled/AionFlex/**/*.xaml`.

## Paleta principal (ocorrências)

| Cor | Uso | Nº |
|---|---|---:|
| `#CBA135` (e alfas `#88/#66/#33/#22/#AA`) | **Dourado AionFlex**: destaques, bordas, títulos | 54 + ~110 |
| `#C8A84E` (alfas `#AA/#50/#30/#15`) | Dourado secundário (cabeçalhos de skill, tooltip) | — |
| `#29FF6F` | `SharedDpsFill`: dano e barra de DPS | — |
| `#6BD4A4` | Verde positivo e cura | 43 |
| `#E23B4E` (`#66E23B4E`) | Vermelho: perigo, dano recebido | 38+14 |
| `#3D8BFF` | Azul de informação | 18 |
| `#00D9FF` | Ciano de acento | 14 |
| `#0A0D14`, `#0F1620`, `#0F1828`, `#1A2332`, `#2A3A4A` | Fundos escuros (do mais escuro ao painel e borda) | 16/15/23/—/21 |
| `#E6EDF3`, `#E0E0E0`, `#EEEEEE` | Texto primário | 15/26 |
| `#8B949E`, `#8899AA`, `#888888` | Texto secundário | 25/13/21 |
| `#FFCC00` / `#00CC66` | Tag de papel `[S]` suporte / `[H]` healer | — |
| `#15FFFFFF`, `#20FFFFFF`, `#22FFFFFF` | Hover e linhas sutis | — |

## Tipografia

| Original | Uso | No port |
|---|---|---|
| Cinzel, EB Garamond, Alegreya Sans, Barlow (Semi)Condensed, Saira (Semi)Condensed | Temas de overlay (`ThemeFonts`) | **As mesmas** (OFL, embutidas no AionFlex.dll, extraídas pelo ILSpy em `fonts/`) |
| Segoe MDL2 Assets (140) | Ícones | Fluent UI System Icons (MIT), mapear codepoints (B-027) |
| Consolas (108) | Números e tabelas | JetBrains Mono ou DejaVu Sans Mono |
| Segoe UI / Segoe UI Symbol | Texto geral e símbolos | Inter ou Noto Sans / Noto Sans Symbols 2 |

## Convenções de layout observadas

* Linhas de skill: colunas `26 | * (min 100) | 42 | 52 | * (min 70)`. Ícone 20×20, padding 8,5,
  borda inferior `#15C8A84E`.
* Fonte 11 SemiBold nos cabeçalhos, 12–12,5 no corpo, 13 Bold no valor de dano.
* Botões: cursor de mão e opacidade 0,8 no hover (estilo global de `App.xaml`).
* Janelas flutuantes: `WindowStyle=None` (25), `AllowsTransparency=True` (30), `Topmost=True` (19).
