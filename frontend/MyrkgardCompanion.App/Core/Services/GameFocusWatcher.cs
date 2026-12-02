using Avalonia.Controls;
using Avalonia.Threading;
using MyrkgardCompanion.App.Core.Layout;

namespace MyrkgardCompanion.App.Core.Services;

/// <summary>
/// Observa qual janela está em foco e diz se o jogo (ou uma janela nossa) está na frente.
/// Serve para os overlays sumirem no Alt+Tab e voltarem ao entrar no jogo.
///
/// Comportamento inspirado no QuestLog-Linux ("os overlays só aparecem com o jogo em foco");
/// a implementação é própria: lê `_NET_ACTIVE_WINDOW` e o `WM_CLASS` pelo X11/XWayland.
/// O AION 2 via Proton aparece como WM_CLASS "steam_app_3393110" (ver .claude/achados/09).
/// </summary>
public sealed class GameFocusWatcher : IDisposable
{
    private static readonly string[] GameClasses = ["steam_app_3393110", "aion2", "aion"];
    /// <summary>Todas as janelas do Myrkgard compartilham esta WM_CLASS (vem do AssemblyName).</summary>
    private const string OwnClass = "myrkgardcompanion";

    private readonly X11OverlayInterop? _x11;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly List<Window> _ownWindows = new();

    public GameFocusWatcher()
    {
        _x11 = X11OverlayInterop.TryOpen();
        _timer.Tick += (_, _) => Poll();
    }

    /// <summary>Falso quando não há X11 (sem como saber o foco): nesse caso nada é escondido.</summary>
    public bool IsAvailable => _x11 is not null;

    /// <summary>Verdadeiro quando o jogo está em primeiro plano, ou quando uma janela nossa está.</summary>
    public bool IsGameOrAppFocused { get; private set; } = true;

    public event EventHandler<bool>? FocusChanged;

    /// <summary>Janelas do Myrkgard: com uma delas em foco, os overlays continuam visíveis.</summary>
    public void Track(Window window)
    {
        _ownWindows.Add(window);
        window.Closed += (_, _) => _ownWindows.Remove(window);
    }

    public void Start()
    {
        if (IsAvailable) _timer.Start();
    }

    private void Poll()
    {
        if (_x11 is null) return;
        var active = _x11.GetActiveWindow();
        if (active == IntPtr.Zero) return; // sem janela ativa: mantém o estado atual

        var cls = _x11.GetWindowClass(active);
        var focused = _ownWindows.Any(w => w.TryGetPlatformHandle()?.Handle == active)
                      || cls.Contains(OwnClass, StringComparison.OrdinalIgnoreCase)
                      || GameClasses.Any(g => cls.Contains(g, StringComparison.OrdinalIgnoreCase));

        if (focused == IsGameOrAppFocused) return;
        IsGameOrAppFocused = focused;
        FocusChanged?.Invoke(this, focused);
    }

    public void Dispose()
    {
        _timer.Stop();
        _x11?.Dispose();
    }
}
