using System.Runtime.InteropServices;

namespace MyrkgardCompanion.App.Core.Platform.Linux;

/// <summary>
/// Equivalentes X11 (via XWayland) do que o overlay original fazia com user32
/// (SetWindowLong WS_EX_LAYERED|TRANSPARENT|NOACTIVATE + TopmostKeeper). Ver achados/04-B e 09.
///
///  * Tipo de janela OSD/notificação: o KWin coloca acima de janela fullscreen ATIVA (o jogo) e não
///    dá foco ao overlay. "Manter acima" comum fica ABAIXO de um fullscreen ativo.
///  * Região de input (XShape ShapeInput): click-through com "ilhas" clicáveis (ex.: cadeado).
///
/// Usa conexão Xlib própria (propriedades e shape são estado do servidor; valem para qualquer cliente).
/// </summary>
public sealed class X11OverlayInterop : IDisposable
{
    private const string LibX11 = "libX11.so.6";
    private const string LibXext = "libXext.so.6";
    private const int PropModeReplace = 0;
    private const int ShapeInput = 2;
    private const int ShapeSet = 0;
    private const int Unsorted = 0;
    private static readonly IntPtr XA_ATOM = 4;

    private readonly IntPtr _display;

    private X11OverlayInterop(IntPtr display) => _display = display;

    /// <summary>Null se não houver DISPLAY/libX11 (ex.: backend Wayland nativo ou headless).</summary>
    public static X11OverlayInterop? TryOpen()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) return null;
        try
        {
            var d = XOpenDisplay(IntPtr.Zero);
            return d == IntPtr.Zero ? null : new X11OverlayInterop(d);
        }
        catch (DllNotFoundException) { return null; }
    }

    /// <summary>Define _NET_WM_WINDOW_TYPE (deve ocorrer antes de mapear a janela).</summary>
    public void SetWindowTypes(IntPtr window, params string[] typeAtoms)
    {
        var atoms = typeAtoms.Select(a => XInternAtom(_display, a, false)).ToArray();
        XChangeProperty(_display, window, XInternAtom(_display, "_NET_WM_WINDOW_TYPE", false), XA_ATOM, 32,
            PropModeReplace, atoms, atoms.Length);
        XFlush(_display);
    }

    /// <summary>Restringe a área que recebe mouse aos retângulos dados (pixels físicos). Vazio = tudo atravessa.</summary>
    public void SetInputRegion(IntPtr window, IReadOnlyList<(int X, int Y, int W, int H)> rects)
    {
        var xr = rects.Select(r => new XRectangle
        {
            x = (short)r.X, y = (short)r.Y, width = (ushort)Math.Max(0, r.W), height = (ushort)Math.Max(0, r.H),
        }).ToArray();
        XShapeCombineRectangles(_display, window, ShapeInput, 0, 0, xr, xr.Length, ShapeSet, Unsorted);
        XFlush(_display);
    }

    /// <summary>Volta a região de input ao padrão (janela inteira clicável).</summary>
    public void ResetInputRegion(IntPtr window)
    {
        XShapeCombineMask(_display, window, ShapeInput, 0, 0, IntPtr.Zero, ShapeSet);
        XFlush(_display);
    }

    /// <summary>Janela ativa agora (lê _NET_ACTIVE_WINDOW da raiz). IntPtr.Zero se não houver.</summary>
    public IntPtr GetActiveWindow()
    {
        var root = XDefaultRootWindow(_display);
        var atom = XInternAtom(_display, "_NET_ACTIVE_WINDOW", true);
        if (atom == IntPtr.Zero) return IntPtr.Zero;

        if (XGetWindowProperty(_display, root, atom, 0, 1, false, XA_WINDOW,
                out _, out var format, out var count, out _, out var data) != 0 || data == IntPtr.Zero)
            return IntPtr.Zero;
        try
        {
            if (count < 1 || format != 32) return IntPtr.Zero;
            return Marshal.ReadIntPtr(data);
        }
        finally { XFree(data); }
    }

    /// <summary>WM_CLASS da janela (a "classe", 2º campo). Vazio se não der para ler.</summary>
    public string GetWindowClass(IntPtr window)
    {
        if (window == IntPtr.Zero) return string.Empty;
        if (XGetClassHint(_display, window, out var hint) == 0) return string.Empty;
        try
        {
            return hint.res_class != IntPtr.Zero ? Marshal.PtrToStringAnsi(hint.res_class) ?? string.Empty : string.Empty;
        }
        finally
        {
            if (hint.res_name != IntPtr.Zero) XFree(hint.res_name);
            if (hint.res_class != IntPtr.Zero) XFree(hint.res_class);
        }
    }

    public void Dispose() => XCloseDisplay(_display);

    [StructLayout(LayoutKind.Sequential)]
    private struct XClassHint
    {
        public IntPtr res_name;
        public IntPtr res_class;
    }

    private static readonly IntPtr XA_WINDOW = 33;

    [DllImport(LibX11)] private static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport(LibX11)] private static extern int XFree(IntPtr data);
    [DllImport(LibX11)] private static extern int XGetClassHint(IntPtr display, IntPtr window, out XClassHint hint);
    [DllImport(LibX11)]
    private static extern int XGetWindowProperty(IntPtr display, IntPtr window, IntPtr property, long offset,
        long length, bool delete, IntPtr reqType, out IntPtr actualType, out int actualFormat,
        out IntPtr nItems, out IntPtr bytesAfter, out IntPtr prop);

    [StructLayout(LayoutKind.Sequential)]
    private struct XRectangle
    {
        public short x, y;
        public ushort width, height;
    }

    [DllImport(LibX11)] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport(LibX11)] private static extern int XCloseDisplay(IntPtr display);
    [DllImport(LibX11)] private static extern int XFlush(IntPtr display);
    [DllImport(LibX11)] private static extern IntPtr XInternAtom(IntPtr display, string name, bool onlyIfExists);
    [DllImport(LibX11)]
    private static extern int XChangeProperty(IntPtr display, IntPtr window, IntPtr property, IntPtr type, int format,
        int mode, IntPtr[] data, int nelements);
    [DllImport(LibXext)]
    private static extern void XShapeCombineRectangles(IntPtr display, IntPtr window, int destKind, int xOff, int yOff,
        XRectangle[] rectangles, int nRects, int op, int ordering);
    [DllImport(LibXext)]
    private static extern void XShapeCombineMask(IntPtr display, IntPtr window, int destKind, int xOff, int yOff,
        IntPtr pixmap, int op);
}
