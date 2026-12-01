// Uso: dotnet run --project tools/ui-snapshot -- <saida.png> [segundos-de-demo]
using AionFlex.Linux.App;
using AionFlex.Linux.App.Services;
using AionFlex.Linux.App.ViewModels;
using AionFlex.Linux.App.Views;
using AionFlex.Linux.Hosting;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var output = args.Length > 0 ? args[0] : "overlay.png";
var seconds = args.Length > 1 ? double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 4;

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

var services = new ServiceCollection();
services.AddLogging(b => b.ClearProviders().SetMinimumLevel(LogLevel.Warning).AddSimpleConsole());
services.AddAionFlexPipeline();
services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
services.AddSingleton<OverlayViewModel>();
using var sp = services.BuildServiceProvider();

var vm = sp.GetRequiredService<OverlayViewModel>();
vm.Start(demo: true);
var window = new OverlayWindow { DataContext = vm };
window.Show();

var until = DateTime.UtcNow.AddSeconds(seconds);
while (DateTime.UtcNow < until)
{
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick(); // avança o relógio de animações/transições
    Thread.Sleep(50);
}
for (var i = 0; i < 30; i++) { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }

var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("sem frame renderizado");
frame.Save(output);
Console.WriteLine($"snapshot: {Path.GetFullPath(output)} ({frame.PixelSize.Width}x{frame.PixelSize.Height}), linhas={vm.Rows.Count}");
vm.Dispose();
