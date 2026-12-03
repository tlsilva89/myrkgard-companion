using MyrkgardCompanion.Domain.Enums;

namespace MyrkgardCompanion.Domain.Entities;

/// <summary>Estatísticas agregadas de uma skill específica de um jogador.</summary>
public sealed class SkillStatistics
{
    public int SkillCode { get; init; }
    public string SkillName { get; set; } = string.Empty;
    public int Times { get; set; }
    public long DamageAmount { get; set; }
    public long MinDamage { get; set; } = long.MaxValue;
    public long MaxDamage { get; set; }
    public int DotTimes { get; set; }
    public long DotDamageAmount { get; set; }
    public int CritTimes { get; set; }
    public int BackTimes { get; set; }
    public int PerfectTimes { get; set; }
    public int DoubleTimes { get; set; }
    public int MultiHitCount { get; set; }
    public long MultiHitDamage { get; set; }
}

/// <summary>Estatísticas agregadas de um jogador no encontro atual.</summary>
public sealed class PlayerStatistics
{
    public int PlayerId { get; init; }
    public string Nickname { get; set; } = string.Empty;
    public JobClass Job { get; set; }
    public int GearScore { get; set; }
    public long CombatPower { get; set; }
    public long TotalDamage { get; set; }
    public long HealAmount { get; set; }
    public double Dps { get; set; }
    public double DamageContribution { get; set; }
    public int TotalHits { get; set; }
    public int CritHits { get; set; }
    public int BackHits { get; set; }
    public Dictionary<int, SkillStatistics> SkillBreakdown { get; init; } = new();
}

/// <summary>Instantâneo de combate (dano ou cura) calculado pelo motor de DPS.</summary>
public sealed class DpsSnapshot
{
    public static readonly DpsSnapshot Empty = new();

    public string TargetName { get; init; } = string.Empty;
    public int? TargetId { get; init; }
    public long BattleTimeMs { get; init; }
    public IReadOnlyDictionary<int, PlayerStatistics> PlayerStats { get; init; } = new Dictionary<int, PlayerStatistics>();
}
