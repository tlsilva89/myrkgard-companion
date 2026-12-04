using MyrkgardCompanion.Domain.Enums;

namespace MyrkgardCompanion.Domain.Entities;

/// <summary>Evento unitário de dano, DoT ou cura observado em combate.</summary>
public sealed class DamageEvent
{
    public long Timestamp { get; init; }
    public int ActorId { get; init; }
    public int TargetId { get; init; }
    public long Damage { get; init; }
    public int SkillCode { get; init; }
    public DamageFlags Flags { get; init; }
    public bool IsDoT { get; init; }
    public bool IsHeal { get; init; }
    public bool IsCrit => Flags.HasFlag(DamageFlags.Critical);
    public bool IsBack => Flags.HasFlag(DamageFlags.BackAttack);
    public bool IsPerfect => Flags.HasFlag(DamageFlags.Perfect);
    public bool IsDouble => Flags.HasFlag(DamageFlags.Double);
    public int MultiHitCount { get; init; }
    public long MultiHitDamage { get; init; }
}
