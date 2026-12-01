# ADR-002 — UI em Avalonia + .NET 10

**Status:** Aceito (2026-11-30). O usuário pediu explicitamente ".NET 10 + Avalonia".

## Contexto
A UI original é WPF (`net8.0-windows`, só Windows), com 58 XAML, 187 ViewModels e 58 P/Invokes de
`user32`. O WPF não roda no Linux, e não há caminho de compatibilidade (no Wine é instável e não teria
Npcap). A pergunta do usuário foi: *é possível converter esse C# para .NET 10 + Avalonia?*

## Decisão
Sim. A UI será **reescrita em Avalonia 12 (12.2.0) sobre .NET 10**, usando o código descompilado como
especificação:
* **ViewModels:** portados quase literalmente. 171 de 187 não tocam WPF. Os 16 restantes trocam
  `Dispatcher`, `Brush`, `BitmapImage`, `MessageBox` e `Clipboard` por abstrações.
* **XAML:** convertido de WPF para Avalonia (a sintaxe é próxima, ver achados/07). `Triggers` viram
  seletores e classes.
* **Controles custom de tema** (`AnimatedRowPanel`, `EdgeGlow`, `SparklineControl`...): reescritos
  sobre a API de renderização do Avalonia. A matemática de cor e geometria vem do Core original.
* **Win32:** substituído pelos equivalentes de achados/04-B.

## Sobre "100% de compatibilidade com Linux"
O Avalonia em si funciona bem no Linux. Os limites vêm do **compositor gráfico**, não do framework:
* Overlay sempre no topo e click-through: ok no X11/XWayland. No Wayland nativo depende do
  compositor (KWin aceita regra de janela). Ver achados/09.
* Atalhos globais: exigem o portal `GlobalShortcuts` ou X11.
* Overlay sobre o jogo: só com o jogo em janela sem bordas, não em tela cheia exclusiva.

## E o backend? Converter tudo para .NET 10?
Os assemblies de backend **já rodam no .NET 10** como estão (validado). "Converter para .NET 10"
mudaria só o alvo de compilação, sem ganho funcional, e criaria o problema de manutenção descrito no
ADR-001. Por isso o backend fica binário. A exceção são os poucos pontos Windows-only (ADR-004).

## Consequências
* Maior bloco de trabalho do projeto (Fase 3–4). Ordem: Overlay → Dashboard → demais janelas.
* Bônus: a mesma UI Avalonia roda no Windows e no macOS.
