using Avalonia;
using MyrkgardCompanion.App.Core.Config;

namespace MyrkgardCompanion.App;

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
