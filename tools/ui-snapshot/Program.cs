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
services.AddSingleton<OverlayViewModel>();
using var sp = services.BuildServiceProvider();
PipelineStartup.LoadGameDataAsync(sp).GetAwaiter().GetResult();

var vm = sp.GetRequiredService<OverlayViewModel>();
if (view == "healing") vm.IsHealingView = true;
if (view == "boss") vm.IsBossOnly = true;
vm.Start(demo: true);
var overlay = new OverlayWindow(sp.GetRequiredService<OverlaySettingsStore>(), sp.GetRequiredService<ISkillIconService>()) { DataContext = vm };
overlay.Show();
Pump(seconds);

if (view == "banner")
{
    // Banner sintético (não há chefe real no demo): prova o visual do guia + enrage bloqueado (Pro).
    var now = new AionFlex.Core.BossGuides.BossGuideMechanic("demo", new[] { 0 },
        "Explosão Arcana", "Saia da área marcada no chão — dano fatal.", AionFlex.Core.BossGuides.BossGuideSeverity.Wipe, 6000);
    var next = new List<AionFlex.Core.BossGuides.BossGuideUpcoming>
    {
        new(new AionFlex.Core.BossGuides.BossGuideMechanic("a", new[] { 0 }, "Investida", "Desvie para o lado", AionFlex.Core.BossGuides.BossGuideSeverity.Dodge, 3000), 4000),
        new(new AionFlex.Core.BossGuides.BossGuideMechanic("b", new[] { 0 }, "Conjuração de adds", "Foque os invocados", AionFlex.Core.BossGuides.BossGuideSeverity.Dodge, 3000), 11000),
    };
    var guide = new AionFlex.Core.BossGuides.BossGuideView(now, next, null, 0);
    var enrage = new AionFlex.Core.Combat.EnrageTimerView(true, true, "Enrage timer · Pro", AionFlex.Core.Combat.EnrageTimerTone.Locked);
    vm.Banner.Apply(new BossEncounter(guide, enrage));
    Pump(1.0);
}

Window target = overlay;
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
