using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Application.Services;

/// <summary>Acompanha a coleção de pets ao vivo do jogador cruzada com o catálogo de origens.</summary>
public sealed class PetsService
{
    private readonly IPetCatalogRepository _catalog;
    private readonly object _gate = new();
    private Dictionary<int, int> _levels = new();
    private Dictionary<int, int> _souls = new();

    public PetsService(IPacketParser parser, IPetCatalogRepository catalog, ILocalizationService localization)
    {
        _catalog = catalog;
        localization.LanguageChanged += (_, _) =>
        {
            _catalog.Reload();
            Updated?.Invoke(this, EventArgs.Empty);
        };

        parser.PetCollectionReceived += (_, e) =>
        {
            lock (_gate)
            {
                _levels = new Dictionary<int, int>(e.Levels);
                _souls = new Dictionary<int, int>(e.Souls);
            }
            Updated?.Invoke(this, EventArgs.Empty);
        };

        parser.PetSoulsGained += (_, e) =>
        {
            lock (_gate)
            {
                foreach (var g in e.Gains)
                    _souls[g.PetId] = _souls.GetValueOrDefault(g.PetId) + g.Souls;
            }
            Updated?.Invoke(this, EventArgs.Empty);
        };

        parser.PetLeveledUp += (_, e) =>
        {
            lock (_gate) _levels[e.PetId] = e.NewLevel;
            Updated?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? Updated;

    public int CatalogCount => _catalog.GetAllPets().Count;

    public IReadOnlyList<PetMapDefinition> GetMaps() => _catalog.GetMaps();

    public string? GetPetIconPath(int petId) => _catalog.GetPetIconPath(petId);

    public IReadOnlyList<PetStatus> Snapshot()
    {
        Dictionary<int, int> levels, souls;
        lock (_gate)
        {
            levels = new Dictionary<int, int>(_levels);
            souls = new Dictionary<int, int>(_souls);
        }

        return _catalog.GetAllPets()
            .Select(p =>
            {
                var level = levels.GetValueOrDefault(p.Id);
                var s = souls.GetValueOrDefault(p.Id);
                var need = _catalog.GetSoulsForNextLevel(level);
                return new PetStatus(p, level, s, need, _catalog.GetSources(p.Id));
            })
            .OrderByDescending(p => p.Owned)
            .ThenByDescending(p => p.Level)
            .ThenBy(p => p.Pet.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
