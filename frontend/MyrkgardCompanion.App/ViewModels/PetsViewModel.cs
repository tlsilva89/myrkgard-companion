using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyrkgardCompanion.App.Core.Shared;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;

namespace MyrkgardCompanion.App.ViewModels;

/// <summary>Uma linha do painel de pets.</summary>
public sealed partial class PetRowViewModel : ObservableObject
{
    [ObservableProperty] private int _petId;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _family = "";
    [ObservableProperty] private string _levelText = "";
    [ObservableProperty] private string _soulsText = "";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _owned;
    [ObservableProperty] private bool _maxed;
    [ObservableProperty] private string _whereText = "";
    [ObservableProperty] private string _mapBadge = "";
    [ObservableProperty] private string? _iconPath;
    [ObservableProperty] private bool _isSelected;
}

public sealed partial class PetMapTabViewModel : ObservableObject
{
    public PetMapDefinition Map { get; init; } = null!;
    public int MapId => Map.MapId;
    public string Name => Map.Name;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>
/// Atlas completo de Pets: coleção ao vivo, filtros, busca, mapa interativo de spawns e Kibelisk mais próximo.
/// </summary>
public sealed partial class PetsViewModel : ObservableObject
{
    private readonly PetsService _pets;
    private readonly PlayerLocationService _location;
    private readonly IUiDispatcher _ui;
    private IReadOnlyList<PetStatus> _all = Array.Empty<PetStatus>();
    private IReadOnlyList<PetMapDefinition> _maps = Array.Empty<PetMapDefinition>();

    public PetsViewModel(PetsService pets, PlayerLocationService location, IUiDispatcher ui)
    {
        _pets = pets;
        _location = location;
        _ui = ui;
        _pets.Updated += (_, _) => Refresh();
        _location.Changed += (_, _) => _ui.Post(UpdatePlayerMarker);
        LoadMaps();
        Refresh();
        UpdatePlayerMarker();
    }

    public ObservableCollection<PetRowViewModel> Rows { get; } = new();
    public ObservableCollection<PetMapTabViewModel> MapTabs { get; } = new();

    [ObservableProperty] private string _filter = "all";
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _isEmpty;

    // --- mapa interativo ---
    [ObservableProperty] private PetMapDefinition? _selectedMap;
    [ObservableProperty] private int? _selectedPetId;
    [ObservableProperty] private string _selectedPetName = "Selecione um pet na lista";
    [ObservableProperty] private string _selectedPetMeta = "Clique em um pet para localizar seus pontos de spawn no mapa.";
    [ObservableProperty] private string _selectedPetNearestKibelisk = "";
    [ObservableProperty] private string? _selectedPetIconPath;
    [ObservableProperty] private bool _showKibelisks = true;
    [ObservableProperty] private bool _showAllSpawns;
    [ObservableProperty] private double _mapZoom = 1.0;

    // "Você está aqui": posição do jogador no mapa aberto, em coordenadas [0..1] da imagem.
    [ObservableProperty] private bool _hasPlayerMarker;
    [ObservableProperty] private double _playerU;
    [ObservableProperty] private double _playerV;
    [ObservableProperty] private string _playerMarkerHint = "";

    public bool IsAll => Filter == "all";
    public bool IsMine => Filter == "mine";
    public bool IsMissing => Filter == "missing";
    public bool IsClose => Filter == "close";

    [RelayCommand]
    private void SetFilter(string filter)
    {
        Filter = filter;
        Refresh();
    }

    [RelayCommand]
    private void SelectMap(PetMapTabViewModel? tab)
    {
        if (tab is null) return;
        SelectedMap = tab.Map;
        foreach (var t in MapTabs) t.IsSelected = t.MapId == tab.MapId;
        UpdateSelectedPetDetails();
    }

    [RelayCommand]
    private void SelectPet(PetRowViewModel? row)
    {
        if (row is null) return;
        SelectedPetId = row.PetId;
        foreach (var r in Rows) r.IsSelected = r.PetId == row.PetId;

        // Troca automaticamente para o mapa que possui mais spawns desse pet
        var bestMap = _maps
            .Select(m => (Map: m, Count: m.Spawns.Where(s => s.PetIds.Contains(row.PetId)).Sum(s => s.Points.Count)))
            .Where(x => x.Count > 0)
            .OrderByDescending(x => x.Count)
            .FirstOrDefault();

        if (bestMap.Map is not null)
        {
            SelectedMap = bestMap.Map;
            foreach (var t in MapTabs) t.IsSelected = t.MapId == bestMap.Map.MapId;
        }

        UpdateSelectedPetDetails();
    }

