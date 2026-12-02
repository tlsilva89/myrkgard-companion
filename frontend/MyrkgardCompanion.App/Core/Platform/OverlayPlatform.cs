using Avalonia.Controls;
using MyrkgardCompanion.App.Core.Platform.Linux;
using MyrkgardCompanion.App.Core.Platform.Windows;

namespace MyrkgardCompanion.App.Core.Platform;

/// <summary>
/// Escolhe a implementação nativa conforme o sistema e o tipo de handle da janela
/// ("XID" no X11/XWayland, "HWND" no Windows). Sem suporte (Wayland nativo, headless, macOS)
/// retorna <c>null</c> e as janelas se comportam como janelas topmost comuns.
/// </summary>
public static class OverlayPlatform
{
    /// <summary>Deve ser chamado depois de InitializeComponent e antes do primeiro Show.</summary>
    public static IOverlayWindowInterop? TryAttach(Window window)
    {
        var handle = window.TryGetPlatformHandle();
        if (handle is null) return null;

        if (OperatingSystem.IsWindows() && handle.HandleDescriptor == "HWND")
            return new Win32WindowInterop(window, handle.Handle);

        if (handle.HandleDescriptor == "XID" && X11OverlayInterop.TryOpen() is { } x11)
            return new X11WindowInterop(x11, handle.Handle);

        return null;
    }

    public static IForegroundProbe? CreateForegroundProbe()
    {
        if (OperatingSystem.IsWindows()) return new Win32ForegroundProbe();
        return X11OverlayInterop.TryOpen() is { } x11 ? new X11ForegroundProbe(x11) : null;
    }
}
