// Renderiza janelas da UI em modo headless (Skia) para PNG, após N segundos de demo.
// Uso: dotnet run --project tools/ui-snapshot -- <saida.png> [segundos] [overlay|healing|breakdown|boss]
using AionFlex.Core.Interfaces;
using AionFlex.Linux.App;
using AionFlex.Linux.App.Services;
using AionFlex.Linux.App.ViewModels;
using AionFlex.Linux.App.Views;
using AionFlex.Linux.Hosting;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var output = args.Length > 0 ? args[0] : "overlay.png";
var seconds = args.Length > 1 ? double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 4;
var view = args.Length > 2 ? args[2] : "overlay";

// Nunca tocar nas preferências reais do usuário
var tempConfig = Path.Combine(Path.GetTempPath(), "myrkgard-snapshot-" + Environment.ProcessId);
Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", tempConfig);

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

var services = new ServiceCollection();
services.AddLogging(b => b.ClearProviders().SetMinimumLevel(LogLevel.Warning).AddSimpleConsole());
services.AddAionFlexPipeline();
services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
services.AddSingleton<OverlaySettingsStore>();
services.AddSingleton<CustomEventsStore>();
services.AddSingleton<ScheduleViewModel>();
services.AddSingleton<PetsViewModel>();
services.AddSingleton<OverlayViewModel>();
services.AddSingleton<DashboardViewModel>();
using var sp = services.BuildServiceProvider();
PipelineStartup.LoadGameDataAsync(sp).GetAwaiter().GetResult();

// view "rift": antecedência grande para o chip de fenda entrar na janela de alerta (rifts são de 3 em 3 h)
if (view == "rift") sp.GetRequiredService<OverlaySettingsStore>().Current.RiftAlertMinutes = 240;

var vm = sp.GetRequiredService<OverlayViewModel>();
if (view == "healing") vm.IsHealingView = true;
if (view == "boss") vm.IsBossOnly = true;
vm.Start(demo: true);
var overlay = new OverlayWindow(sp.GetRequiredService<OverlaySettingsStore>(), sp.GetRequiredService<ISkillIconService>(), sp.GetRequiredService<EventsService>(), sp.GetRequiredService<KiskTimersService>(), sp.GetRequiredService<CustomEventsStore>()) { DataContext = vm };
overlay.Show();
Pump(seconds);


Window target = overlay;
if (view is "dashboard" or "settings" or "about" or "schedule" or "pets")
{
    var vmDash = sp.GetRequiredService<DashboardViewModel>();
    vmDash.Section = view == "dashboard" ? "status" : view;
    if (view == "pets") vmDash.Pets.SetFilterCommand.Execute("all");
    if (view == "schedule" && vmDash.Schedule.Rows.Count == 0)
        foreach (var p0 in new[] { "shugo", "abyss", "cube" }) vmDash.Schedule.AddCommand.Execute(p0);
    var dash = new DashboardWindow { DataContext = vmDash };
    dash.Show();
    Pump(1.5);
    target = dash;
}
if (view == "events")
{
    var ev = new EventsWindow { DataContext = new EventsViewModel(sp.GetRequiredService<EventsService>(), sp.GetRequiredService<KiskTimersService>(), sp.GetRequiredService<CustomEventsStore>(), sp.GetRequiredService<OverlaySettingsStore>()) };
    ev.Show();
    Pump(1.5);
    target = ev;
}
if (view == "breakdown" && vm.Rows.Count > 0)
{
    var bd = new BreakdownWindow { DataContext = new BreakdownViewModel(vm, sp.GetRequiredService<ISkillIconService>(), vm.Rows[0]) };
    bd.Show();
    Pump(1.5);
    target = bd;
}

var frame = target.CaptureRenderedFrame() ?? throw new InvalidOperationException("sem frame renderizado");
frame.Save(output);
Console.WriteLine($"snapshot[{view}]: {Path.GetFullPath(output)} ({frame.PixelSize.Width}x{frame.PixelSize.Height}), linhas={vm.Rows.Count}");
vm.Dispose();
try { Directory.Delete(tempConfig, true); } catch { }

static void Pump(double secs)
{
    var until = DateTime.UtcNow.AddSeconds(secs);
    while (DateTime.UtcNow < until)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Thread.Sleep(50);
    }
    for (var i = 0; i < 30; i++) { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }
}
