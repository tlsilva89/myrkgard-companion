namespace MyrkgardCompanion.App.Core.Config;

/// <summary>
/// Opções de linha de comando:
///   --demo               combate simulado (sem jogo e sem CAP_NET_RAW)
///   --verbose            logs Debug no terminal
///   --overlay=osd|normal osd (padrão): tipo OSD no X11; normal: janela topmost comum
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
