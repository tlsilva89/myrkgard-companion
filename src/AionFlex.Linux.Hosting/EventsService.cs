using AionFlex.Core.Interfaces;
using AionFlex.Core.Models;
using AionFlex.Core.Schedules;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.Hosting;

/// <summary>Estado do alerta de rift (livre — porta de MainViewModel.UpdateRiftAlert, :2160).</summary>
public readonly record struct RiftAlert(bool Visible, bool IsOpen, string Text, string Countdown);

/// <summary>Resultado de um tick de eventos para uma região.</summary>
public sealed record EventsSnapshot(
    GameRegion Region,
    string RegionName,
    bool ServerClockKnown,
    string? ServerClockLabel,
    string? UnavailableReason,
    IReadOnlyList<EventOccurrence> Upcoming,
    IReadOnlyList<RiftOccurrence> Rifts,
    RiftAlert Rift,
    bool ProTimersLocked);

/// <summary>
/// Eventos e timers (Lote 3): Fenda Espaço-Temporal, cerco, chefes do Abismo, chefes de campo.
/// Porta do loop do MainViewModel:
///   * relógio do servidor: DataRepository.GetServerClock → SetLiveServerClock; TryTakeStableServerClock →
///     SetRememberedServerClock (MainViewModel.cs:2091-2112). Sem relógio (jogo nunca aberto na região),
///     a agenda fica vazia e devolve o mesmo aviso do original.
///   * alerta de rift: UpdateRiftAlert (:2160) — LIVRE.
/// **Licenciamento (regra 1):** no original a página de Timers é Pro — fica sob um `ProBlurOverlay`
/// (`IsEventsLocked`, DashboardViewModel.cs:627/635, DashboardWindow.xaml:2978) com a nota
/// "Siege, Abyss boss and Shugo Festival timers are part of AionFlex Pro" (:1606). Só a **Fenda** é livre
/// (o alerta de rift não tem gate). Portanto, sem entitlement este serviço devolve **apenas ocorrências de
/// Fenda** e marca <c>ProTimersLocked</c>; cerco, chefes do Abismo, Shugo e Invasão só com Pro.
/// </summary>
public sealed class EventsService
{
    private readonly IEventSchedulerService _scheduler;
    private readonly IDataRepository _repo;
    private readonly IFeatureGate _features;
    private readonly ILogger<EventsService> _logger;

    public EventsService(IEventSchedulerService scheduler, IDataRepository repo, IFeatureGate features,
        ILogger<EventsService> logger)
    {
        _scheduler = scheduler;
        _repo = repo;
        _features = features;
        _logger = logger;
    }

    /// <summary>Região detectada pelo relógio ao vivo do jogo, quando houver.</summary>
    public GameRegion? LiveRegion { get; private set; }

    /// <summary>Alimenta o relógio do servidor a partir do que o parser descobriu. Chamar a cada tick.</summary>
    public void SyncServerClock()
    {
        var live = _repo.GetServerClock();
        if (live is { } l)
        {
            _scheduler.SetLiveServerClock(l.Region, l.Offset);
            LiveRegion = l.Region;
        }
        if (_repo.TryTakeStableServerClock(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), out var region, out var offset))
            _scheduler.SetRememberedServerClock(region, offset);
    }

    /// <summary>Só o alerta de rift (barato o bastante para rodar a cada tick do overlay).</summary>
    public RiftAlert GetRiftAlertOnly(GameRegion region, bool enabled, int minutes)
    {
        SyncServerClock();
        return BuildRiftAlert(region, enabled, minutes);
    }

    public EventsSnapshot GetSnapshot(GameRegion region, bool riftAlertEnabled, int riftAlertMinutes)
    {
        SyncServerClock();
        var clock = _scheduler.GetServerClock(region);
        var all = _scheduler.GetUpcomingEventOccurrences(region, 7);
        var rift = BuildRiftAlert(region, riftAlertEnabled, riftAlertMinutes);
        var reason = clock is null
            ? "Horário do servidor ainda desconhecido: entre uma vez neste datacenter e o medidor lê do jogo."
            : null;

        // Cerco/Abismo/Shugo/Invasão são vendidos como Pro pelo app de origem, que diz isso em texto:
        // "Siege, Abyss boss and Shugo Festival timers are part of AionFlex Pro" (DashboardViewModel.cs:1606),
        // com a página sob ProBlurOverlay. O arquivo de agenda vir junto no plano gratuito é detalhe de
        // implementação deles, não permissão de uso. A Fenda é livre (sem gate) e continua aparecendo.
        var proTimers = _features.IsEnabled(Feature.PerBossHistory);
        var upcoming = proTimers ? all : Array.Empty<EventOccurrence>();
        var rifts = _scheduler.GetUpcomingRifts(region, 2);

        return new EventsSnapshot(region, region.DisplayName(), clock is not null, clock?.Label, reason,
            upcoming, rifts, rift, ProTimersLocked: !proTimers);
    }

    /// <summary>Para o modo demo: fixa um relógio lembrado na região, para a agenda mostrar exemplos.</summary>
    public void SeedDemoClock(GameRegion region)
    {
        // Offset do fuso local do usuário em relação ao UTC — mostra horários plausíveis no demo.
        _scheduler.SetRememberedServerClock(region, TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset.UtcNow));
    }

    // Porta de UpdateRiftAlert (livre)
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