    /// <summary>
    /// Converte a posição do jogador (cm do mundo) para a imagem do mapa aberto — a mesma conta dos
    /// spawns: u = 0,5 + x / (canvasPx * 100). Só marca quando o jogador está no mapa que está à vista.
    /// </summary>
    partial void OnSelectedMapChanged(PetMapDefinition? value) => UpdatePlayerMarker();

    private void UpdatePlayerMarker()
    {
        if (_location.Current is not { } loc || SelectedMap is not { } map || loc.MapId != map.MapId)
        {
            HasPlayerMarker = false;
            PlayerMarkerHint = "";
            return;
        }

        var worldSpan = map.CanvasPx * 100.0;
        PlayerU = Math.Clamp(0.5 + loc.X / worldSpan, 0.0, 1.0);
        PlayerV = Math.Clamp(0.5 + loc.Y / worldSpan, 0.0, 1.0);
        HasPlayerMarker = true;

        var age = DateTimeOffset.UtcNow - loc.At;
        PlayerMarkerHint = age < TimeSpan.FromSeconds(20)
            ? "Você está aqui"
            : $"Você, visto há {FormatAge(age)}";
    }

    private static string FormatAge(TimeSpan age) =>
        age.TotalMinutes < 1 ? $"{age.TotalSeconds:F0}s" :
        age.TotalHours < 1 ? $"{age.TotalMinutes:F0}min" : $"{age.TotalHours:F0}h";

    /// <summary>Abre o mapa onde o jogador está e centraliza nele.</summary>
    [RelayCommand]
    private void GoToPlayer()
    {
        if (_location.Current is not { } loc) return;
        var map = _maps.FirstOrDefault(m => m.MapId == loc.MapId);
        if (map is null) return;

        SelectedMap = map;
        foreach (var t in MapTabs) t.IsSelected = t.MapId == map.MapId;
        UpdateSelectedPetDetails();
        UpdatePlayerMarker();
    }

    [RelayCommand]
    private void ZoomIn() => MapZoom = Math.Clamp(MapZoom * 1.35, 1.0, 8.0);

    [RelayCommand]
    private void ZoomOut() => MapZoom = Math.Clamp(MapZoom / 1.35, 1.0, 8.0);

    [RelayCommand]
    private void ResetZoom() => MapZoom = 1.0;

