using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Infrastructure.Localization;

namespace MyrkgardCompanion.Infrastructure.Data;

/// <summary>Repositório JSON do catálogo de pets, monstros de origem, mapas, spawns e Kibelisks (data/pet_atlas.json).</summary>
public sealed class JsonPetCatalogRepository : IPetCatalogRepository
{
    private readonly GameDataPathResolver _paths;
    private readonly ILocalizationService _localization;
    private readonly ILogger<JsonPetCatalogRepository> _logger;
    private readonly object _lock = new();

    private Dictionary<int, PetInfo> _pets = new();
    private Dictionary<int, List<PetSource>> _sources = new();
    private List<PetMapDefinition> _maps = new();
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

    public IReadOnlyList<PetMapDefinition> GetMaps()
    {
        lock (_lock) return _maps.ToList();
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
            var monsterMeta = new Dictionary<int, (string Name, int Level, List<int> PetIds)>();
            var soulsPerLevel = new List<int>();
            var maps = new List<PetMapDefinition>();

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
                    var droppedPets = new List<int>();

                    foreach (var d in drops.EnumerateArray())
                    {
                        if (!d.TryGetInt32(out var petId)) continue;
                        droppedPets.Add(petId);
                        if (!sources.TryGetValue(petId, out var list)) sources[petId] = list = new();
                        list.Add(new PetSource(monsterId, name, level));
                    }

                    monsterMeta[monsterId] = (name, level, droppedPets);
                }
            }

            if (root.TryGetProperty("maps", out var mapsEl) && mapsEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var me in mapsEl.EnumerateObject())
                {
                    if (!int.TryParse(me.Name, out var mapId)) continue;
                    var node = me.Value;
                    var key = node.TryGetProperty("key", out var k) ? k.GetString() ?? me.Name : me.Name;
                    var mapName = LocalizedName(node, lang, key);
                    var canvasPx = node.TryGetProperty("canvasPx", out var cp) && cp.TryGetInt32(out var cpx) && cpx > 0 ? cpx : 8192;
                    var worldSpan = canvasPx * 100.0; // 1 pixel no canvas = 100 cm (1 m) no UE5

                    string? imagePath = null;
                    if (node.TryGetProperty("image", out var imgEl) && imgEl.GetString() is { Length: > 0 } rel)
                    {
                        var resolved = _paths.Resolve(rel.Split('/'));
                        if (File.Exists(resolved)) imagePath = resolved;
                    }

                    var spawnGroups = new List<PetMapSpawnGroup>();
                    if (node.TryGetProperty("spawns", out var spawnsEl) && spawnsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var sp in spawnsEl.EnumerateArray())
                        {
                            if (sp.ValueKind != JsonValueKind.Array || sp.GetArrayLength() < 2) continue;
                            if (!sp[0].TryGetInt32(out var monsterId)) continue;

                            var points = new List<PetSpawnPoint>();
                            for (var i = 1; i < sp.GetArrayLength(); i++)
                            {
                                var pt = sp[i];
                                if (pt.ValueKind != JsonValueKind.Array || pt.GetArrayLength() < 2) continue;
                                var wx = pt[0].GetInt32();
                                var wy = pt[1].GetInt32();
                                var wz = pt.GetArrayLength() >= 3 ? pt[2].GetInt32() : 0;
                                var u = Math.Clamp(0.5 + wx / worldSpan, 0.0, 1.0);
                                var v = Math.Clamp(0.5 + wy / worldSpan, 0.0, 1.0);
                                points.Add(new PetSpawnPoint(u, v, wx, wy, wz));
                            }

                            if (points.Count == 0) continue;
                            var (mName, mLevel, mPets) = monsterMeta.TryGetValue(monsterId, out var mm)
                                ? mm
                                : ($"NPC #{monsterId}", 0, new List<int>());
                            spawnGroups.Add(new PetMapSpawnGroup(monsterId, mName, mLevel, mPets, points));
                        }
                    }

                    var kibelisks = new List<MapKibelisk>();
                    if (node.TryGetProperty("kibelisks", out var kibEl) && kibEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var kb in kibEl.EnumerateArray())
                        {
                            if (!kb.TryGetProperty("pos", out var posEl) || posEl.ValueKind != JsonValueKind.Array || posEl.GetArrayLength() < 2)
                                continue;
                            var wx = posEl[0].GetInt32();
                            var wy = posEl[1].GetInt32();
                            var u = Math.Clamp(0.5 + wx / worldSpan, 0.0, 1.0);
                            var v = Math.Clamp(0.5 + wy / worldSpan, 0.0, 1.0);
                            var kbName = LocalizedName(kb, lang, "Kibelisk");
                            var race = kb.TryGetProperty("race", out var r) ? r.GetString() ?? "" : "";
                            kibelisks.Add(new MapKibelisk(kbName, race, u, v, wx, wy));
                        }
                    }

                    maps.Add(new PetMapDefinition(mapId, key, mapName, canvasPx, imagePath, spawnGroups, kibelisks));
                }
            }

            lock (_lock)
            {
                _pets = pets;
                _sources = sources;
                _maps = maps;
                _soulsPerLevel = soulsPerLevel;
            }

            _logger.LogInformation("Atlas de pets carregado: {Pets} pets, {Maps} mapas, {Sources} com origem",
                pets.Count, maps.Count, sources.Count);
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
