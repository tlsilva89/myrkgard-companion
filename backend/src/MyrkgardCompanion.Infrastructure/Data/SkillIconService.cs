using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Infrastructure.Data;

/// <summary>Resolve ícones de skills a partir de data/skill_icons.json e data/textures/.</summary>
public sealed class SkillIconService : ISkillIconService
{
    private readonly GameDataPathResolver _paths;
    private readonly Dictionary<int, string> _iconNames = new();

    public SkillIconService(GameDataPathResolver paths, ILogger<SkillIconService> logger)
    {
        _paths = paths;
        var mapPath = paths.Resolve("skill_icons.json");
        if (!File.Exists(mapPath)) return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(mapPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (int.TryParse(prop.Name, out var code) && prop.Value.GetString() is { Length: > 0 } file)
                    _iconNames[code] = file;
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Ignorando skill_icons.json opcional em {Path}", mapPath);
        }
    }

    public string? GetIconPath(int skillCode)
    {
        if (!_iconNames.TryGetValue(skillCode, out var file)
            && !_iconNames.TryGetValue((skillCode / 100) * 100, out file)
            && !_iconNames.TryGetValue((skillCode / 10_000) * 10_000, out file))
        {
            return null;
        }

        var direct = _paths.Resolve("textures", file);
        if (File.Exists(direct)) return direct;

        var nested = _paths.Resolve("textures", "skills", file);
        return File.Exists(nested) ? nested : null;
    }
}
