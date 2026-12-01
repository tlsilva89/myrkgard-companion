using System.ComponentModel;
using AionFlex.Linux.App.Services;
using AionFlex.Linux.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace AionFlex.Linux.App.Views;

/// <summary>
/// Overlay de DPS. Porta do OverlayWindow.xaml.cs original (WS_EX_LAYERED|TRANSPARENT|NOACTIVATE + TopmostKeeper)
/// para X11/XWayland: tipo de janela OSD (acima do jogo em tela cheia, sem roubar foco) e click-through
/// via XShape quando travado, mantendo só o cadeado clicável (como o OverlayUnlockButtonWindow original).
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly X11OverlayInterop? _x11;
    private readonly IntPtr _xid;
    private readonly bool _osd;

    private enum DragKind { None, Move, Resize }
    private DragKind _drag;
    private PixelPoint _dragStartPointer;
    private PixelPoint _dragStartPosition;
    private Size _dragStartSize;

    public OverlayWindow()
    {
        InitializeComponent();

        // A janela nativa já existe aqui (antes do Show/map): é o momento de definir o tipo.
        var handle = TryGetPlatformHandle();
        if (handle?.HandleDescriptor == "XID" && AppOptions.Current.OverlayMode == "osd")
        {
            _x11 = X11OverlayInterop.TryOpen();
            if (_x11 is not null)
            {
                _xid = handle.Handle;
                _x11.SetWindowTypes(_xid, "_KDE_NET_WM_WINDOW_TYPE_ON_SCREEN_DISPLAY", "_NET_WM_WINDOW_TYPE_NOTIFICATION");
                _osd = true;
            }
        }

        Opened += (_, _) => { LogPlatform(); ApplyInputRegion(); };
        SizeChanged += (_, _) => ApplyInputRegion();
        Closed += (_, _) => _x11?.Dispose();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is INotifyPropertyChanged npc)
                npc.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(OverlayViewModel.IsLocked))
                        Avalonia.Threading.Dispatcher.UIThread.Post(ApplyInputRegion, Avalonia.Threading.DispatcherPriority.Render);
                };
        };
    }

    private bool Locked => (DataContext as OverlayViewModel)?.IsLocked ?? false;

    /// <summary>Travado: só o botão de cadeado recebe mouse; o resto atravessa para o jogo.</summary>
    private void ApplyInputRegion()
    {
        if (_x11 is null) return;
        if (!Locked)
        {
            _x11.ResetInputRegion(_xid);
            return;
        }
        var lockButton = this.FindControl<Button>("LockButton");
        var origin = lockButton?.TranslatePoint(new Point(0, 0), this);
        if (lockButton is null || origin is null)
        {
            _x11.SetInputRegion(_xid, []);
            return;
        }
        var s = RenderScaling;
        _x11.SetInputRegion(_xid,
        [
            ((int)(origin.Value.X * s), (int)(origin.Value.Y * s),
             (int)Math.Ceiling(lockButton.Bounds.Width * s), (int)Math.Ceiling(lockButton.Bounds.Height * s)),
        ]);
    }

    // ---- arrastar / redimensionar -------------------------------------------------------------
    // Janelas OSD não podem ser movidas pelo gerenciador (KWin: isSpecialWindow → !isMovable),
    // então movemos nós mesmos. Fora do modo OSD usa o move/resize nativo do WM.

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Locked || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (!_osd) { BeginMoveDrag(e); return; }
        StartDrag(DragKind.Move, e);
    }

    private void OnResizePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Locked || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (!_osd) { BeginResizeDrag(WindowEdge.SouthEast, e); return; }
        StartDrag(DragKind.Resize, e);
        e.Handled = true;
    }

    private void StartDrag(DragKind kind, PointerPressedEventArgs e)
    {
        _drag = kind;
        _dragStartPointer = this.PointToScreen(e.GetPosition(this));
        _dragStartPosition = Position;
        _dragStartSize = ClientSize;
        e.Pointer.Capture(e.Source as IInputElement);
    }

    private void OnDragPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_drag != DragKind.Move) return;
        var p = this.PointToScreen(e.GetPosition(this));
        Position = new PixelPoint(_dragStartPosition.X + p.X - _dragStartPointer.X, _dragStartPosition.Y + p.Y - _dragStartPointer.Y);
    }

    private void OnResizePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_drag != DragKind.Resize) return;
        var p = this.PointToScreen(e.GetPosition(this));
        var s = RenderScaling;
        Width = Math.Max(MinWidth, _dragStartSize.Width + (p.X - _dragStartPointer.X) / s);
        Height = Math.Max(MinHeight, _dragStartSize.Height + (p.Y - _dragStartPointer.Y) / s);
    }

    private void OnDragPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_drag == DragKind.None) return;
        _drag = DragKind.None;
        e.Pointer.Capture(null);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    // Registro para o spike B-021.
    private void LogPlatform()
    {
        var handle = TryGetPlatformHandle();
        Console.WriteLine($"[overlay] janela={handle?.HandleDescriptor ?? "?"} xid=0x{handle?.Handle.ToInt64():x} " +
                          $"modo={(_osd ? "osd" : "normal")} XDG_SESSION_TYPE={Environment.GetEnvironmentVariable("XDG_SESSION_TYPE")} " +
                          $"transparência={ActualTransparencyLevel} topmost={Topmost} escala={RenderScaling}");
    }
}

/// <summary>Conversores pequenos de bool usados pela janela.</summary>
public static class BoolGlyph
{
    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex)).ToImmutable();

    // Selo de modo: verde = ao vivo, azul = demonstração
    public static readonly IValueConverter ModeDot =
        new FuncValueConverter<bool, IBrush>(demo => demo ? B("#FF5B9BFF") : B("#FF3DFF8A"));
    public static readonly IValueConverter ModePill =
        new FuncValueConverter<bool, IBrush>(demo => demo ? B("#1F5B9BFF") : B("#1F3DFF8A"));
    public static readonly IValueConverter ModeStroke =
        new FuncValueConverter<bool, IBrush>(demo => demo ? B("#665B9BFF") : B("#663DFF8A"));
    public static readonly IValueConverter ModeText =
        new FuncValueConverter<bool, IBrush>(demo => demo ? B("#FFB9D3FF") : B("#FFB8FFD2"));

    public static readonly IValueConverter StatusBrush =
        new FuncValueConverter<bool, IBrush>(error => error ? B("#FFE86A78") : B("#66E3C98C"));
}
