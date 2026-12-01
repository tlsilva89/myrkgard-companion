using Avalonia;

namespace AionFlex.Linux.App;

/// <summary>
/// Opções de linha de comando:
///   --demo     combate fictício (sem jogo e sem CAP_NET_RAW)
///   --verbose  logs Debug no terminal
///   --overlay=osd|normal   osd (padrão): tipo OSD no X11, fica acima do jogo em tela cheia e não rouba foco;
///                          normal: janela comum "sempre no topo" (move/resize pelo gerenciador de janelas)
/// Sem --demo tenta captura ao vivo; se faltar permissão, cai para demo com aviso na tela.
/// </summary>
public sealed record AppOptions(bool Demo, bool Verbose, string OverlayMode)
{
    public static AppOptions Current { get; private set; } = new(false, false, "osd");

    public static void Parse(string[] args)
    {
        var a = new HashSet<string>(args);
        var mode = args.FirstOrDefault(x => x.StartsWith("--overlay=", StringComparison.Ordinal))?["--overlay=".Length..] ?? "osd";
        Current = new AppOptions(a.Contains("--demo"), a.Contains("--verbose"), mode is "normal" ? "normal" : "osd");
    }
}

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        AppOptions.Parse(args);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
