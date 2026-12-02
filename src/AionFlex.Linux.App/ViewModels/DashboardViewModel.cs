using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using AionFlex.Core.Interfaces;
using AionFlex.Core.Localization;
using AionFlex.Core.Models;
using AionFlex.Infrastructure.Localization;
using AionFlex.Linux.App.Services;
using AionFlex.Linux.Hosting;
using AionFlex.Linux.Platform.Capture;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AionFlex.Linux.App.ViewModels;

public sealed record LanguageOption(Language Language, string Name);

/// <summary>
/// Janela principal do Myrkgard: estado da captura, configurações e informações.
/// Não é a porta do DashboardWindow original (5039 linhas, quase tudo Pro) — é a casca própria do port,
/// com o que o plano gratuito permite. Páginas Pro (sessões, treino, checklist…) ficam de fora até o
/// entitlement existir (ADR-004 / B-045); ver o mapa de gating em .claude/achados/10.
/// </summary>
public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly OverlayViewModel _overlay;
    private readonly CombatIngestionService _ingestion;
    private readonly OverlaySettingsStore _settings;
    private readonly LocalizationService _localization;
    private readonly ISkillRepository _skills;
    private readonly IFeatureGate _features;

    public DashboardViewModel(OverlayViewModel overlay, CombatIngestionService ingestion,
        OverlaySettingsStore settings, LocalizationService localization, ISkillRepository skills,
        IFeatureGate features)
    {
        _overlay = overlay;
        _ingestion = ingestion;
        _settings = settings;
        _localization = localization;
        _skills = skills;
        _features = features;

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

    /// <summary>
    /// Créditos dos componentes de terceiros. O Myrkgard é a nossa interface, mas a leitura do protocolo
    /// do jogo vem de componentes do AionFlex extraídos do instalador oficial na máquina do usuário —
    /// por honestidade, isso fica visível no app. Ver .claude/claude.md (regras 1 e 2).
    /// </summary>
    public string Credits =>
        "Leitura do protocolo do jogo por componentes do AionFlex, extraídos do instalador oficial nesta " +
        "máquina (nada é redistribuído). Fontes Cinzel, Barlow Semi Condensed e Saira Condensed sob a " +
        "licença SIL Open Font. Projeto independente, sem relação com a NCSoft.";

    public ObservableCollection<RegionOption> Regions { get; }
    public ObservableCollection<LanguageOption> Languages { get; }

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
    public bool IsSettings => Section == "settings";
    public bool IsAbout => Section == "about";

    [RelayCommand]
    private void Show(string section) => Section = section;

    partial void OnSectionChanged(string value)
    {
        OnPropertyChanged(nameof(IsStatus));
        OnPropertyChanged(nameof(IsSettings));
        OnPropertyChanged(nameof(IsAbout));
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
        Devices = _ingestion.Capture is LinuxPcapCaptureService linux && linux.ActiveDeviceNames.Count > 0
            ? string.Join(", ", linux.ActiveDeviceNames)
            : "—";
        Packets = _ingestion.PayloadCount.ToString("N0", CultureInfo.CurrentCulture);
        Events = _ingestion.EventCount.ToString("N0", CultureInfo.CurrentCulture);
        SkillCount = _skills.GetSkillCount().ToString("N0", CultureInfo.CurrentCulture);
        OpacityPercent = Math.Round(_overlay.OverlayOpacity * 100);
    }
}
