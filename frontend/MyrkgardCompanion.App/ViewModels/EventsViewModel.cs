using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using MyrkgardCompanion.App.Core.Config;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Enums;

namespace MyrkgardCompanion.App.ViewModels;

/// <summary>Uma linha da agenda de eventos.</summary>
public sealed partial class EventRowViewModel : ObservableObject
{
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _kind = string.Empty;      // Rift/Siege/AbyssBoss/FieldBoss/...
    [ObservableProperty] private string _location = string.Empty;
    [ObservableProperty] private string _dayTime = string.Empty;   // "hoje 21:00" / "ter 13:00"
    [ObservableProperty] private string _countdown = string.Empty; // "em 1h23" / "AGORA"
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _isNext;
}

/// <summary>Uma região selecionável.</summary>
public sealed record RegionOption(GameRegion Region, string Name);

/// <summary>
/// Janela de eventos (Lote 3): Fenda, cerco, chefes do Abismo e de campo, no fuso local via relógio do
/// servidor. A LISTA é livre de ver; os banners de alerta de cerco/Abismo é que são Pro.
/// </summary>
public sealed partial class EventsViewModel : ObservableObject
{
    private readonly EventsService _events;
    private readonly IKiskTimersClient _timers;
    private readonly CustomEventsStore _custom;
    private readonly OverlaySettingsStore _settings;

    public EventsViewModel(EventsService events, IKiskTimersClient timers, CustomEventsStore custom,
        OverlaySettingsStore settings)
    {
        _events = events;
        _timers = timers;
        _custom = custom;
        _settings = settings;
        Regions = new ObservableCollection<RegionOption>(
            GameRegionExtensions.All.Select(r => new RegionOption(r, r.DisplayName())));
        _selectedRegion = Regions.FirstOrDefault(r => r.Region.ToString() == settings.Current.Region)
                          ?? Regions.First(r => r.Region == GameRegion.LA);
    }

    public ObservableCollection<RegionOption> Regions { get; }
    public ObservableCollection<EventRowViewModel> OnNow { get; } = new();
    public ObservableCollection<EventRowViewModel> Upcoming { get; } = new();

    [ObservableProperty] private RegionOption _selectedRegion;
    [ObservableProperty] private bool _serverClockKnown;
    [ObservableProperty] private string _unavailableReason = string.Empty;
    [ObservableProperty] private string _clockLabel = string.Empty;
    [ObservableProperty] private bool _hasOnNow;
    [ObservableProperty] private bool _hasUpcoming;
    /// <summary>Sem Pro, cerco/Abismo/Shugo/Invasão não são listados (como o ProBlurOverlay do original).</summary>
    [ObservableProperty] private bool _proTimersLocked;
    /// <summary>Agenda pública indisponível (sem rede, ou região não coberta).</summary>
    [ObservableProperty] private bool _agendaOffline;

    partial void OnSelectedRegionChanged(RegionOption value)
    {
        _settings.Current.Region = value.Region.ToString();
        _settings.Save();
        Refresh();
    }

    public void Refresh()
    {
        var region = SelectedRegion.Region;
        _timers.RefreshInBackground(region);
        var agenda = _timers.Latest(region);
        var now = DateTime.Now;

        // Fonte principal: a agenda pública do projeto Myrkgard-Aion2 (Worker → kisk.app).
        // Traz Shugo, chefes do Abismo, cerco, Fenda, resets e arena com horário absoluto.
        var items = agenda.OnNow
            .Select(t => new Item(t.Name, t.Category, t.Details ?? "", t.At.LocalDateTime, true, TimeSpan.Zero))
            .Concat(agenda.Upcoming.Concat(agenda.Weekly)
                .Select(t => new Item(t.Name, t.Category, t.Details ?? "", t.At.LocalDateTime, false, t.At - DateTimeOffset.Now)))
            // Mais os eventos que o próprio usuário cadastrou (Agenda, no painel)
            .Concat(_custom.Upcoming(now)
                .Select(c => new Item(c.Event.Name, c.Event.Kind, c.Event.Location, c.At, false, c.In)))
            .GroupBy(i => (i.Name, i.Start))   // a agenda repete itens entre "upcoming" e "weekly"
            .Select(g => g.First())
            .ToList();

        AgendaOffline = agenda.IsEmpty;
        if (AgendaOffline)
        {
            // Sem rede (ou região fora da agenda): cai para as Fendas lidas do próprio jogo.
            var snap = _events.GetSnapshot(region, _settings.Current.RiftAlertEnabled, _settings.Current.RiftAlertMinutes);
            ServerClockKnown = snap.ServerClockKnown;
            UnavailableReason = snap.UnavailableReason ?? "";
            ClockLabel = snap.ServerClockLabel ?? "";
            // "AGORA" só enquanto dá para entrar: o evento dura 1 h, mas o portal fecha em 10 min.
            items.AddRange(snap.Rifts.Where(r => DateTime.Now <= r.LocalEntryEnd)
                .Select(r => new Item("Fenda Espaço-Temporal", "Rift", "", r.LocalStart, r.IsEntryOpen, r.TimeUntilStart)));
        }
        else
        {
            ServerClockKnown = true;
            UnavailableReason = "";
            ClockLabel = $"agenda {SelectedRegion.Name} · atualizada {agenda.FetchedAt.ToLocalTime():HH:mm}";
        }

        Sync(OnNow, items.Where(i => i.IsActive).OrderBy(i => i.Start).ToList());
        Sync(Upcoming, items.Where(i => !i.IsActive).OrderBy(i => i.Until).Take(40).ToList());
        HasOnNow = OnNow.Count > 0;
        HasUpcoming = Upcoming.Count > 0;
    }

    private readonly record struct Item(string Name, string Kind, string Location, DateTime Start,
        bool IsActive, TimeSpan Until);

    private static void Sync(ObservableCollection<EventRowViewModel> target, List<Item> src)
    {
        while (target.Count < src.Count) target.Add(new EventRowViewModel());
        while (target.Count > src.Count) target.RemoveAt(target.Count - 1);
        for (var i = 0; i < src.Count; i++)
        {
            var o = src[i];
            var row = target[i];
            row.Name = o.Name;
            row.Kind = o.Kind;
            row.Location = o.Location;
            row.DayTime = DayTime(o.Start);
            row.IsActive = o.IsActive;
            row.Countdown = o.IsActive ? "AGORA" : Countdown(o.Until);
        }
    }

    private static string DayTime(DateTime localStart)
    {
        var today = DateTime.Now.Date;
        var day = localStart.Date == today ? "hoje"
            : localStart.Date == today.AddDays(1) ? "amanhã"
            : localStart.ToString("ddd", new CultureInfo("pt-BR"));
        return $"{day} {localStart:HH:mm}";
    }

    private static string Countdown(TimeSpan until)
    {
        if (until < TimeSpan.Zero) until = TimeSpan.Zero;
        if (until.TotalHours >= 1) return $"em {(int)until.TotalHours}h{until.Minutes:D2}";
        if (until.TotalMinutes >= 1) return $"em {(int)until.TotalMinutes}min";
        return $"em {until.Seconds}s";
    }
}
