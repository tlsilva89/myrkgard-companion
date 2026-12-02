using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using static MyrkgardCompanion.App.Core.Platform.Windows.Win32Native;

namespace MyrkgardCompanion.App.Core.Platform.Windows;

/// <summary>
/// Overlay no Windows. Equivale ao que o X11 faz com o tipo OSD e o XShape:
///  * <c>WS_EX_NOACTIVATE</c>: clicar no overlay não tira o foco do jogo;
///  * <c>WS_EX_LAYERED | WS_EX_TRANSPARENT</c>: o mouse atravessa a janela.
///
/// O Win32 não tem região de input por retângulo como o XShape. Para manter as "ilhas" clicáveis
/// (ex.: o cadeado), um timer acompanha o cursor: sobre uma ilha a janela volta a receber mouse,
/// fora dela fica transparente. O arrasto e o redimensionamento ficam com o próprio Windows.
/// </summary>
public sealed class Win32WindowInterop : IOverlayWindowInterop
{
    private readonly Window _window;
    private readonly IntPtr _hwnd;
    private readonly DispatcherTimer _hover = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private IReadOnlyList<PixelRect>? _islands;
    private bool _clickThrough;

    public Win32WindowInterop(Window window, IntPtr hwnd)
    {
        _window = window;
        _hwnd = hwnd;
        _hover.Tick += (_, _) => UpdateFromCursor();
        ApplyBaseStyle();
        // O Avalonia pode reescrever o estilo estendido ao mostrar a janela: reaplica no Opened.
        window.Opened += (_, _) =>
        {
            ApplyBaseStyle();
            SetClickThrough(_clickThrough, force: true);
        };
    }

    public string Name => "win32";
    public bool NeedsManualDrag => false;

    public void SetClickableOnly(IReadOnlyList<PixelRect>? islands)
    {
        _islands = islands;
        if (islands is null)
        {
            _hover.Stop();
            SetClickThrough(false);
            return;
        }
        UpdateFromCursor();
        _hover.Start();
    }

    private void UpdateFromCursor()
    {
        if (_islands is null) return;
        if (!GetCursorPos(out var p) || !ScreenToClient(_hwnd, ref p)) return;
        var overIsland = _islands.Any(r => r.Contains(new PixelPoint(p.X, p.Y)));
        SetClickThrough(!overIsland);
    }

    private void ApplyBaseStyle()
    {
        var ex = GetExStyle(_hwnd);
        var wanted = ex | WS_EX_NOACTIVATE | WS_EX_LAYERED;
        if (wanted != ex) SetExStyle(_hwnd, wanted);
        // Janela layered sem atributos fica invisível; alpha 255 mantém a transparência por pixel do Avalonia.
        SetLayeredWindowAttributes(_hwnd, 0, 255, LWA_ALPHA);
    }

    private void SetClickThrough(bool on, bool force = false)
    {
        if (on == _clickThrough && !force) return;
        _clickThrough = on;
        var ex = GetExStyle(_hwnd);
        var next = on ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT;
        if (next != ex) SetExStyle(_hwnd, next);
    }

    public void Dispose() => _hover.Stop();
}

/// <summary>Janela em primeiro plano via GetForegroundWindow → processo dono.</summary>
public sealed class Win32ForegroundProbe : IForegroundProbe
{
    private IntPtr _lastHwnd;
    private bool _lastResult;

    public bool? IsGameInForeground(IReadOnlyCollection<Window> overlayWindows)
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;
        // Uma janela do overlay em foco não diz nada sobre o jogo: mantém o estado enquanto o AION 2
        // estiver rodando. Se o jogo fechou, o Windows pode ter passado o foco para o overlay (topmost):
        // aí esconde. O Painel (mesmo processo, mas não é overlay) em foco esconde o overlay.
        if (overlayWindows.Any(w => w.TryGetPlatformHandle()?.Handle == hwnd))
            return IsGameRunning() ? null : false;
        if (hwnd == _lastHwnd) return _lastResult;

        GetWindowThreadProcessId(hwnd, out var pid);
        var result = IsGameProcess((int)pid);
        _lastHwnd = hwnd;
        _lastResult = result;
        return result;
    }

    private static bool IsGameRunning()
    {
        foreach (var name in GameIdentity.ProcessNames)
        {
            var found = Process.GetProcessesByName(name);
            var any = found.Length > 0;
            foreach (var p in found) p.Dispose();
            if (any) return true;
        }
        return false;
    }

    private static bool IsGameProcess(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return GameIdentity.ProcessNames.Any(n => string.Equals(p.ProcessName, n, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false; // processo já terminou ou sem acesso
        }
    }

    public void Dispose() { }
}
