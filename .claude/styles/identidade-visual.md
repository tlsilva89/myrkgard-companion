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

## Overlay do port Linux (v1, 2026-11-30): "Elyos-like"

Pedido do usuário: "mais próximo do AION 2, elegante, moderno, compacto, menos cara de terminal".
Implementação em `src/MyrkgardCompanion.App/App.axaml` (tokens) e `Views/OverlayWindow.axaml`.

| Elemento | Especificação |
|---|---|
| Moldura | Raio 10, gradiente vertical `#F2141C29 → #F00D121B → #F0080B11`, borda dourada em gradiente (`#99E3C98C → #33B38A3A`), sombra `0 6 22 #B0000000` (margem de 10 px para a sombra) |
| Filigrana | Linha de 1 px `transparente → #AAF4DC96 → transparente` no topo e como separador |
| Título | Losango + "AIONFLEX" em **Cinzel Bold** 12,5, espaçamento 2,2, gradiente `#FFF1C4 → #D9AE52` |
| Selo de modo | Pílula com ponto: AO VIVO verde `#3DFF8A`, DEMO azul `#5B9BFF` (fundo 12%, borda 40%) |
| Números | **Saira Condensed** (DPS total 17 Bold `#F4DC96`; DPS da linha 14,5 Bold branco; dano 12 creme; % 11,5 creme fraco) |
| Textos | **Barlow Semi Condensed** (nome 13,5 SemiBold creme `#FFF6DA`; alvo 12 creme 70%) |
| Linhas | "Placas" de 25 px, raio 5, gradiente `#16FFFFFF → #06FFFFFF`, brilho sutil na metade de cima, espaçamento 3 |
| Barras | Gradiente horizontal da cor da classe (alpha B0 → 70 → 38), animação de 350 ms (CubicEaseOut) |
| Ícone de classe | Textura original 14 px num círculo de 19 px, fundo `#80000000`, anel na cor da classe |
| Jogador local | Filete dourado de 2 px à esquerda + nome `#F4DC96` |
| Controles | Ícones vetoriais (Material Design Icons, Apache-2.0): reset, cadeado, fechar. Invisíveis até o mouse passar sobre o overlay; o cadeado fica a 55% quando travado |

Cores por classe (port): Gladiador `#D98C45`, Templário `#6F9BE0`, Assassino `#B06BDB`, Ranger `#5DBE7E`,
Feiticeiro `#5A86F0`, Elementalista `#C077E8`, Clérigo `#E8C766`, Chanter `#8CCB63`, Lutador `#E0675A`.

## Marca Myrkgard (2026-11-30)

* **Nome:** Myrkgard, escrito "MYRKGARD" no título do overlay (Cinzel Bold, espaçamento 2,2, gradiente
  dourado), "Myrkgard" no título da janela e no menu.
* **Ícone:** `packaging/icons/myrkgard.svg` (arte própria). Placa escura com raio 50/256, moldura
  dourada `#F4DC96 → #8A6420`, losango de fundo a 35%, "M" rúnico de traço 20 em gradiente
  `#FFF1C4 → #E9C46A → #B38A3A` e gema dourada no topo. PNGs de 16–512 gerados na instalação.
  Cópia de 256 px em `src/MyrkgardCompanion.App/Assets/myrkgard.png` (ícone da janela).
* **Substitui** o `app.ico` do AionFlex, que não é mais usado em lugar nenhum.
* Texto de apoio: "Medidor de DPS e companion para AION 2 — port Linux do AionFlex".

## Tema centralizado (2026-12-01)

A identidade deixou de viver espalhada nas janelas. Fonte única:

| Arquivo | Conteúdo |
|---|---|
| `src/MyrkgardCompanion.App/Styles/MyrkgardTheme.axaml` | **Tokens**: fontes (`AfTitleFont`/`AfUiFont`/`AfNumFont`), ouro/creme, estado, superfícies, gradientes (`AfFrameBrush`, `AfFiligreeBrush`, `AfTitleBrush`, `AfRowPlateBrush`) e os **tokens de acento** (`SystemAccentColor*`) que retingem os controles padrão do Fluent |
| `src/MyrkgardCompanion.App/Styles/MyrkgardControls.axaml` | **Classes**: `TextBlock.num/.h/.lbl/.val`, `Border.card/.frame/.filigree`, `Button.chrome`, e ComboBox/CheckBox/ToolTip na paleta escura |
| `App.axaml` | Só inclui os dois |

**Regra:** nenhuma janela define cor ou fonte solta — usa as chaves acima. Ao criar uma janela nova,
comece por `Border.frame` + `Border.filigree` no topo e as classes de texto.

Acento dourado: base `#E9C46A`, claros `#F0D184/#F4DC96/#F8E7B5`, escuros `#C9A452/#A8863C/#866A2B`.
