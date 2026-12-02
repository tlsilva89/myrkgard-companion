using MyrkgardCompanion.Application.DTOs;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Application.Services;

/// <summary>Serviço próprio de agenda de eventos e alertas da Fenda Espaço-Temporal.</summary>
public sealed class EventsService
{
    private readonly IEventSchedulerService _scheduler;
    private readonly ICombatDataStore _store;

    public EventsService(IEventSchedulerService scheduler, ICombatDataStore store)
    {
        _scheduler = scheduler;
        _store = store;
    }

    public GameRegion? LiveRegion { get; private set; }

    public void SyncServerClock()
    {
        var live = _store.GetServerClock();
        if (live is { } clock)
        {
            _scheduler.SetLiveServerClock(clock.Region, clock.Offset);
            LiveRegion = clock.Region;
        }
    }

    public RiftAlert GetRiftAlertOnly(GameRegion region, bool enabled, int minutes)
    {
        SyncServerClock();
        return BuildRiftAlert(region, enabled, minutes);
    }

    public EventsSnapshot GetSnapshot(GameRegion region, bool riftAlertEnabled, int riftAlertMinutes)
    {
        SyncServerClock();
        var clock = _scheduler.GetServerClock(region);
        var upcoming = _scheduler.GetUpcomingEventOccurrences(region, 7);
        var rifts = _scheduler.GetUpcomingRifts(region, 2);
        var rift = BuildRiftAlert(region, riftAlertEnabled, riftAlertMinutes);
        var reason = clock is null
            ? "Horário do servidor ainda desconhecido: usando fuso padrão da região."
            : null;

        return new EventsSnapshot(
            region,
            region.DisplayName(),
            clock is not null,
            clock?.Label,
            reason,
            upcoming,
            rifts,
            rift);
    }

    public void SeedDemoClock(GameRegion region) =>
        _scheduler.SetRememberedServerClock(region, TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset.UtcNow));

    private RiftAlert BuildRiftAlert(GameRegion region, bool enabled, int minutesBefore)
    {
        if (!enabled) return default;
        var next = _scheduler.GetNextRift(region);
        if (next is null) return default;

        if (next.IsActive)
        {
            var left = next.LocalEnd - DateTime.Now;
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            return new RiftAlert(true, true, "FENDA ABERTA", $"{(int)left.TotalMinutes:D2}:{left.Seconds:D2}");
        }

        var until = next.TimeUntilStart;
        if (until.TotalMinutes <= minutesBefore && until.TotalSeconds > 0)
        {
            var countdown = until.TotalMinutes >= 1
                ? $"{(int)until.TotalMinutes:D2}:{until.Seconds:D2}"
                : $"{until.Seconds}s";
            return new RiftAlert(true, false, "Fenda em", countdown);
        }

        return default;
    }
}
