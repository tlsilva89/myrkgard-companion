using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Infrastructure.Localization;

namespace MyrkgardCompanion.Infrastructure.Data;

/// <summary>Repositório JSON do catálogo de pets e monstros de origem (data/pet_atlas.json).</summary>
public sealed class JsonPetCatalogRepository : IPetCatalogRepository
{
    private readonly GameDataPathResolver _paths;
    private readonly ILocalizationService _localization;
    private readonly ILogger<JsonPetCatalogRepository> _logger;
    private readonly object _lock = new();

    private Dictionary<int, PetInfo> _pets = new();
    private Dictionary<int, List<PetSource>> _sources = new();
    private List<int> _soulsPerLevel = new();

    public JsonPetCatalogRepository(
        GameDataPathResolver paths,
        ILocalizationService localization,
        ILogger<JsonPetCatalogRepository> logger)
    {
        _paths = paths;
        _localization = localization;
        _logger = logger;
        Reload();
    }

    public IReadOnlyList<PetInfo> GetAllPets()
    {
        lock (_lock) return _pets.Values.ToList();
    }

    public IReadOnlyList<PetSource> GetSources(int petId)
    {
        lock (_lock) return _sources.TryGetValue(petId, out var list) ? list : Array.Empty<PetSource>();
    }

    public int GetSoulsForNextLevel(int currentLevel)
    {
        lock (_lock) return currentLevel >= 0 && currentLevel < _soulsPerLevel.Count ? _soulsPerLevel[currentLevel] : 0;
    }

    public string? GetPetIconPath(int petId)
    {
        var path = _paths.Resolve("pet_atlas", "icons", $"{petId}.png");
        return File.Exists(path) ? path : null;
    }

    public void Reload()
    {
        var path = _paths.Resolve("pet_atlas.json");
        if (!File.Exists(path)) return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = doc.RootElement;
            var lang = _localization.CurrentLanguage;

            var pets = new Dictionary<int, PetInfo>();
            var sources = new Dictionary<int, List<PetSource>>();
            var soulsPerLevel = new List<int>();

            if (root.TryGetProperty("levels", out var levels) && levels.ValueKind == JsonValueKind.Array)
            {
                foreach (var l in levels.EnumerateArray())
                    soulsPerLevel.Add(l.TryGetProperty("need", out var n) && n.TryGetInt32(out var v) ? v : 0);
            }

            if (root.TryGetProperty("pets", out var petsEl) && petsEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in petsEl.EnumerateObject())
                {
                    if (!int.TryParse(p.Name, out var id)) continue;
                    pets[id] = new PetInfo(
                        id,
                        LocalizedName(p.Value, lang, $"Pet {id}"),
                        p.Value.TryGetProperty("family", out var f) ? f.GetString() ?? "" : "",
                        p.Value.TryGetProperty("unlock", out var u) && u.TryGetInt32(out var uv) ? uv : 0);
                }
            }

            if (root.TryGetProperty("monsters", out var monstersEl) && monstersEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var m in monstersEl.EnumerateObject())
                {
                    if (!int.TryParse(m.Name, out var monsterId)) continue;
                    if (!m.Value.TryGetProperty("pets", out var drops) || drops.ValueKind != JsonValueKind.Array) continue;
                    var name = LocalizedName(m.Value, lang, $"NPC {monsterId}");
                    var level = m.Value.TryGetProperty("level", out var lv) && lv.TryGetInt32(out var lvv) ? lvv : 0;

                    foreach (var d in drops.EnumerateArray())
                    {
                        if (!d.TryGetInt32(out var petId)) continue;
                        if (!sources.TryGetValue(petId, out var list)) sources[petId] = list = new();
                        list.Add(new PetSource(monsterId, name, level));
                    }
                }
            }

            lock (_lock)
            {
                _pets = pets;
                _sources = sources;
                _soulsPerLevel = soulsPerLevel;
            }

            _logger.LogInformation("Atlas de pets carregado: {Pets} pets, {Sources} com origem", pets.Count, sources.Count);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Atlas de pets indisponível em {Path}", path);
        }
    }

    private static string LocalizedName(JsonElement node, Language lang, string fallback)
    {
        if (!node.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.Object) return fallback;
        var key = LocalizationService.LanguageKey(lang);
        if (name.TryGetProperty(key, out var v) && v.GetString() is { Length: > 0 } s) return s;
        if (name.TryGetProperty("en", out var en) && en.GetString() is { Length: > 0 } e) return e;
        return fallback;
    }
}
