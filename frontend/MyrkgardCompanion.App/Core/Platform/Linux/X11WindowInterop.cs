using Avalonia;
using Avalonia.Controls;

namespace MyrkgardCompanion.App.Core.Platform.Linux;

/// <summary>
/// Overlay no X11/XWayland: tipo de janela OSD (acima do jogo fullscreen ativo, sem roubar foco) e
/// click-through por região de input (XShape). O KWin não move janelas OSD, então o arrasto é do app.
/// </summary>
public sealed class X11WindowInterop : IOverlayWindowInterop
{
    private readonly X11OverlayInterop _x11;
    private readonly IntPtr _xid;

    public X11WindowInterop(X11OverlayInterop x11, IntPtr xid)
    {
        _x11 = x11;
        _xid = xid;
        _x11.SetWindowTypes(_xid, "_KDE_NET_WM_WINDOW_TYPE_ON_SCREEN_DISPLAY", "_NET_WM_WINDOW_TYPE_NOTIFICATION");
    }

    public string Name => "x11-osd";
    public bool NeedsManualDrag => true;

    public void SetClickableOnly(IReadOnlyList<PixelRect>? islands)
    {
        if (islands is null)
        {
            _x11.ResetInputRegion(_xid);
            return;
        }
        _x11.SetInputRegion(_xid, islands.Select(r => (r.X, r.Y, r.Width, r.Height)).ToList());
    }

    public void Dispose() => _x11.Dispose();
}

/// <summary>Lê _NET_ACTIVE_WINDOW e o WM_CLASS da janela ativa.</summary>
public sealed class X11ForegroundProbe(X11OverlayInterop x11) : IForegroundProbe
{
    public bool? IsGameInForeground(IReadOnlyCollection<Window> overlayWindows)
    {
        var active = x11.GetActiveWindow();
        if (active == IntPtr.Zero) return null;

        // Janela do overlay ativa (só acontece com --overlay=normal; o tipo OSD não recebe foco): não diz
        // nada sobre o jogo, mantém o estado. O WM_CLASS não serve aqui: todas as janelas do app
        // (inclusive o Painel) compartilham "myrkgardcompanion".
        if (overlayWindows.Any(w => w.TryGetPlatformHandle()?.Handle == active)) return null;
        var cls = x11.GetWindowClass(active);
        return GameIdentity.X11WindowClasses.Any(g => cls.Contains(g, StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose() => x11.Dispose();
}
