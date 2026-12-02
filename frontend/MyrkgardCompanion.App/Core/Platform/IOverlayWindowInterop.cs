using Avalonia;

namespace MyrkgardCompanion.App.Core.Platform;

/// <summary>
/// Comportamento nativo de uma janela que fica sobre o jogo (overlay, detalhamento, eventos):
/// não roubar foco e deixar o mouse atravessar fora das "ilhas" clicáveis.
/// Implementações: <see cref="Linux.X11WindowInterop"/> (X11/XWayland) e <see cref="Windows.Win32WindowInterop"/>.
/// </summary>
public interface IOverlayWindowInterop : IDisposable
{
    /// <summary>Nome curto para diagnóstico ("x11-osd", "win32").</summary>
    string Name { get; }

    /// <summary>
    /// Verdadeiro quando o gerenciador de janelas não move a janela sozinho e o app precisa fazer o
    /// arrasto/redimensionamento (caso do tipo OSD no KWin).
    /// </summary>
    bool NeedsManualDrag { get; }

    /// <summary>
    /// Só os retângulos dados (pixels físicos, relativos à área cliente) recebem mouse; o resto atravessa
    /// para a janela de baixo. <c>null</c> = janela inteira clicável; lista vazia = nada clicável.
    /// </summary>
    void SetClickableOnly(IReadOnlyList<PixelRect>? islands);
}
