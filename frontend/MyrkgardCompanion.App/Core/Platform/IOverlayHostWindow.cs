namespace MyrkgardCompanion.App.Core.Platform;

/// <summary>
/// Janela que fica sobre o jogo (overlay, detalhamento, eventos) e some/volta com o foco do AION 2.
/// Expõe o <see cref="OsdWindowSupport"/> para que o overlay esconda e exiba o conjunto preservando a
/// posição de cada uma.
/// </summary>
public interface IOverlayHostWindow
{
    OsdWindowSupport Osd { get; }
}
