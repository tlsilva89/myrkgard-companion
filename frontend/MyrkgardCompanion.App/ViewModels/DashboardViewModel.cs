using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyrkgardCompanion.App.Core.Config;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.App.ViewModels;

public sealed record LanguageOption(Language Language, string Name);

/// <summary>
/// ViewModel da aplicação desktop completa do Myrkgard Companion (pensada para ficar aberta no segundo monitor
/// enquanto o overlay acompanha o jogo).
/// </summary>
public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly OverlayViewModel _overlay;
    private readonly CombatIngestionService _ingestion;
    private readonly OverlaySettingsStore _settings;
    private readonly ILocalizationService _localization;
    private readonly ISkillRepository _skills;

    public DashboardViewModel(
        OverlayViewModel overlay,
        CombatIngestionService ingestion,
        OverlaySettingsStore settings,
        ILocalizationService localization,
        ISkillRepository skills,
        FightsViewModel fights,
        TrainingViewModel training,
        EventsViewModel eventsVm,
        ScheduleViewModel schedule,
        PetsViewModel pets)
    {
        Fights = fights;
        Training = training;
        Events = eventsVm;
        Schedule = schedule;
        Pets = pets;
        _overlay = overlay;
        _ingestion = ingestion;
        _settings = settings;
        _localization = localization;
        _skills = skills;

        Regions = new ObservableCollection<RegionOption>(
            GameRegionExtensions.All.Select(r => new RegionOption(r, r.DisplayName())));
        Languages = new ObservableCollection<LanguageOption>
        {
            new(Language.English, "Inglês"),
            new(Language.Korean, "Coreano"),
            new(Language.Chinese, "Chinês"),
        };

        var s = settings.Current;
        _selectedRegion = Regions.FirstOrDefault(r => r.Region.ToString() == s.Region) ?? Regions.First();
        _selectedLanguage = Languages.FirstOrDefault(l => l.Language.ToString() == s.Language) ?? Languages.First();
        _riftAlertEnabled = s.RiftAlertEnabled;
        _overlayOnlyWhenActive = s.OverlayOnlyWhenActive;
        _meterMyFightsOnly = s.MeterMyFightsOnly;
        _meterConfirmedPlayersOnly = s.MeterConfirmedPlayersOnly;
        _riftAlertMinutes = s.RiftAlertMinutes;
        _opacityPercent = Math.Round(s.Opacity * 100);
        _localization.SetLanguage(_selectedLanguage.Language);

        Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0";
        Platform = System.Runtime.InteropServices.RuntimeInformation.OSDescription.Split(' ')[0];
    }

    public event EventHandler? ToggleOverlayRequested;

    /// <summary>A regra de quando o overlay aparece mudou (modo sob demanda ligado/desligado).</summary>
    public event EventHandler? OverlayVisibilityRuleChanged;

    public OverlayViewModel Overlay => _overlay;
    public ObservableCollection<RegionOption> Regions { get; }
    public ObservableCollection<LanguageOption> Languages { get; }

    public FightsViewModel Fights { get; }
    public TrainingViewModel Training { get; }
    public EventsViewModel Events { get; }
    public ScheduleViewModel Schedule { get; }
    public PetsViewModel Pets { get; }

    public string Version { get; }
    public string Platform { get; }

    [ObservableProperty] private string _section = "status";

    // --- status / sidebar ---
    [ObservableProperty] private string _captureState = "—";
    [ObservableProperty] private string _devices = "—";
    [ObservableProperty] private string _packets = "0";
    [ObservableProperty] private string _eventsCount = "0";
    [ObservableProperty] private string _skillCount = "0";
    [ObservableProperty] private string _modeText = "—";
    [ObservableProperty] private bool _isDemo;
    [ObservableProperty] private bool _isOverlayVisible = true;

    public string OverlayToggleText => IsOverlayVisible ? "Esconder Overlay" : "Mostrar Overlay";

    // --- configurações ---
    [ObservableProperty] private RegionOption _selectedRegion;
    [ObservableProperty] private LanguageOption _selectedLanguage;
    [ObservableProperty] private bool _riftAlertEnabled;
    [ObservableProperty] private bool _overlayOnlyWhenActive;
    [ObservableProperty] private bool _meterMyFightsOnly;
    [ObservableProperty] private bool _meterConfirmedPlayersOnly;
    [ObservableProperty] private int _riftAlertMinutes;
    [ObservableProperty] private double _opacityPercent;

    public bool IsStatus => Section == "status";
    public bool IsFights => Section == "fights";
    public bool IsTraining => Section == "training";
    public bool IsSchedule => Section == "schedule";
    public bool IsPets => Section == "pets";
    public bool IsSettings => Section == "settings";
    public bool IsAbout => Section == "about";

    [RelayCommand]
    private void Show(string section) => Section = section;

    [RelayCommand]
    private void ToggleOverlay() => ToggleOverlayRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ResetMeter() => _overlay.ResetCommand.Execute(null);

    [RelayCommand]
    private void CopySummary() => _overlay.CopySummaryCommand.Execute(null);

    partial void OnIsOverlayVisibleChanged(bool value) => OnPropertyChanged(nameof(OverlayToggleText));

    partial void OnSectionChanged(string value)
    {
        OnPropertyChanged(nameof(IsStatus));
        OnPropertyChanged(nameof(IsFights));
        OnPropertyChanged(nameof(IsTraining));
        OnPropertyChanged(nameof(IsSchedule));
        OnPropertyChanged(nameof(IsPets));
        OnPropertyChanged(nameof(IsSettings));
        OnPropertyChanged(nameof(IsAbout));
        if (value == "fights") Fights.Refresh();
        if (value == "training") Training.RefreshRuns();
        if (value == "schedule") Events.Refresh();
    }

    partial void OnSelectedRegionChanged(RegionOption value)
    {
        _settings.Current.Region = value.Region.ToString();
        _settings.Save();
    }

    partial void OnSelectedLanguageChanged(LanguageOption value)
    {
        _settings.Current.Language = value.Language.ToString();
        _settings.Save();
        _localization.SetLanguage(value.Language);
    }

    partial void OnRiftAlertEnabledChanged(bool value)
    {
        _settings.Current.RiftAlertEnabled = value;
        _settings.Save();
    }

    partial void OnMeterMyFightsOnlyChanged(bool value)
    {
        _settings.Current.MeterMyFightsOnly = value;
        _settings.Save();
        _overlay.ApplyMyFightsOnly(value);
    }

    partial void OnMeterConfirmedPlayersOnlyChanged(bool value)
    {
        _settings.Current.MeterConfirmedPlayersOnly = value;
        _settings.Save();
        _overlay.ApplyConfirmedPlayersOnly(value);
    }

    partial void OnOverlayOnlyWhenActiveChanged(bool value)
    {
        _settings.Current.OverlayOnlyWhenActive = value;
        _settings.Save();
        OverlayVisibilityRuleChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnRiftAlertMinutesChanged(int value)
    {
        _settings.Current.RiftAlertMinutes = Math.Clamp(value, 1, 60);
        _settings.Save();
    }

    partial void OnOpacityPercentChanged(double value) =>
        _overlay.OverlayOpacity = Math.Clamp(value / 100.0, 0.3, 1.0);

    public void Refresh()
    {
        IsDemo = _overlay.IsDemo;
        CaptureState = _overlay.IsDemo ? "Modo demonstração" : _ingestion.IsCapturing ? "Capturando ao vivo" : "Parada";
        ModeText = _overlay.ModeText;
        Devices = _ingestion.Capture.ActiveDeviceNames.Count > 0
            ? string.Join(", ", _ingestion.Capture.ActiveDeviceNames)
            : "—";
        Packets = _ingestion.PayloadCount.ToString("N0", CultureInfo.CurrentCulture);
        EventsCount = _ingestion.EventCount.ToString("N0", CultureInfo.CurrentCulture);
        SkillCount = _skills.GetSkillCount().ToString("N0", CultureInfo.CurrentCulture);
        OpacityPercent = Math.Round(_overlay.OverlayOpacity * 100);
        if (IsSchedule)
        {
            Schedule.RefreshAll();
            Events.Refresh();
        }
        if (IsTraining || Training.IsRunning) Training.Tick();
    }
}
