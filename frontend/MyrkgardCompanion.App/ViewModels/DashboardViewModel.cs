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

/// <summary>Janela principal do Myrkgard Companion: estado da captura, pets, agenda, configurações e sobre.</summary>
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
        ScheduleViewModel schedule,
        PetsViewModel pets)
    {
        Fights = fights;
        Training = training;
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
        _riftAlertMinutes = s.RiftAlertMinutes;
        _opacityPercent = Math.Round(s.Opacity * 100);
        _hideWhenUnfocused = s.HideWhenUnfocused;
        _localization.SetLanguage(_selectedLanguage.Language);

        Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.1";
        Platform = System.Runtime.InteropServices.RuntimeInformation.OSDescription.Split(' ')[0];
    }

    // Procedência (componentes de terceiros, extração do instalador) fica documentada no README.md
    // e em .claude/claude.md — não na interface, por decisão do usuário (app pessoal).

    public ObservableCollection<RegionOption> Regions { get; }
    public ObservableCollection<LanguageOption> Languages { get; }

    public FightsViewModel Fights { get; }
    public TrainingViewModel Training { get; }

    /// <summary>Agenda própria do Myrkgard (eventos cadastrados pelo usuário).</summary>
    public ScheduleViewModel Schedule { get; }

    /// <summary>Coleção de pets (ao vivo do jogo + catálogo).</summary>
    public PetsViewModel Pets { get; }

    public string Version { get; }
    public string Platform { get; }

    [ObservableProperty] private string _section = "status";

    // --- status ---
    [ObservableProperty] private string _captureState = "—";
    [ObservableProperty] private string _devices = "—";
    [ObservableProperty] private string _packets = "0";
    [ObservableProperty] private string _events = "0";
    [ObservableProperty] private string _skillCount = "0";
    [ObservableProperty] private string _modeText = "—";

    // --- configurações ---
    [ObservableProperty] private RegionOption _selectedRegion;
    [ObservableProperty] private LanguageOption _selectedLanguage;
    [ObservableProperty] private bool _riftAlertEnabled;
    [ObservableProperty] private int _riftAlertMinutes;
    [ObservableProperty] private double _opacityPercent;
    [ObservableProperty] private bool _hideWhenUnfocused;

    public bool IsStatus => Section == "status";
    public bool IsFights => Section == "fights";
    public bool IsTraining => Section == "training";
    public bool IsSchedule => Section == "schedule";
    public bool IsPets => Section == "pets";
    public bool IsSettings => Section == "settings";
    public bool IsAbout => Section == "about";

    [RelayCommand]
    private void Show(string section) => Section = section;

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

    partial void OnRiftAlertMinutesChanged(int value)
    {
        _settings.Current.RiftAlertMinutes = Math.Clamp(value, 1, 60);
        _settings.Save();
    }

    partial void OnHideWhenUnfocusedChanged(bool value)
    {
        _settings.Current.HideWhenUnfocused = value;
        _settings.Save();
    }

    partial void OnOpacityPercentChanged(double value) =>
        _overlay.OverlayOpacity = Math.Clamp(value / 100.0, 0.3, 1.0);

    /// <summary>Atualiza os números do estado (a janela chama por timer).</summary>
    public void Refresh()
    {
        CaptureState = _overlay.IsDemo ? "Demonstração" : _ingestion.IsCapturing ? "Capturando" : "Parada";
        ModeText = _overlay.ModeText;
        Devices = _ingestion.Capture.ActiveDeviceNames.Count > 0
            ? string.Join(", ", _ingestion.Capture.ActiveDeviceNames)
            : "—";
        Packets = _ingestion.PayloadCount.ToString("N0", CultureInfo.CurrentCulture);
        Events = _ingestion.EventCount.ToString("N0", CultureInfo.CurrentCulture);
        SkillCount = _skills.GetSkillCount().ToString("N0", CultureInfo.CurrentCulture);
        OpacityPercent = Math.Round(_overlay.OverlayOpacity * 100);
        if (IsSchedule) Schedule.RefreshAll();
        if (IsTraining || Training.IsRunning) Training.Tick();
    }
}
