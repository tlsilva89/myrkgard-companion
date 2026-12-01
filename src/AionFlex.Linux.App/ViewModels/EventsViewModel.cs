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

        ServerClockKnown = snap.ServerClockKnown;
        UnavailableReason = snap.UnavailableReason ?? string.Empty;
        ClockLabel = snap.ServerClockLabel ?? string.Empty;

        var active = snap.Upcoming.Where(o => o.IsActive).ToList();
        var soon = snap.Upcoming.Where(o => !o.IsActive && !o.IsPast).OrderBy(o => o.TimeUntilStart).Take(40).ToList();

        Sync(OnNow, active);
        Sync(Upcoming, soon);
        HasOnNow = OnNow.Count > 0;
        HasUpcoming = Upcoming.Count > 0;
    }

    private static void Sync(ObservableCollection<EventRowViewModel> target, List<EventOccurrence> src)
    {
        while (target.Count < src.Count) target.Add(new EventRowViewModel());
        while (target.Count > src.Count) target.RemoveAt(target.Count - 1);
        for (var i = 0; i < src.Count; i++)
        {
            var o = src[i];
            var row = target[i];
            row.Name = o.Name;
            row.Kind = o.Type.ToString();
            row.Location = o.Location ?? string.Empty;
            row.DayTime = DayTime(o.LocalStart);
            row.IsActive = o.IsActive;
            row.IsNext = o.IsNext;
            row.Countdown = o.IsActive ? "AGORA" : Countdown(o.TimeUntilStart);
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
