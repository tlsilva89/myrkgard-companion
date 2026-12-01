// AionFlex.Linux.Probe — host headless (terminal) do pipeline original.
//
//   libpcap → LinuxPcapCaptureService → PacketParserFacade → CombatIngestionService → DataRepository → DpsCalculator
//
// Uso:
//   --self-test        valida carga de dados + caminho repositório→calculadora (sem root)
//   --list-devices     interfaces libpcap e quais serão usadas ([x])
//   --demo             combate fictício (sem jogo, sem root)
//   (sem flags)        captura ao vivo; requer CAP_NET_RAW/CAP_NET_ADMIN (tools/linux/grant-capture.sh)
//   --events           imprime cada evento de dano   --verbose  logs Debug
//   --capture=original usa o NpcapCaptureService do app (comparação)

using AionFlex.Core.Interfaces;
using AionFlex.Core.Models;
using AionFlex.Linux.Hosting;
using AionFlex.Linux.Platform.Capture;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharpPcap.LibPcap;

var argv = new HashSet<string>(args);

if (argv.Contains("--list-devices"))
{
    var chosen = LinuxPcapCaptureService.SelectDevices(LibPcapLiveDeviceList.Instance,
        Environment.GetEnvironmentVariable(LinuxPcapCaptureService.InterfacesEnvVar)).Select(d => d.Name).ToHashSet();
    foreach (var d in LibPcapLiveDeviceList.Instance)
        Console.WriteLine($"{(chosen.Contains(d.Name) ? "[x]" : "[ ]")} {d.Name,-18} loopback={d.Loopback,-5} {d.Description}");
    return 0;
}

var services = new ServiceCollection();
services.AddLogging(b => b.ClearProviders()
    .SetMinimumLevel(argv.Contains("--verbose") ? LogLevel.Debug : LogLevel.Information)
    .AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; }));
services.AddAionFlexPipeline(new PipelineOptions { UseOriginalCapture = argv.Contains("--capture=original") });

using var sp = services.BuildServiceProvider();
await PipelineStartup.LoadGameDataAsync(sp);
var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Probe");
var calc = sp.GetRequiredService<IDpsCalculator>();
var ingestion = sp.GetRequiredService<CombatIngestionService>();
log.LogInformation("Runtime {Rt} em {Os}; captura={Capture}", Environment.Version,
    System.Runtime.InteropServices.RuntimeInformation.OSDescription, ingestion.Capture.GetType().Name);

if (argv.Contains("--self-test"))
    return SelfTest();

if (argv.Contains("--events"))
    ingestion.EventIngested += (_, e) => log.LogInformation("dmg actor={A} target={T} skill={S} dmg={D} dot={Dot} heal={H}",
        e.ActorId, e.TargetId, e.SkillCode, e.Damage, e.IsDoT, e.IsHeal);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

if (argv.Contains("--demo"))
{
    sp.GetRequiredService<DemoCombatSource>().Start();
}
else
{
    try { ingestion.StartLive(); }
    catch (Exception ex)
    {
        log.LogError("Falha ao iniciar captura: {Msg}", ex.Message);
        return 2;
    }
}

while (!cts.IsCancellationRequested)
{
    try { await Task.Delay(2000, cts.Token); } catch (OperationCanceledException) { break; }
    var s = calc.CalculateDps();
    Console.WriteLine($"--- alvo: {s.TargetName} | tempo: {s.BattleTimeMs / 1000.0:F1}s | eventos: {ingestion.EventCount}");
    foreach (var p in s.PlayerStats.Values.OrderByDescending(p => p.TotalDamage).Take(12))
        Console.WriteLine($"  {p.Nickname,-18} {p.Job,-12} dano={p.TotalDamage,12:N0}  dps={p.Dps,10:N0}  contrib={p.DamageContribution,5:F1}%");
}

ingestion.StopLive();
return 0;

int SelfTest()
{
    var snap = calc.CalculateDps();
    log.LogInformation("Snapshot inicial: {Players} jogadores, alvo='{Target}'", snap.PlayerStats.Count, snap.TargetName);
    var t0 = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 3000;
    for (var i = 0; i < 6; i++)
        ingestion.Ingest(new DamageEvent { Timestamp = t0 + i * 500, ActorId = 100, TargetId = 200, Damage = 1000, SkillCode = 14020000 });
    snap = calc.CalculateDps();
    var total = snap.PlayerStats.Values.Sum(p => p.TotalDamage);
    log.LogInformation("Snapshot sintético: {Players} jogador(es), dano total={Total}, tempo={Ms}ms",
        snap.PlayerStats.Count, total, snap.BattleTimeMs);
    if (total != 6000)
    {
        log.LogError("Self-test FALHOU: esperado dano total 6000");
        return 1;
    }
    log.LogInformation("Self-test OK");
    return 0;
}
