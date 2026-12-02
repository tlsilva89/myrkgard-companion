using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using MyrkgardCompanion.App.Core.Config;

namespace MyrkgardCompanion.App.Core.Layout;

/// <summary>
/// Suporte comum às janelas que ficam sobre o jogo (overlay, detalhamento...):
///  * no X11/XWayland, define o tipo OSD antes do map (acima do jogo fullscreen ativo, sem roubar foco);
///  * arrastar/redimensionar feitos pelo app (o KWin não move janelas "especiais");
///  * região de input (click-through) via XShape.
/// Fora do modo OSD (--overlay=normal ou sem X11) delega ao gerenciador de janelas.
/// </summary>
public sealed class OsdWindowSupport : IDisposable
{
    private readonly Window _window;
    private readonly X11OverlayInterop? _x11;
    private readonly IntPtr _xid;

    private enum DragKind { None, Move, Resize }
    private DragKind _drag;
    private PixelPoint _startPointer;
    private PixelPoint _startPosition;
    private Size _startSize;

    /// <summary>Deve ser chamado no construtor da janela, depois de InitializeComponent e antes do Show.</summary>
    public OsdWindowSupport(Window window)
    {
        _window = window;
        var handle = window.TryGetPlatformHandle();
        if (handle?.HandleDescriptor == "XID" && AppOptions.Current.OverlayMode == "osd")
        {
            _x11 = X11OverlayInterop.TryOpen();
            if (_x11 is not null)
            {
                _xid = handle.Handle;
                _x11.SetWindowTypes(_xid, "_KDE_NET_WM_WINDOW_TYPE_ON_SCREEN_DISPLAY", "_NET_WM_WINDOW_TYPE_NOTIFICATION");
            }
        }
        window.Closed += (_, _) => Dispose();
    }

    public bool IsOsd => _x11 is not null;

    public void BeginMove(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed) return;
        if (!IsOsd) { _window.BeginMoveDrag(e); return; }
        Start(DragKind.Move, e);
    }

    public void BeginResize(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed) return;
        if (!IsOsd) { _window.BeginResizeDrag(WindowEdge.SouthEast, e); return; }
        Start(DragKind.Resize, e);
        e.Handled = true;
    }

    public void OnPointerMoved(PointerEventArgs e)
    {
        if (_drag == DragKind.None) return;
        var p = _window.PointToScreen(e.GetPosition(_window));
        if (_drag == DragKind.Move)
        {
            _window.Position = new PixelPoint(_startPosition.X + p.X - _startPointer.X, _startPosition.Y + p.Y - _startPointer.Y);
        }
        else
        {
            var s = _window.RenderScaling;
            _window.Width = Math.Max(_window.MinWidth, _startSize.Width + (p.X - _startPointer.X) / s);
            _window.Height = Math.Max(_window.MinHeight, _startSize.Height + (p.Y - _startPointer.Y) / s);
        }
    }

    /// <summary>Retorna true se um arrasto terminou (bom momento para salvar posição/tamanho).</summary>
    public bool OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_drag == DragKind.None) return false;
        _drag = DragKind.None;
        e.Pointer.Capture(null);
        return true;
    }

    /// <summary>Só os controles dados recebem mouse; o resto atravessa. Lista vazia/null = janela inteira clicável.</summary>
    public void SetClickableOnly(IReadOnlyList<Control>? islands)
    {
        if (_x11 is null) return;
        if (islands is null)
        {
            _x11.ResetInputRegion(_xid);
            return;
        }
        var s = _window.RenderScaling;
        var rects = new List<(int, int, int, int)>();
        foreach (var c in islands)
        {
            var origin = c.TranslatePoint(new Point(0, 0), _window);
            if (origin is null || !c.IsVisible) continue;
            rects.Add(((int)(origin.Value.X * s), (int)(origin.Value.Y * s),
                (int)Math.Ceiling(c.Bounds.Width * s), (int)Math.Ceiling(c.Bounds.Height * s)));
        }
        _x11.SetInputRegion(_xid, rects);
    }

    public string Describe() =>
        $"janela={_window.TryGetPlatformHandle()?.HandleDescriptor ?? "?"} modo={(IsOsd ? "osd" : "normal")} " +
        $"transparência={_window.ActualTransparencyLevel} escala={_window.RenderScaling}";

    private void Start(DragKind kind, PointerPressedEventArgs e)
    {
        _drag = kind;
        _startPointer = _window.PointToScreen(e.GetPosition(_window));
        _startPosition = _window.Position;
        _startSize = _window.ClientSize;
        e.Pointer.Capture(e.Source as IInputElement);
    }

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _x11?.Dispose();
    }
}
