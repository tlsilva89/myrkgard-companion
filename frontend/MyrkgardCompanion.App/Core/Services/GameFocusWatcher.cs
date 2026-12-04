using Avalonia.Controls;
using Avalonia.Threading;
using MyrkgardCompanion.App.Core.Platform;

namespace MyrkgardCompanion.App.Core.Services;

/// <summary>
/// Observa a janela em primeiro plano e diz se o AION 2 está em foco. Regra do produto:
/// o overlay só aparece com o jogo em foco (some no Alt+Tab e também quando o Painel está na frente).
///
/// A implementação depende do sistema (<see cref="IForegroundProbe"/>): X11/XWayland lê
/// `_NET_ACTIVE_WINDOW` + `WM_CLASS`; Windows lê o processo da janela em primeiro plano.
/// </summary>
public sealed class GameFocusWatcher : IDisposable
{
    private readonly IForegroundProbe? _probe;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly List<Window> _overlayWindows = new();
    private bool? _state;

    public GameFocusWatcher()
    {
        _probe = OverlayPlatform.CreateForegroundProbe();
        _timer.Tick += (_, _) => Poll();
    }

    /// <summary>Falso quando o sistema não permite saber o foco (ex.: Wayland nativo): aí o overlay fica sempre visível.</summary>
    public bool IsAvailable => _probe is not null;

    /// <summary>Último estado conhecido (falso até a primeira leitura).</summary>
    public bool IsGameFocused => _state ?? false;

    /// <summary>Disparado na primeira leitura e a cada mudança.</summary>
    public event EventHandler<bool>? FocusChanged;

    /// <summary>Janelas do overlay: com uma delas em foco, o jogo continua contando como "em foco".</summary>
    public void Track(Window window)
    {
        if (_overlayWindows.Contains(window)) return;
        _overlayWindows.Add(window);
        window.Closed += (_, _) => _overlayWindows.Remove(window);
    }

    public void Start()
    {
        if (!IsAvailable) return;
        Poll();
        _timer.Start();
    }

    private void Poll()
    {
        if (_probe?.IsGameInForeground(_overlayWindows) is not { } focused) return;
        if (focused == _state) return;
        _state = focused;
        FocusChanged?.Invoke(this, focused);
    }

    public void Dispose()
    {
        _timer.Stop();
        _probe?.Dispose();
    }
}
