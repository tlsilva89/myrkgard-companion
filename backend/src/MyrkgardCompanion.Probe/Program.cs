// MyrkgardCompanion.Probe — host CLI headless do backend próprio.
//
//   libpcap/Npcap → PcapCaptureService → Aion2PacketParser → CombatIngestionService → CombatDataStore → DpsCalculatorService
//
// Uso:
//   --self-test             valida carga de dados + pipeline store→calculadora (sem root)
//   --list-devices          interfaces libpcap/Npcap e quais serão usadas ([x])
//   --demo                  combate simulado (sem jogo, sem root)
//   --record=<arquivo.mcap> grava payloads TCP da captura ao vivo para replay offline
//   --replay=<arquivo.mcap> reproduz um arquivo .mcap offline pelo parser (sem root)
//   (sem flags)             captura ao vivo; Linux: CAP_NET_RAW/CAP_NET_ADMIN · Windows: Npcap
//   --events                imprime cada evento de dano/nick   --verbose  logs Debug

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Infrastructure;
using MyrkgardCompanion.Infrastructure.Capture;
using MyrkgardCompanion.Infrastructure.Protocol;
using SharpPcap.LibPcap;

// O console do Windows não usa UTF-8 por padrão: sem isso os acentos dos logs saem quebrados.
Console.OutputEncoding = System.Text.Encoding.UTF8;

var argv = new HashSet<string>(args);
var recordPath = args.FirstOrDefault(a => a.StartsWith("--record=", StringComparison.Ordinal))?["--record=".Length..];
var replayPath = args.FirstOrDefault(a => a.StartsWith("--replay=", StringComparison.Ordinal))?["--replay=".Length..];

if (argv.Contains("--list-devices"))
{
    IReadOnlyList<LibPcapLiveDevice> all;
    try { all = PcapCaptureService.ListDevices(); }
    catch (InvalidOperationException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 2;
    }
    var chosen = PcapCaptureService.SelectDevices(all, Environment.GetEnvironmentVariable(PcapCaptureService.InterfacesEnvVar))
        .Select(d => d.Name).ToHashSet();
    foreach (var d in all)
        Console.WriteLine($"{(chosen.Contains(d.Name) ? "[x]" : "[ ]")} {d.Name,-18} loopback={d.Loopback,-5} {d.Description}");
    return 0;
}

var services = new ServiceCollection();
services.AddLogging(b => b.ClearProviders()
    .SetMinimumLevel(argv.Contains("--verbose") ? LogLevel.Debug : LogLevel.Information)
    .AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; }));
services.AddMyrkgardBackend();

using var sp = services.BuildServiceProvider();
await GameDataBootstrap.LoadGameDataAsync(sp);

var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Probe");
var calc = sp.GetRequiredService<IDpsCalculator>();
var ingestion = sp.GetRequiredService<CombatIngestionService>();
var parser = sp.GetRequiredService<Aion2PacketParser>();
log.LogInformation("Runtime {Rt} em {Os}; captura={Capture}", Environment.Version,
    System.Runtime.InteropServices.RuntimeInformation.OSDescription, ingestion.Capture.GetType().Name);

if (argv.Contains("--self-test"))
    return SelfTest();

if (argv.Contains("--events"))
{
    ingestion.EventIngested += (_, e) => log.LogInformation("dmg actor={A} target={T} skill={S} dmg={D} dot={Dot} heal={H} flags={F}",
        e.ActorId, e.TargetId, e.SkillCode, e.Damage, e.IsDoT, e.IsHeal, e.Flags);
    parser.NicknameDiscovered += (_, e) => log.LogInformation("nick player={Id} name='{Name}' confirmed={C}",
        e.PlayerId, e.Nickname, e.IsConfirmedPlayer);
    parser.LocalPlayerDiscovered += (_, e) => log.LogInformation("local entity={Id} name='{Name}'",
        e.EntityId, e.Nickname);
    parser.NpcTemplateDiscovered += (_, e) => log.LogInformation("npc entity={Id} template={Tpl}",
        e.EntityId, e.TemplateCode);
}

if (!string.IsNullOrWhiteSpace(replayPath))
    return ReplayCapture(replayPath);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

CaptureRecorder? recorder = null;
if (!string.IsNullOrWhiteSpace(recordPath))
{
    recorder = new CaptureRecorder(recordPath);
    ingestion.Capture.PayloadCaptured += (_, payload) => recorder.Write(payload);
    log.LogInformation("Gravando payloads TCP em {Path}", Path.GetFullPath(recordPath));
}

if (argv.Contains("--demo"))
{
    sp.GetRequiredService<DemoCombatSource>().Start();
}
else
{
    try { ingestion.StartLive(); }
    catch (Exception ex)
    {
        recorder?.Dispose();
        log.LogError("Falha ao iniciar captura: {Msg}", ex.Message);
        return 2;
    }
}

while (!cts.IsCancellationRequested)
{
    try { await Task.Delay(2000, cts.Token); } catch (OperationCanceledException) { break; }
    var s = calc.CalculateDps();
    Console.WriteLine($"--- alvo: {s.TargetName} | tempo: {s.BattleTimeMs / 1000.0:F1}s | eventos: {ingestion.EventCount} | quadros: {parser.FramesDecoded} (hits={parser.DecodedHits}, dev={parser.LockedDevice ?? "-"})");
    foreach (var p in s.PlayerStats.Values.OrderByDescending(p => p.TotalDamage).Take(12))
        Console.WriteLine($"  {p.Nickname,-18} {p.Job,-12} dano={p.TotalDamage,12:N0}  dps={p.Dps,10:N0}  contrib={p.DamageContribution,5:F1}%");
}

ingestion.StopLive();
if (recorder is not null)
{
    var count = recorder.RecordedCount;
    recorder.Dispose();
    log.LogInformation("Gravação concluída: {Count} payloads salvos em {Path}", count, Path.GetFullPath(recordPath!));
}
return 0;

int ReplayCapture(string path)
{
    if (!File.Exists(path))
    {
        log.LogError("Arquivo .mcap não encontrado: {Path}", path);
        return 2;
    }

    var payloadCount = 0;
    foreach (var (ts, payload) in CaptureRecorder.ReadAll(path))
    {
        payloadCount++;
        parser.ProcessPayload(payload, ts);
    }

    var s = calc.CalculateDps();
    log.LogInformation("Replay concluído: {Payloads} payloads, {Frames} quadros, {Hits} opcodes decodificados, {Unknown} desconhecidos, {Events} eventos de combate",
        payloadCount, parser.FramesDecoded, parser.DecodedHits, parser.UnknownOpcodes, ingestion.EventCount);
    Console.WriteLine($"--- alvo: {s.TargetName} | tempo: {s.BattleTimeMs / 1000.0:F1}s | eventos: {ingestion.EventCount}");
    foreach (var p in s.PlayerStats.Values.OrderByDescending(p => p.TotalDamage).Take(12))
        Console.WriteLine($"  {p.Nickname,-18} {p.Job,-12} dano={p.TotalDamage,12:N0}  dps={p.Dps,10:N0}  contrib={p.DamageContribution,5:F1}%");
    return 0;
}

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
