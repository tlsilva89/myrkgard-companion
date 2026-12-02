namespace MyrkgardCompanion.Domain.Enums;

public enum Language
{
    English,
    Korean,
    Chinese,
}

[Flags]
public enum DamageFlags
{
    None = 0,
    Critical = 1 << 0,
    BackAttack = 1 << 1,
    Perfect = 1 << 2,
    Double = 1 << 3,
    Block = 1 << 4,
    Parry = 1 << 5,
    Evade = 1 << 6,
    DoT = 1 << 7,
    Heal = 1 << 8,
    MultiHit = 1 << 9,
}

public enum BossGuideSeverity
{
    Info,
    Dodge,
    Wipe,
}

public enum EnrageTimerTone
{
    Neutral,
    Warning,
    Critical,
    Enraged,
    Locked,
}

public enum MobRole
{
    Normal,
    Elite,
    Miniboss,
    Boss,
}
