using System.Collections.ObjectModel;
using System.Globalization;
using AionFlex.Core.Models;
using AionFlex.Linux.App.Services;
using AionFlex.Linux.Hosting;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AionFlex.Linux.App.ViewModels;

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
    private readonly OverlaySettingsStore _settings;

    public EventsViewModel(EventsService events, OverlaySettingsStore settings)
    {
        _events = events;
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

    partial void OnSelectedRegionChanged(RegionOption value)
    {
        _settings.Current.Region = value.Region.ToString();
        _settings.Save();
        Refresh();
    }

    public void Refresh()
    {
        var snap = _events.GetSnapshot(SelectedRegion.Region,
            _settings.Current.RiftAlertEnabled, _settings.Current.RiftAlertMinutes);

        ProTimersLocked = snap.ProTimersLocked;
        ServerClockKnown = snap.ServerClockKnown;
        UnavailableReason = snap.UnavailableReason ?? string.Empty;
        ClockLabel = snap.ServerClockLabel ?? string.Empty;

        // Fendas (livres) + eventos do arquivo (só com Pro), numa lista só, ordenada pelo que vem primeiro.
        var items = snap.Rifts
            .Where(r => !r.IsPast)
            .Select(r => new Item("Fenda Espaço-Temporal", nameof(GameEventType.Rift), string.Empty,
                r.LocalStart, r.IsActive, r.TimeUntilStart))
            .Concat(snap.Upcoming
                .Where(o => !o.IsPast)
                .Select(o => new Item(o.Name, o.Type.ToString(), o.Location ?? string.Empty,
                    o.LocalStart, o.IsActive, o.TimeUntilStart)))
            .ToList();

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
