using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Infrastructure.Localization;

namespace MyrkgardCompanion.Infrastructure.Data;

/// <summary>Repositório JSON próprio de skills (com catálogo embutido de fallback para o modo demo).</summary>
public sealed class JsonSkillRepository : ISkillRepository
{
    private sealed record SkillNames(string En, string Ko, string Zh);

    private static readonly Dictionary<int, SkillNames> BuiltInFallback = new()
    {
        [11010000] = new("Ferocious Strike", "맹렬한 일격", "猛烈一擊"),
        [11020000] = new("Cleave", "베기", "劈砍"),
        [11260030] = new("Second Wind", "재기", "重振"),
        [13010000] = new("Swift Edge", "신속의 검", "疾風刃"),
        [13020000] = new("Fang Strike", "송곳니 일격", "尖牙一擊"),
        [14020000] = new("Swift Shot", "속사", "速射"),
        [15010000] = new("Flame Bolt", "화염구", "火焰箭"),
        [15020000] = new("Frost Burst", "서리 폭발", "冰霜爆發"),
        [17010000] = new("Smite", "징벌", "懲戒"),
        [17100000] = new("Healing Light", "치유의 빛", "治癒之光"),
    };

    private static readonly HashSet<int> BuiltInDirectHeals = [17100000, 11260030];

    private readonly GameDataPathResolver _paths;
    private readonly ILocalizationService _localization;
    private readonly ILogger<JsonSkillRepository> _logger;

    private readonly ConcurrentDictionary<int, SkillNames> _skills = new();
    private readonly HashSet<int> _directHeals = new(BuiltInDirectHeals);
    private Dictionary<int, int[]> _attackSkillsByPrefix = new()
    {
        [11] = [11010000, 11020000],
        [13] = [13010000, 13020000],
        [14] = [14020000],
        [15] = [15010000, 15020000],
        [17] = [17010000],
    };

    public JsonSkillRepository(
        GameDataPathResolver paths,
        ILocalizationService localization,
        ILogger<JsonSkillRepository> logger)
    {
        _paths = paths;
        _localization = localization;
        _logger = logger;
        foreach (var kv in BuiltInFallback) _skills[kv.Key] = kv.Value;
    }

    public Task ReloadAsync(CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var skillsPath = _paths.Resolve("skills.json");
            if (File.Exists(skillsPath))
            {
                LoadSkillsFile(skillsPath);
            }
            else
            {
                _logger.LogInformation("skills.json não encontrado em {Path}; usando {Count} skills embutidas",
                    skillsPath, _skills.Count);
            }

            LoadOptionalFlatMap(_paths.Resolve("npc_skills.json"));
            LoadOptionalFlatMap(_paths.Resolve("theostones.json"));
            LoadOptionalDirectHeals(_paths.Resolve("skill_effect_types.json"));
        }, ct);
    }

    public string GetSkillName(int skillCode)
    {
        if (!TryGetSkillNames(skillCode, out var names))
            return $"Skill {skillCode}";

        return _localization.CurrentLanguage switch
        {
            Language.Korean when !string.IsNullOrWhiteSpace(names.Ko) => names.Ko,
            Language.Chinese when !string.IsNullOrWhiteSpace(names.Zh) => names.Zh,
            _ => !string.IsNullOrWhiteSpace(names.En) ? names.En : $"Skill {skillCode}",
        };
    }

    public int GetSkillCount() => _skills.Count;

    public bool IsDirectHealSkill(int skillCode) =>
        _directHeals.Contains(skillCode)
        || _directHeals.Contains((skillCode / 100) * 100)
        || _directHeals.Contains((skillCode / 10_000) * 10_000);

    private bool TryGetSkillNames(int skillCode, out SkillNames names)
    {
        if (_skills.TryGetValue(skillCode, out names!)) return true;

        var hundredBase = (skillCode / 100) * 100;
        if (hundredBase != skillCode && _skills.TryGetValue(hundredBase, out names!)) return true;

        // Pacotes de dano trazem sufixo de especialização/nível nos 4 últimos dígitos (ex.: 17090340 → 17090000).
        var specBase = (skillCode / 10_000) * 10_000;
        if (specBase != hundredBase && _skills.TryGetValue(specBase, out names!)) return true;

        names = default!;
        return false;
    }

    public IReadOnlyDictionary<int, int[]> GetAttackSkillsByClassPrefix() => _attackSkillsByPrefix;

    private void LoadSkillsFile(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = doc.RootElement;
        var attackMap = new Dictionary<int, int[]>();

        if (root.TryGetProperty("classes", out var classes) && classes.ValueKind == JsonValueKind.Object)
        {
            foreach (var cls in classes.EnumerateObject())
            {
                var prefix = cls.Value.TryGetProperty("prefix", out var p) ? p.GetInt32() : 0;
                var attacks = new List<int>();

                if (cls.Value.TryGetProperty("skills", out var skills) && skills.ValueKind == JsonValueKind.Object)
                {
                    foreach (var s in skills.EnumerateObject())
                    {
                        if (!int.TryParse(s.Name, out var code)) continue;
                        var names = ReadNames(s.Value, $"Skill {code}");
                        _skills[code] = names;

                        if (s.Value.TryGetProperty("cat", out var cat) && cat.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var c in cat.EnumerateArray())
                            {
                                var catName = c.GetString();
                                if (catName == "Attack" && attacks.Count < 8) attacks.Add(code);
                                if (catName == "Heal") _directHeals.Add(code);
                            }
                        }
                    }
                }

                if (prefix > 0 && attacks.Count > 0)
                    attackMap[prefix] = attacks.ToArray();
            }
        }

        if (attackMap.Count > 0) _attackSkillsByPrefix = attackMap;

        foreach (var section in new[] { "spirits", "npcSkills" })
        {
            if (root.TryGetProperty(section, out var node) && node.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in node.EnumerateObject())
                {
                    if (int.TryParse(entry.Name, out var code))
                        _skills[code] = ReadNames(entry.Value, $"Skill {code}");
                }
            }
        }
    }

    private void LoadOptionalFlatMap(string path)
    {
        if (!File.Exists(path)) return;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (int.TryParse(prop.Name, out var code) && prop.Value.ValueKind == JsonValueKind.Object)
                    _skills[code] = ReadNames(prop.Value, $"Skill {code}");
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Ignorando arquivo opcional {Path}", path);
        }
    }

    private void LoadOptionalDirectHeals(string path)
    {
        if (!File.Exists(path)) return;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            foreach (var propName in new[] { "healSkills", "pureHeals" })
            {
                if (doc.RootElement.TryGetProperty(propName, out var heals) && heals.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in heals.EnumerateArray())
                        if (item.TryGetInt32(out var code)) _directHeals.Add(code);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Ignorando arquivo opcional {Path}", path);
        }
    }

    private static SkillNames ReadNames(JsonElement obj, string fallback)
    {
        var en = obj.TryGetProperty("en", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() ?? fallback : fallback;
        var ko = obj.TryGetProperty("ko", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() ?? en : en;
        var zh = obj.TryGetProperty("zh", out var z) && z.ValueKind == JsonValueKind.String ? z.GetString() ?? en : en;
        return new SkillNames(en, ko, zh);
    }
}
