using System.Text.Json;
using AionFlex.Core.Interfaces;
using AionFlex.Core.Localization;
using AionFlex.Infrastructure.Localization;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.Hosting;

/// <summary>Um pet do catálogo.</summary>
public sealed record PetInfo(int Id, string Name, string Family, int Unlock);

/// <summary>Onde conseguir a alma de um pet: monstro que a solta.</summary>
public sealed record PetSource(int MonsterId, string MonsterName, int MonsterLevel);

/// <summary>Estado de um pet para a interface.</summary>
public sealed record PetStatus(PetInfo Pet, int Level, int Souls, int SoulsForNext, IReadOnlyList<PetSource> Sources)
{
    public bool Owned => Level > 0 || Souls > 0;
    /// <summary>0..1 rumo ao próximo nível (1 quando já está no máximo).</summary>
    public double Progress => SoulsForNext <= 0 ? 1 : Math.Clamp((double)Souls / SoulsForNext, 0, 1);
}

/// <summary>
/// Coleção de pets: o que você tem, o que falta e onde achar.
///
/// Os dados ao vivo vêm do próprio jogo pelos eventos do parser (`PetCollectionReceived`,
/// `PetSoulsGained`, `PetLeveledUp`) — é a sua coleção. O catálogo (nomes, famílias, quais monstros
/// soltam cada alma e os limiares de alma por nível) sai de `data/pet_atlas.json`.
/// </summary>
public sealed class PetsService
{
    private readonly LocalizationService _localization;
    private readonly ILogger<PetsService> _logger;
    private readonly Dictionary<int, PetInfo> _pets = new();
    private readonly Dictionary<int, List<PetSource>> _sources = new();
    private readonly List<int> _soulsPerLevel = new();
    private readonly object _gate = new();
    private Dictionary<int, int> _levels = new();
    private Dictionary<int, int> _souls = new();

    public PetsService(IPacketParser parser, LocalizationService localization, ILogger<PetsService> logger)
    {
        _localization = localization;
        _logger = logger;
        LoadAtlas();

        parser.PetCollectionReceived += (_, e) =>
        {
            lock (_gate)
            {
                _levels = new Dictionary<int, int>(e.Collection.Levels);
                _souls = new Dictionary<int, int>(e.Collection.Souls);
            }
            Updated?.Invoke(this, EventArgs.Empty);
        };
        parser.PetSoulsGained += (_, e) =>
        {
            lock (_gate)
            {
                // PetSoulGain(PetId, Souls) traz o ganho; acumulamos sobre o que já havia.
                foreach (var g in e.Gains) _souls[g.PetId] = _souls.GetValueOrDefault(g.PetId) + g.Souls;
            }
            Updated?.Invoke(this, EventArgs.Empty);
        };
        parser.PetLeveledUp += (_, e) =>
        {
            lock (_gate) _levels[e.LevelUp.PetId] = e.LevelUp.NewLevel;
            Updated?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? Updated;

    public int CatalogCount => _pets.Count;

    /// <summary>Quantos pets você já tem.</summary>
    public int OwnedCount
    {
        get { lock (_gate) return _pets.Keys.Count(id => _levels.ContainsKey(id) || _souls.GetValueOrDefault(id) > 0); }
    }

    /// <summary>Estado de todos os pets do catálogo, os seus primeiro.</summary>
    public IReadOnlyList<PetStatus> Snapshot()
    {
        Dictionary<int, int> levels, souls;
        lock (_gate)
        {
            levels = new Dictionary<int, int>(_levels);
            souls = new Dictionary<int, int>(_souls);
        }

        return _pets.Values
            .Select(p =>
            {
                var level = levels.GetValueOrDefault(p.Id);
                var s = souls.GetValueOrDefault(p.Id);
                var need = level >= 0 && level < _soulsPerLevel.Count ? _soulsPerLevel[level] : 0;
                return new PetStatus(p, level, s, need, _sources.GetValueOrDefault(p.Id) ?? []);
            })
            .OrderByDescending(p => p.Owned)
            .ThenByDescending(p => p.Level)
            .ThenBy(p => p.Pet.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void LoadAtlas()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "data", "pet_atlas.json");
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = doc.RootElement;
            var lang = _localization.CurrentLanguage;

            if (root.TryGetProperty("levels", out var levels))
                foreach (var l in levels.EnumerateArray())
                    _soulsPerLevel.Add(l.TryGetProperty("need", out var n) ? n.GetInt32() : 0);

            if (root.TryGetProperty("pets", out var pets))
                foreach (var p in pets.EnumerateObject())
                {
                    if (!int.TryParse(p.Name, out var id)) continue;
                    _pets[id] = new PetInfo(id, LocalizedName(p.Value, lang, $"Pet {id}"),
                        p.Value.TryGetProperty("family", out var f) ? f.GetString() ?? "" : "",
                        p.Value.TryGetProperty("unlock", out var u) ? u.GetInt32() : 0);
                }

            if (root.TryGetProperty("monsters", out var monsters))
                foreach (var m in monsters.EnumerateObject())
                {
                    if (!int.TryParse(m.Name, out var monsterId)) continue;
                    if (!m.Value.TryGetProperty("pets", out var drops)) continue;
                    var name = LocalizedName(m.Value, lang, $"NPC {monsterId}");
                    var level = m.Value.TryGetProperty("level", out var lv) ? lv.GetInt32() : 0;
                    foreach (var d in drops.EnumerateArray())
                    {
                        var petId = d.GetInt32();
                        if (!_sources.TryGetValue(petId, out var list)) _sources[petId] = list = new();
                        list.Add(new PetSource(monsterId, name, level));
                    }
                }

            _logger.LogInformation("Atlas de pets: {Pets} pets, {Sources} com origem conhecida",
                _pets.Count, _sources.Count);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Atlas de pets indisponível em {Path}", path);
        }
    }

    private static string LocalizedName(JsonElement node, Language lang, string fallback)
    {
        if (!node.TryGetProperty("name", out var name)) return fallback;
        var key = lang switch { Language.Korean => "ko", Language.Chinese => "zh", _ => "en" };
        if (name.TryGetProperty(key, out var v) && v.GetString() is { Length: > 0 } s) return s;
        if (name.TryGetProperty("en", out var en) && en.GetString() is { Length: > 0 } e) return e;
        return fallback;
    }
}
