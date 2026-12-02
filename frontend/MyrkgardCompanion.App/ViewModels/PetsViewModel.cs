using System.Collections.ObjectModel;
using System.Globalization;
using AionFlex.Linux.Hosting;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AionFlex.Linux.App.ViewModels;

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
    [ObservableProperty] private string? _iconPath;
}

/// <summary>
/// Painel de pets: a sua coleção ao vivo (do próprio jogo), o que falta e onde caçar.
/// Filtros: todos · só os meus · faltando · quase lá (perto de subir de nível).
/// </summary>
public sealed partial class PetsViewModel : ObservableObject
{
    private readonly PetsService _pets;
    private IReadOnlyList<PetStatus> _all = Array.Empty<PetStatus>();

    public PetsViewModel(PetsService pets)
    {
        _pets = pets;
        _pets.Updated += (_, _) => Refresh();
        Refresh();
    }

    public ObservableCollection<PetRowViewModel> Rows { get; } = new();

    [ObservableProperty] private string _filter = "mine";
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _isEmpty;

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

    partial void OnFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsAll));
        OnPropertyChanged(nameof(IsMine));
        OnPropertyChanged(nameof(IsMissing));
        OnPropertyChanged(nameof(IsClose));
    }

    partial void OnSearchChanged(string value) => Refresh();

    public void Refresh()
    {
        _all = _pets.Snapshot();
        var owned = _all.Count(p => p.Owned);
        Summary = _pets.CatalogCount == 0
            ? "Catálogo de pets indisponível."
            : owned == 0
                ? $"Nenhum pet lido ainda — entre no jogo com o Myrkgard aberto. Catálogo: {_pets.CatalogCount}."
                : string.Create(CultureInfo.CurrentCulture,
                    $"{owned} de {_pets.CatalogCount} pets · faltam {_pets.CatalogCount - owned}");

        var q = _all.AsEnumerable();
        q = Filter switch
        {
            "mine" => q.Where(p => p.Owned),
            "missing" => q.Where(p => !p.Owned),
            // "quase lá": tem o pet, não está no máximo e já passou de 60% rumo ao próximo nível
            "close" => q.Where(p => p.Owned && p.SoulsForNext > 0 && p.Progress >= 0.6),
            _ => q,
        };
        if (!string.IsNullOrWhiteSpace(Search))
            q = q.Where(p => p.Pet.Name.Contains(Search, StringComparison.CurrentCultureIgnoreCase));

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
                var icon = Path.Combine(AppContext.BaseDirectory, "data", "pet_atlas", "icons", $"{p.Pet.Id}.png");
                row.IconPath = File.Exists(icon) ? icon : null;
            }
            row.Name = p.Pet.Name;
            row.Family = p.Pet.Family;
            row.Owned = p.Owned;
            row.Maxed = p.Owned && p.SoulsForNext <= 0;
            row.LevelText = p.Owned ? $"Nv {p.Level}" : "—";
            row.SoulsText = p.SoulsForNext > 0 ? $"{p.Souls}/{p.SoulsForNext}" : p.Owned ? "máx." : "";
            row.Progress = p.Owned ? p.Progress : 0;
            row.WhereText = Where(p);
        }
        IsEmpty = Rows.Count == 0;
    }

    private static string Where(PetStatus p)
    {
        if (p.Sources.Count == 0) return p.Owned ? "" : "origem desconhecida";
        var top = p.Sources.OrderBy(s => s.MonsterLevel).Take(3)
            .Select(s => s.MonsterLevel > 0 ? $"{s.MonsterName} (nv {s.MonsterLevel})" : s.MonsterName);
        var text = string.Join(" · ", top);
        return p.Sources.Count > 3 ? $"{text} +{p.Sources.Count - 3}" : text;
    }
}