    partial void OnFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsAll));
        OnPropertyChanged(nameof(IsMine));
        OnPropertyChanged(nameof(IsMissing));
        OnPropertyChanged(nameof(IsClose));
    }

    partial void OnSearchChanged(string value) => Refresh();

    private void LoadMaps()
    {
        _maps = _pets.GetMaps();
        MapTabs.Clear();
        foreach (var m in _maps) MapTabs.Add(new PetMapTabViewModel { Map = m });
        if (MapTabs.Count > 0)
        {
            MapTabs[0].IsSelected = true;
            SelectedMap = MapTabs[0].Map;
        }
    }

    public void Refresh()
    {
        if (_maps.Count == 0) LoadMaps();
        _all = _pets.Snapshot();
        var owned = _all.Count(p => p.Owned);
        Summary = _pets.CatalogCount == 0
            ? "Catálogo de pets indisponível."
            : owned == 0
                ? $"Catálogo: {_pets.CatalogCount} pets · {_maps.Count} mapas — clique em um pet para ver os spawns."
                : string.Create(CultureInfo.CurrentCulture,
                    $"{owned} de {_pets.CatalogCount} pets · faltam {_pets.CatalogCount - owned}");

        var q = _all.AsEnumerable();
        q = Filter switch
        {
            "mine" => q.Where(p => p.Owned),
            "missing" => q.Where(p => !p.Owned),
            "close" => q.Where(p => p.Owned && p.SoulsForNext > 0 && p.Progress >= 0.6),
            _ => q,
        };
        if (!string.IsNullOrWhiteSpace(Search))
            q = q.Where(p => p.Pet.Name.Contains(Search, StringComparison.CurrentCultureIgnoreCase)
                             || p.Pet.Family.Contains(Search, StringComparison.CurrentCultureIgnoreCase));

        var list = q.Take(400).ToList();
        while (Rows.Count < list.Count) Rows.Add(new PetRowViewModel());
        while (Rows.Count > list.Count) Rows.RemoveAt(Rows.Count - 1);

        for (var i = 0; i < list.Count; i++)
        {
            var p = list[i];
            var row = Rows[i];
            if (row.PetId != p.Pet.Id)
            {
                row.PetId = p.Pet.Id;
                row.IconPath = _pets.GetPetIconPath(p.Pet.Id);
            }
            row.Name = p.Pet.Name;
            row.Family = p.Pet.Family;
            row.Owned = p.Owned;
            row.Maxed = p.Owned && p.SoulsForNext <= 0;
            row.LevelText = p.Owned ? $"Nv {p.Level}" : "—";
            row.SoulsText = p.SoulsForNext > 0 ? $"{p.Souls}/{p.SoulsForNext}" : p.Owned ? "máx." : "";
            row.Progress = p.Owned ? p.Progress : 0;
            row.WhereText = Where(p);
            row.MapBadge = BuildMapBadge(p.Pet.Id);
            row.IsSelected = SelectedPetId == p.Pet.Id;
        }
        IsEmpty = Rows.Count == 0;

        // Seleciona automaticamente o primeiro pet com spawns no mapa na primeira abertura
        if (SelectedPetId is null && Rows.Count > 0)
        {
            var firstWithMap = Rows.FirstOrDefault(r => !string.IsNullOrEmpty(r.MapBadge)) ?? Rows[0];
            SelectPet(firstWithMap);
        }
    }

    private string BuildMapBadge(int petId)
    {
        var hit = _maps
            .Select(m => (m.Name, Count: m.Spawns.Where(s => s.PetIds.Contains(petId)).Sum(s => s.Points.Count)))
            .Where(x => x.Count > 0)
            .OrderByDescending(x => x.Count)
            .FirstOrDefault();
        return hit.Count > 0 ? $"{hit.Name} · {hit.Count} pts" : "";
    }

    private void UpdateSelectedPetDetails()
    {
        if (SelectedPetId is not { } petId) return;
        var status = _all.FirstOrDefault(p => p.Pet.Id == petId);
        if (status is null) return;

        SelectedPetName = status.Pet.Name;
        SelectedPetIconPath = _pets.GetPetIconPath(petId);

        var mapSpawns = SelectedMap?.Spawns.Where(s => s.PetIds.Contains(petId)).ToList() ?? new();
        var totalPts = mapSpawns.Sum(s => s.Points.Count);
        var monsters = string.Join(" · ",
            status.Sources.OrderBy(s => s.MonsterLevel).Take(4)
                .Select(s => s.MonsterLevel > 0 ? $"{s.MonsterName} (Nv {s.MonsterLevel})" : s.MonsterName));

        SelectedPetMeta = totalPts > 0 && SelectedMap is not null
            ? $"{status.Pet.Family} · {totalPts} spawns em {SelectedMap.Name} · {(string.IsNullOrEmpty(monsters) ? "ver mapa" : monsters)}"
            : $"{status.Pet.Family} · {(string.IsNullOrEmpty(monsters) ? "Sem spawns mapeados neste mapa" : monsters)}";

        SelectedPetNearestKibelisk = ComputeNearestKibelisk(SelectedMap, mapSpawns);
    }

    private static string ComputeNearestKibelisk(PetMapDefinition? map, List<PetMapSpawnGroup> groups)
    {
        if (map is null || map.Kibelisks.Count == 0 || groups.Count == 0) return "";
        var allPts = groups.SelectMany(g => g.Points).ToList();
        if (allPts.Count == 0) return "";

        var avgX = allPts.Average(p => p.WorldX);
        var avgY = allPts.Average(p => p.WorldY);
        var nearest = map.Kibelisks
            .OrderBy(k => double.Hypot(k.WorldX - avgX, k.WorldY - avgY))
            .First();

        return $"Teleporte mais próximo: {nearest.Name}";
    }

    private static string Where(PetStatus p)
    {
        if (p.Sources.Count == 0) return p.Owned ? "" : "origem desconhecida";
        var top = p.Sources.OrderBy(s => s.MonsterLevel).Take(2)
            .Select(s => s.MonsterLevel > 0 ? $"{s.MonsterName} (Nv {s.MonsterLevel})" : s.MonsterName);
        var text = string.Join(" · ", top);
        return p.Sources.Count > 2 ? $"{text} +{p.Sources.Count - 2}" : text;
    }
}
