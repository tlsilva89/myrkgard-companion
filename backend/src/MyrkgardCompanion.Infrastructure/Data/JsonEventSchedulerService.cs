using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Infrastructure.Data;

/// <summary>
/// Agendador próprio de Fendas Espaço-Temporais (ciclo a cada 3 h, duração 60 min) e eventos regionais
/// (lidos de data/event_schedules.json quando disponível, com fallback embutido para Fendas).
/// </summary>
public sealed class JsonEventSchedulerService : IEventSchedulerService
{
    private readonly ConcurrentDictionary<GameRegion, ServerClockInfo> _clocks = new();
    private readonly TimeSpan _riftFirst = TimeSpan.FromHours(2);
    private readonly int _riftEveryMinutes = 180;
    private readonly int _riftDurationMinutes = 60;
    /// <summary>O portal de entrada fecha 10 minutos depois da abertura, mesmo com o evento rodando por 1 h.</summary>
    private readonly int _riftEntryMinutes = 10;

    public JsonEventSchedulerService(GameDataPathResolver paths, ILogger<JsonEventSchedulerService> logger)
    {
        var path = paths.Resolve("event_schedules.json");
        if (!File.Exists(path)) return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            if (doc.RootElement.TryGetProperty("services", out var services)
                && services.TryGetProperty("Global", out var global)
                && global.TryGetProperty("rift", out var rift))
            {
                if (rift.TryGetProperty("first", out var f) && TimeSpan.TryParse(f.GetString(), CultureInfo.InvariantCulture, out var first))
                    _riftFirst = first;
                if (rift.TryGetProperty("everyMinutes", out var e) && e.TryGetInt32(out var every) && every > 0)
                    _riftEveryMinutes = every;
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Ignorando event_schedules.json opcional em {Path}", path);
        }
    }

    public void SetLiveServerClock(GameRegion region, TimeSpan offset) =>
        _clocks[region] = new ServerClockInfo(region, offset, IsLive: true);

    public void SetRememberedServerClock(GameRegion region, TimeSpan offset) =>
        _clocks.AddOrUpdate(region,
            _ => new ServerClockInfo(region, offset, IsLive: false),
            (_, existing) => existing.IsLive ? existing : new ServerClockInfo(region, offset, IsLive: false));

    public ServerClockInfo? GetServerClock(GameRegion region) =>
        _clocks.TryGetValue(region, out var clock) ? clock : null;

    public IReadOnlyList<EventOccurrence> GetUpcomingEventOccurrences(GameRegion region, int days = 7) =>
        Array.Empty<EventOccurrence>();

    public IReadOnlyList<RiftOccurrence> GetUpcomingRifts(GameRegion region, int days = 2)
    {
        var offset = _clocks.TryGetValue(region, out var c) ? c.Offset : region.DefaultUtcOffset();
        var nowUtc = DateTimeOffset.UtcNow;
        var serverNow = nowUtc.ToOffset(offset);
        var serverDayStart = new DateTimeOffset(serverNow.Date, offset);

        var results = new List<RiftOccurrence>();
        for (var d = -1; d <= days; d++)
        {
            var baseDay = serverDayStart.AddDays(d);
            for (var mins = (int)_riftFirst.TotalMinutes; mins < 24 * 60; mins += _riftEveryMinutes)
            {
                var startServer = baseDay.AddMinutes(mins);
                var endServer = startServer.AddMinutes(_riftDurationMinutes);
                if (endServer < nowUtc) continue;

                var entryEndServer = startServer.AddMinutes(_riftEntryMinutes);
                results.Add(new RiftOccurrence(startServer.LocalDateTime, endServer.LocalDateTime,
                    entryEndServer.LocalDateTime));
            }
        }

        return results.OrderBy(r => r.LocalStart).ToList();
    }

    public RiftOccurrence? GetNextRift(GameRegion region) =>
        GetUpcomingRifts(region, 1).FirstOrDefault(r => !r.IsPast);
}
