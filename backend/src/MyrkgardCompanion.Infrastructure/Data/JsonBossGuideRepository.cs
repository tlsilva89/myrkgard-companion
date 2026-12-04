using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;

namespace MyrkgardCompanion.Infrastructure.Data;

/// <summary>Carrega guias de mecânicas de chefe a partir de data/boss_guides.json (opcional).</summary>
public sealed class JsonBossGuideRepository : IBossGuideRepository
{
    private readonly Dictionary<int, BossGuideDefinition> _guides = new();

    public JsonBossGuideRepository(GameDataPathResolver paths, ILogger<JsonBossGuideRepository> logger)
    {
        var path = paths.Resolve("boss_guides.json");
        if (!File.Exists(path)) return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            if (!doc.RootElement.TryGetProperty("bosses", out var bosses)) return;

            foreach (var b in bosses.EnumerateArray())
            {
                var npcId = b.TryGetProperty("npcId", out var id) && id.TryGetInt32(out var nid) ? nid : 0;
                if (npcId <= 0) continue;

                var name = b.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? $"Boss #{npcId}" : $"Boss #{npcId}";
                var enrage = b.TryGetProperty("enrageSeconds", out var e) && e.TryGetInt32(out var es) ? es : 0;
                var mechanics = new List<BossGuideMechanic>();

                if (b.TryGetProperty("mechanics", out var mechs) && mechs.ValueKind == JsonValueKind.Array)
                {
                    foreach (var m in mechs.EnumerateArray())
                    {
                        var mid = m.TryGetProperty("id", out var mp) ? mp.GetString() ?? Guid.NewGuid().ToString("N")[..6] : Guid.NewGuid().ToString("N")[..6];
                        var title = m.TryGetProperty("title", out var mt) ? mt.GetString() ?? "" : "";
                        var action = m.TryGetProperty("action", out var ma) ? ma.GetString() ?? "" : "";
                        var dur = m.TryGetProperty("durationMs", out var md) && md.TryGetInt32(out var dms) ? dms : 4000;
                        int? cd = m.TryGetProperty("cooldownMs", out var mc) && mc.TryGetInt32(out var cms) ? cms : null;
                        int? hpGate = m.TryGetProperty("hpGate", out var hg) && hg.TryGetInt32(out var hpv) ? hpv : null;
                        var sevStr = m.TryGetProperty("severity", out var ms) ? ms.GetString() : null;
                        var sev = sevStr?.ToLowerInvariant() switch
                        {
                            "wipe" => BossGuideSeverity.Wipe,
                            "dodge" => BossGuideSeverity.Dodge,
                            _ => BossGuideSeverity.Info,
                        };

                        var codes = new List<int>();
                        if (m.TryGetProperty("skillCodes", out var sc) && sc.ValueKind == JsonValueKind.Array)
                            foreach (var c in sc.EnumerateArray())
                                if (c.TryGetInt32(out var code)) codes.Add(code);

                        mechanics.Add(new BossGuideMechanic(mid, codes, title, action, sev, dur, cd, hpGate));
                    }
                }

                _guides[npcId] = new BossGuideDefinition(npcId, name, enrage, mechanics);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao carregar boss_guides.json em {Path}", path);
        }
    }

    public BossGuideDefinition? GetGuide(int npcId) =>
        _guides.TryGetValue(npcId, out var guide) ? guide : null;
}
