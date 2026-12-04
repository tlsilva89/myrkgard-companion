using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyrkgardCompanion.App.Core.Config;
using MyrkgardCompanion.App.Core.Services;
using MyrkgardCompanion.App.Core.Shared;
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
    private readonly PartyService _party;
    private readonly OverlaySettingsStore _settings;
    private readonly ILocalizationService _localization;
    private readonly ISkillRepository _skills;
    private readonly IUiDispatcher _ui;

    public DashboardViewModel(
        OverlayViewModel overlay,
        CombatIngestionService ingestion,
        PartyService party,
        OverlaySettingsStore settings,
        ILocalizationService localization,
        ISkillRepository skills,
        IUiDispatcher ui,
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
        _party = party;
        _settings = settings;
        _localization = localization;
        _skills = skills;
        _ui = ui;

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
        _overlayHideDelaySeconds = s.OverlayHideDelaySeconds;
        _overlayMaxRows = s.OverlayMaxRows;
        _overlayLocked = s.Locked;
        _showRoomInOverlay = s.ShowRoomInOverlay;
        _selectedPowerDisplay = PowerDisplayOptions.FirstOrDefault(p => p.Key == s.MeterPowerDisplay)
                                ?? PowerDisplayOptions[0];
        _selectedAppearance = Appearances.FirstOrDefault(a => a.Value == OverlayAppearanceText.Parse(s.OverlayAppearance))
                              ?? Appearances[0];
        _riftAlertMinutes = s.RiftAlertMinutes;
        _opacityPercent = Math.Round(s.Opacity * 100);
        _localization.SetLanguage(_selectedLanguage.Language);

        _party.Changed += (_, _) => _ui.Post(RefreshRoster);
        RefreshRoster();

        Version = AppVersionInfo.CurrentDisplay;
        Platform = System.Runtime.InteropServices.RuntimeInformation.OSDescription.Split(' ')[0];
        _ = CheckGitHubReleaseAsync();
    }

    public event EventHandler? ToggleOverlayRequested;

    /// <summary>A regra de quando o overlay aparece mudou (modo sob demanda ligado/desligado).</summary>
    public event EventHandler? OverlayVisibilityRuleChanged;

    public OverlayViewModel Overlay => _overlay;
    public ObservableCollection<RegionOption> Regions { get; }
    public ObservableCollection<LanguageOption> Languages { get; }
    public ObservableCollection<RoomMemberRowViewModel> RosterMembers { get; } = new();

    public IReadOnlyList<PowerDisplayOption> PowerDisplayOptions { get; } =
    [
        new("cp", "Poder de Combate (CP)"),
        new("gs", "Gear Score (GS)"),
        new("both", "GS + CP"),
        new("off", "Ocultar"),
    ];

    public FightsViewModel Fights { get; }
    public TrainingViewModel Training { get; }
    public EventsViewModel Events { get; }
    public ScheduleViewModel Schedule { get; }
    public PetsViewModel Pets { get; }

    public string Version { get; }
    public string Platform { get; }

    [ObservableProperty] private string _releaseStatusText = "Verificando no GitHub…";
    [ObservableProperty] private bool _hasUpdateAvailable;
    [ObservableProperty] private string _latestReleaseUrl = AppVersionInfo.ReleasesPageUrl;
    [ObservableProperty] private string _releaseActionText = "Releases";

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
    [ObservableProperty] private bool _hasRoster;
    [ObservableProperty] private bool _rosterIsRoom;
    [ObservableProperty] private string _rosterTitle = "SALA & GRUPO (GS / CP)";
    [ObservableProperty] private string _rosterAverageGs = "—";
    [ObservableProperty] private string _rosterAverageCp = "—";

    public string OverlayToggleText => IsOverlayVisible ? "Esconder Overlay" : "Mostrar Overlay";

    // --- configurações ---
    [ObservableProperty] private RegionOption _selectedRegion;
    [ObservableProperty] private LanguageOption _selectedLanguage;
    [ObservableProperty] private bool _riftAlertEnabled;
    [ObservableProperty] private bool _overlayOnlyWhenActive;
    [ObservableProperty] private bool _meterMyFightsOnly;
    [ObservableProperty] private bool _meterConfirmedPlayersOnly;
    [ObservableProperty] private OverlayAppearanceOption _selectedAppearance = null!;
    [ObservableProperty] private int _overlayHideDelaySeconds;
    [ObservableProperty] private int _overlayMaxRows;
    [ObservableProperty] private bool _overlayLocked;
    [ObservableProperty] private bool _showRoomInOverlay;
    [ObservableProperty] private PowerDisplayOption _selectedPowerDisplay = null!;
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

    /// <summary>Modos de apresentação do overlay, na ordem em que aparecem na lista.</summary>
    public IReadOnlyList<OverlayAppearanceOption> Appearances { get; } =
        Enum.GetValues<OverlayAppearance>().Select(v => new OverlayAppearanceOption(v)).ToList();

    /// <summary>Explicação do modo escolhido, mostrada embaixo da lista.</summary>
    public string AppearanceHint => SelectedAppearance?.Value.Hint() ?? "";

    /// <summary>O tempo para sumir só faz sentido nos modos que dependem de combate.</summary>
    public bool HideDelayApplies =>
        SelectedAppearance?.Value is OverlayAppearance.Combat or OverlayAppearance.BossCombat
            or OverlayAppearance.CombatOrAlert;

    partial void OnSelectedAppearanceChanged(OverlayAppearanceOption value)
    {
        if (value is null) return;
        _settings.Current.OverlayAppearance = value.Value.ToKey();
        _settings.Current.OverlayOnlyWhenActive = value.Value != OverlayAppearance.Always;  // compatibilidade
        _settings.Save();
        _overlay.ApplyAppearance(value.Value);
        OnPropertyChanged(nameof(AppearanceHint));
        OnPropertyChanged(nameof(HideDelayApplies));
        OverlayVisibilityRuleChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnOverlayHideDelaySecondsChanged(int value)
    {
        var limitado = Math.Clamp(value, 3, 120);
        _settings.Current.OverlayHideDelaySeconds = limitado;
        _settings.Save();
        _overlay.ApplyHideDelay(limitado);
    }

    /// <summary>Zero não é "nenhuma linha": é "quantas couberem".</summary>
    public string OverlayMaxRowsText => OverlayMaxRows == 0 ? "automático" : OverlayMaxRows.ToString();

    partial void OnOverlayMaxRowsChanged(int value)
    {
        var limitado = Math.Clamp(value, 0, 24);
        _settings.Current.OverlayMaxRows = limitado;
        _settings.Save();
        _overlay.ApplyRowCap(limitado);
        OnPropertyChanged(nameof(OverlayMaxRowsText));
    }

    partial void OnOverlayLockedChanged(bool value) => _overlay.IsLocked = value;

    partial void OnShowRoomInOverlayChanged(bool value)
    {
        _settings.Current.ShowRoomInOverlay = value;
        _settings.Save();
        _overlay.ApplyShowRoomInOverlay(value);
    }

    partial void OnSelectedPowerDisplayChanged(PowerDisplayOption value)
    {
        if (value is null) return;
        _settings.Current.MeterPowerDisplay = value.Key;
        _settings.Save();
        _overlay.ApplyPowerDisplay(value.Key);
    }

    /// <summary>Devolve o overlay ao tamanho e à posição padrão (útil se ele sumiu fora da tela).</summary>
    [RelayCommand]
    private void ResetOverlayBounds() => OverlayResetRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Pedido de voltar o overlay à posição/tamanho padrão.</summary>
    public event EventHandler? OverlayResetRequested;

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
        RefreshRoster();
        if (IsSchedule)
        {
            Schedule.RefreshAll();
            Events.Refresh();
        }
        if (IsTraining || Training.IsRunning) Training.Tick();
    }

    private async Task CheckGitHubReleaseAsync()
    {
        var info = await AppVersionInfo.FetchLatestReleaseAsync().ConfigureAwait(false);
        _ui.Post(() =>
        {
            if (info is null)
            {
                ReleaseStatusText = "Offline ou sem release publicada";
                HasUpdateAvailable = false;
                LatestReleaseUrl = AppVersionInfo.ReleasesPageUrl;
                ReleaseActionText = "Releases";
                return;
            }

            LatestReleaseUrl = info.HtmlUrl;
            if (info.IsNewerThanCurrent)
            {
                HasUpdateAvailable = true;
                ReleaseStatusText = $"Nova versão disponível: {info.TagName}";
                ReleaseActionText = $"Baixar {info.TagName}";
            }
            else
            {
                HasUpdateAvailable = false;
                ReleaseStatusText = $"Atualizado ({info.TagName})";
                ReleaseActionText = "Ver Release";
            }
        });
    }

    public void RefreshRoster()
    {
        var snap = _party.GetActiveRosterSnapshot();
        HasRoster = snap.HasMembers;
        RosterIsRoom = snap.IsRoom;
        if (!snap.HasMembers)
        {
            RosterTitle = "SALA & GRUPO (GS / CP)";
            RosterAverageGs = "—";
            RosterAverageCp = "—";
            if (RosterMembers.Count > 0) RosterMembers.Clear();
            return;
        }

        RosterTitle = snap.IsRoom
            ? $"SALA · {snap.Title} ({snap.Members.Count})"
            : snap.Title.ToUpperInvariant();
        RosterAverageGs = snap.AverageGearScore > 0 ? snap.AverageGearScore.ToString("N0", CultureInfo.CurrentCulture) : "—";
        RosterAverageCp = snap.AverageCombatPower > 0 ? NumberFormat.Compact(snap.AverageCombatPower) : "—";

        while (RosterMembers.Count < snap.Members.Count) RosterMembers.Add(new RoomMemberRowViewModel());
        while (RosterMembers.Count > snap.Members.Count) RosterMembers.RemoveAt(RosterMembers.Count - 1);

        for (var i = 0; i < snap.Members.Count; i++)
        {
            var m = snap.Members[i];
            var row = RosterMembers[i];
            row.Name = m.Nickname;
            row.Job = m.Job.ToString();
            row.LevelText = m.Level > 0 ? $"Nv. {m.Level}" : string.Empty;
            row.GearScoreText = m.GearScore > 0 ? m.GearScore.ToString("N0", CultureInfo.CurrentCulture) : "—";
            row.CombatPowerText = m.CombatPower > 0 ? NumberFormat.Compact(m.CombatPower) : "—";
            row.LegionText = m.Legion ?? string.Empty;
            row.IsLeader = m.IsLeader;
            row.IsReady = m.IsReady;
            row.ShowReady = snap.IsRoom;
            row.IsLocalPlayer = m.IsLocalPlayer;
        }
    }
}
