using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Infrastructure.Data;

/// <summary>Repositório JSON próprio de NPCs/mobs/chefes.</summary>
public sealed class JsonMobRepository : IMobRepository
{
    private sealed record MobEntry(int NpcId, string En, string Ko, string Zh, MobRole Role, int Level, int? EnrageSeconds);

    private readonly GameDataPathResolver _paths;
    private readonly ILocalizationService _localization;
    private readonly ILogger<JsonMobRepository> _logger;
    private readonly ConcurrentDictionary<int, MobEntry> _mobs = new();

    public JsonMobRepository(
        GameDataPathResolver paths,
        ILocalizationService localization,
        ILogger<JsonMobRepository> logger)
    {
        _paths = paths;
        _localization = localization;
        _logger = logger;
    }

    public Task ReloadAsync(CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var mobsPath = _paths.Resolve("mobs.json");
            if (File.Exists(mobsPath)) LoadMobsFile(mobsPath);
            else _logger.LogInformation("mobs.json não encontrado em {Path}; seguindo sem catálogo de mobs", mobsPath);
        }, ct);
    }

    public string? GetMobName(int npcId) =>
        _mobs.TryGetValue(npcId, out var entry) ? SelectName(entry) : null;

    public MobDefinition? GetMob(int npcId) =>
        _mobs.TryGetValue(npcId, out var entry)
            ? new MobDefinition(entry.NpcId, SelectName(entry), entry.Role, entry.Level, entry.EnrageSeconds)
            : null;

    public bool IsBoss(int npcId) =>
        _mobs.TryGetValue(npcId, out var entry) && entry.Role is MobRole.Boss or MobRole.Miniboss;

    private string SelectName(MobEntry entry) => _localization.CurrentLanguage switch
    {
        Language.Korean when !string.IsNullOrWhiteSpace(entry.Ko) => entry.Ko,
        Language.Chinese when !string.IsNullOrWhiteSpace(entry.Zh) => entry.Zh,
        _ => entry.En,
    };

    private void LoadMobsFile(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = doc.RootElement;

        if (root.TryGetProperty("dungeons", out var dungeons) && dungeons.ValueKind == JsonValueKind.Object)
        {
            foreach (var d in dungeons.EnumerateObject())
            {
                if (d.Value.TryGetProperty("npcs", out var npcs) && npcs.ValueKind == JsonValueKind.Object)
                    ReadNpcMap(npcs);
            }
        }

        if (root.TryGetProperty("world", out var world) && world.ValueKind == JsonValueKind.Object)
        {
            // Layout real do mobs.json: world.npcs = { "<npcId>": { en, ko, zh, role, level } }
            if (world.TryGetProperty("npcs", out var rootWorldNpcs) && rootWorldNpcs.ValueKind == JsonValueKind.Object)
                ReadNpcMap(rootWorldNpcs);

            foreach (var zone in world.EnumerateObject())
            {
                if (zone.Name == "npcs") continue;
                if (zone.Value.TryGetProperty("npcs", out var npcs) && npcs.ValueKind == JsonValueKind.Object)
                    ReadNpcMap(npcs);
                else if (int.TryParse(zone.Name, out var directId) && zone.Value.ValueKind == JsonValueKind.Object)
                    AddEntry(directId, zone.Value);
            }
        }
    }

    private void ReadNpcMap(JsonElement npcs)
    {
        foreach (var entry in npcs.EnumerateObject())
        {
            if (int.TryParse(entry.Name, out var npcId) && entry.Value.ValueKind == JsonValueKind.Object)
                AddEntry(npcId, entry.Value);
        }
    }

    private void AddEntry(int npcId, JsonElement obj)
    {
        var en = obj.TryGetProperty("en", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() ?? $"NPC #{npcId}" : $"NPC #{npcId}";
        var ko = obj.TryGetProperty("ko", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() ?? en : en;
        var zh = obj.TryGetProperty("zh", out var z) && z.ValueKind == JsonValueKind.String ? z.GetString() ?? en : en;
        var level = obj.TryGetProperty("level", out var lv) && lv.TryGetInt32(out var l) ? l : 0;
        var roleStr = obj.TryGetProperty("role", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
        var role = roleStr?.ToLowerInvariant() switch
        {
            "boss" => MobRole.Boss,
            "miniboss" => MobRole.Miniboss,
            "elite" => MobRole.Elite,
            _ => MobRole.Normal,
        };
        int? enrage = obj.TryGetProperty("enrageSeconds", out var enr) && enr.TryGetInt32(out var sec) ? sec : null;
        _mobs[npcId] = new MobEntry(npcId, en, ko, zh, role, level, enrage);
    }
}
