namespace MyrkgardCompanion.Domain.Enums;

/// <summary>Classes jogáveis do AION 2 (prefixos de código de skill 11..18).</summary>
public enum JobClass
{
    Unknown = 0,
    Gladiator = 11,
    Templar = 12,
    Assassin = 13,
    Ranger = 14,
    Sorcerer = 15,
    Spiritmaster = 16,
    Cleric = 17,
    Chanter = 18,
    Elementalist = 19,
}

public static class JobClassExtensions
{
    /// <summary>Infere a classe a partir do prefixo de 2 dígitos do código de skill (ex.: 15xxxxxx → Sorcerer).</summary>
    public static JobClass InferFromSkillCode(int skillCode)
    {
        if (skillCode < 10_000_000) return JobClass.Unknown;
        var prefix = skillCode / 1_000_000;
        return Enum.IsDefined(typeof(JobClass), prefix) ? (JobClass)prefix : JobClass.Unknown;
    }
}
