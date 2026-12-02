using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using MyrkgardCompanion.App.Core.Config;

namespace MyrkgardCompanion.App.Core.Platform;

/// <summary>
/// Suporte comum às janelas que ficam sobre o jogo (overlay, detalhamento, eventos):
///  * comportamento nativo de overlay pela <see cref="IOverlayWindowInterop"/> do sistema
///    (X11/XWayland: tipo OSD + XShape; Windows: WS_EX_NOACTIVATE + WS_EX_TRANSPARENT);
///  * arrastar/redimensionar feitos pelo app quando o gerenciador de janelas não faz (OSD no KWin);
///  * "ilhas" clicáveis com o resto da janela deixando o mouse passar (click-through);
///  * posição preservada quando a janela some e volta (regra de foco do Alt+Tab).
/// Com --overlay=normal, ou sem suporte nativo, delega tudo ao gerenciador de janelas.
/// </summary>
public sealed class OsdWindowSupport : IDisposable
{
    private readonly Window _window;
    private readonly IOverlayWindowInterop? _native;

    private enum DragKind { None, Move, Resize }
    private DragKind _drag;
    private PixelPoint _startPointer;
    private PixelPoint _startPosition;
    private Size _startSize;
    private bool _disposed;

    // Posição escolhida pelo usuário e correção depois do Show (ver ShowKeepingPosition).
    private PixelPoint _wanted;
    private bool _hasWanted;
    private DispatcherTimer? _settle;
    private int _settleTicks;

    /// <summary>Deve ser chamado no construtor da janela, depois de InitializeComponent e antes do Show.</summary>
    public OsdWindowSupport(Window window)
    {
        _window = window;
        if (AppOptions.Current.OverlayMode == "osd")
            _native = OverlayPlatform.TryAttach(window);
        window.PositionChanged += (_, _) =>
        {
            // Enquanto a janela assenta depois do Show, mexida do gerenciador não é escolha do usuário: desfaz.
            if (_settleTicks > 0)
            {
                if (window.Position != _wanted) window.Position = _wanted;
                return;
            }
            if (window.IsVisible) RememberPosition();
        };
        window.Closed += (_, _) => Dispose();
    }

    public bool IsOsd => _native is not null;
    private bool ManualDrag => _native?.NeedsManualDrag ?? false;

    /// <summary>Última posição escolhida pelo usuário (vale também com a janela escondida).</summary>
    public PixelPoint WantedPosition => _hasWanted ? _wanted : _window.Position;

    /// <summary>Verdadeiro enquanto a janela assenta depois de um Show: não é hora de salvar a posição.</summary>
    public bool IsSettlingPosition => _settleTicks > 0;

    /// <summary>Guarda a posição atual como a escolhida pelo usuário.</summary>
    public void RememberPosition() => SetWantedPosition(_window.Position);

    /// <summary>Define a posição desejada (ex.: a restaurada da configuração).</summary>
    public void SetWantedPosition(PixelPoint position)
    {
        _wanted = position;
        _hasWanted = true;
    }

    /// <summary>
    /// Exibe a janela mantendo a posição. Pela regra de foco o overlay some e volta a cada Alt+Tab, e o
    /// KWin posiciona a janela OSD <b>toda vez que ela é mapeada</b> — no meio da tela —, ignorando a
    /// posição pedida antes do Show (e o hint USPosition de WM_NORMAL_HINTS). Depois de mapeada ela aceita
    /// ser movida: a posição é reposta assim que o gerenciador mexe nela (PositionChanged) e reaplicada
    /// por alguns frames, porque o posicionamento pode chegar depois do Show. Sem isso o overlay reaparecia
    /// no centro e essa posição ainda era salva por cima da escolhida pelo usuário.
    /// </summary>
    public void ShowKeepingPosition()
    {
        if (!_hasWanted)
        {
            _window.Show();
            return;
        }
        _settleTicks = 12; // ~720 ms
        _window.Show();
        _window.Position = _wanted;
        _settle ??= new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Background, (_, _) =>
        {
            if (_window.Position != _wanted) _window.Position = _wanted;
            if (--_settleTicks <= 0) _settle!.Stop();
        });
        _settle.Start();
    }

    /// <summary>Guarda a posição e esconde a janela.</summary>
    public void HideKeepingPosition()
    {
        if (_settleTicks > 0) { _settleTicks = 0; _settle?.Stop(); }
        else RememberPosition();
        _window.Hide();
    }

    public void BeginMove(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed) return;
        if (!ManualDrag) { _window.BeginMoveDrag(e); return; }
        Start(DragKind.Move, e);
    }

    public void BeginResize(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed) return;
        if (!ManualDrag) { _window.BeginResizeDrag(WindowEdge.SouthEast, e); return; }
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

    /// <summary>Só os controles dados recebem mouse; o resto atravessa. Null = janela inteira clicável.</summary>
    public void SetClickableOnly(IReadOnlyList<Control>? islands)
    {
        if (_native is null) return;
        if (islands is null)
        {
            if (_appliedAll) return;
            _appliedAll = true;
            _appliedRects = null;
            _native.SetClickableOnly(null);
            return;
        }
        var s = _window.RenderScaling;
        var rects = new List<PixelRect>();
        foreach (var c in islands)
        {
            var origin = c.TranslatePoint(new Point(0, 0), _window);
            if (origin is null || !c.IsVisible) continue;
            rects.Add(new PixelRect((int)(origin.Value.X * s), (int)(origin.Value.Y * s),
                (int)Math.Ceiling(c.Bounds.Width * s), (int)Math.Ceiling(c.Bounds.Height * s)));
        }
        // Chamado a cada mudança de layout: só vai ao sistema quando a região muda de fato.
        if (!_appliedAll && _appliedRects is not null && _appliedRects.SequenceEqual(rects)) return;
        _appliedAll = false;
        _appliedRects = rects;
        _native.SetClickableOnly(rects);
    }

    private bool _appliedAll;
    private List<PixelRect>? _appliedRects;

    public string Describe() =>
        $"janela={_window.TryGetPlatformHandle()?.HandleDescriptor ?? "?"} modo={_native?.Name ?? "normal"} " +
        $"transparência={_window.ActualTransparencyLevel} escala={_window.RenderScaling}";

    private void Start(DragKind kind, PointerPressedEventArgs e)
    {
        _drag = kind;
        _startPointer = _window.PointToScreen(e.GetPosition(_window));
        _startPosition = _window.Position;
        _startSize = _window.ClientSize;
        e.Pointer.Capture(e.Source as IInputElement);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _settle?.Stop();
        _native?.Dispose();
    }
}
