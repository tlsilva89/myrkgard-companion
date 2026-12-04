using Avalonia;
using MyrkgardCompanion.App.Core.Config;

namespace MyrkgardCompanion.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // O console do Windows não usa UTF-8 por padrão (logs com acento sairiam quebrados).
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        AppOptions.Parse(args);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
