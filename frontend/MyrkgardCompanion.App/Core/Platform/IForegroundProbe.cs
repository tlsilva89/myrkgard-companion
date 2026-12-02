using Avalonia.Controls;

namespace MyrkgardCompanion.App.Core.Platform;

/// <summary>
/// Diz se o AION 2 está em primeiro plano. Janela do próprio overlay (overlay, detalhamento, eventos)
/// em foco não muda o estado, a menos que o jogo tenha fechado. O Painel em foco conta como "fora do jogo".
/// Implementações: <see cref="Linux.X11ForegroundProbe"/> e <see cref="Windows.Win32ForegroundProbe"/>.
/// </summary>
public interface IForegroundProbe : IDisposable
{
    /// <summary><c>null</c> quando não dá para saber agora (sem janela ativa): quem chama mantém o estado anterior.</summary>
    bool? IsGameInForeground(IReadOnlyCollection<Window> overlayWindows);
}

/// <summary>Como o AION 2 aparece para o sistema de janelas.</summary>
public static class GameIdentity
{
    /// <summary>WM_CLASS no X11. Via Proton o jogo aparece como "steam_app_3393110" (ver .claude/achados/09).</summary>
    public static readonly string[] X11WindowClasses = ["steam_app_3393110", "aion2", "aion"];

    /// <summary>
    /// Nome do processo no Windows, sem extensão, comparado sem caixa. "AION2.exe" é o processo
    /// observado via Proton (achados/09); falta confirmar no Windows nativo.
    /// </summary>
    public static readonly string[] ProcessNames = ["AION2"];
}
