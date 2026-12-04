// Renderiza janelas da UI em modo headless (Skia) para PNG, após N segundos de demo.
// Uso: dotnet run --project tools/ui-snapshot -- <saida.png> [segundos] [overlay|healing|breakdown|boss|dashboard|events] [largura altura]
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.App;
using MyrkgardCompanion.App.Core.Config;
using MyrkgardCompanion.App.Core.Services;
using MyrkgardCompanion.App.Core.Shared;
using MyrkgardCompanion.App.ViewModels;
using MyrkgardCompanion.App.Views;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Infrastructure;

var output = args.Length > 0 ? args[0] : "overlay.png";
var seconds = args.Length > 1 ? double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 4;
var view = args.Length > 2 ? args[2] : "overlay";

var tempConfig = Path.Combine(Path.GetTempPath(), "myrkgard-snapshot-" + Environment.ProcessId);
// Isola a configuração do snapshot (nem a do usuário nem a portátil ao lado do executável são tocadas).
Environment.SetEnvironmentVariable(MyrkgardCompanion.App.Core.Config.ConfigPaths.EnvVar, tempConfig);

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

var services = new ServiceCollection();
services.AddLogging(b => b.ClearProviders().SetMinimumLevel(LogLevel.Warning).AddSimpleConsole());
services.AddMyrkgardBackend(new CompanionOptions { DatabasePath = Path.Combine(tempConfig, "snapshot.db") });
services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
services.AddSingleton<ClipboardService>();
services.AddSingleton<OverlaySettingsStore>();
services.AddSingleton<CustomEventsStore>();
services.AddSingleton<EventsViewModel>();
services.AddSingleton<ScheduleViewModel>();
services.AddSingleton<PetsViewModel>();
services.AddSingleton<OverlayViewModel>();
services.AddSingleton<FightsViewModel>();
services.AddSingleton<TrainingViewModel>();
services.AddSingleton<DashboardViewModel>();

using var sp = services.BuildServiceProvider();
GameDataBootstrap.LoadGameDataAsync(sp).GetAwaiter().GetResult();

if (view == "rift") sp.GetRequiredService<OverlaySettingsStore>().Current.RiftAlertMinutes = 240;

var vm = sp.GetRequiredService<OverlayViewModel>();
if (view == "healing") vm.IsHealingView = true;
if (view == "boss") vm.IsBossOnly = true;
vm.Start(demo: true);
if (view == "room")
{
    sp.GetRequiredService<DemoCombatSource>().Stop();
    sp.GetRequiredService<CombatIngestionService>().ResetCombat();
    var parser = sp.GetRequiredService<MyrkgardCompanion.Infrastructure.Protocol.Aion2PacketParser>();
    parser.EmitPartyLeft(new MyrkgardCompanion.Domain.Events.PartyLeftEvent());
    parser.EmitDungeonRoomUpdated(new MyrkgardCompanion.Domain.Events.DungeonRoomUpdatedEvent(
        RoomId: 404,
        Title: "Templo do Fogo 2500+",
        DungeonId: 3010,
        DungeonLevel: 1,
        LeaderCharacterId: 1001,
        Members:
        [
            new(1001, "Ventania", 21, 45, 2640, 4_520_000, IsReady: true),
            new(1002, "Lâmina", 1, 45, 2580, 4_210_000, IsReady: true),
            new(1003, "Sombra", 13, 45, 2510, 3_980_000, IsReady: false),
            new(1004, "Prece", 25, 45, 2490, 3_760_000, IsReady: true),
        ]));
}

var overlay = new OverlayWindow(
    sp.GetRequiredService<OverlaySettingsStore>(),
    sp.GetRequiredService<ISkillIconService>(),
    sp.GetRequiredService<EventsService>(),
    sp.GetRequiredService<IKiskTimersClient>(),
    sp.GetRequiredService<CustomEventsStore>()) { DataContext = vm };

// Tamanho opcional (4º e 5º argumentos): serve para conferir o layout responsivo em várias larguras.
if (args.Length > 4 && double.TryParse(args[3], out var w) && double.TryParse(args[4], out var h))
{
    overlay.Width = w;
    overlay.Height = h;
}
overlay.Show();
Pump(seconds);

Window target = overlay;
if (view is "dashboard" or "fights" or "training" or "settings" or "about" or "schedule" or "pets")
{
    var vmDash = sp.GetRequiredService<DashboardViewModel>();
    if (view == "fights") sp.GetRequiredService<CombatSessionManager>().CommitCurrentFight(isDemo: true);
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
    var ev = new EventsWindow
    {
        DataContext = new EventsViewModel(
            sp.GetRequiredService<EventsService>(),
            sp.GetRequiredService<IKiskTimersClient>(),
            sp.GetRequiredService<CustomEventsStore>(),
            sp.GetRequiredService<OverlaySettingsStore>()),
    };
    ev.Show();
    Pump(1.5);
    target = ev;
}
if (view == "breakdown" && vm.Rows.Count > 0)
{
    var bd = new BreakdownWindow
    {
        DataContext = new BreakdownViewModel(vm, sp.GetRequiredService<ISkillIconService>(), vm.Rows[0]),
    };
    bd.Show();
    Pump(1.5);
    target = bd;
}

var frame = target.CaptureRenderedFrame() ?? throw new InvalidOperationException("sem frame renderizado");
#pragma warning disable CS0618
frame.Save(output);
#pragma warning restore CS0618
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
