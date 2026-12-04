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
    Fighter = 20,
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

    /// <summary>
    /// Converte o <c>pcId</c> enviado em pacotes de sala/grupo do AION 2 para <see cref="JobClass"/>.
    /// Os valores 1..4 são reservados (base); cada classe jogável ocupa um bloco de 4 valores
    /// (raça × gênero) a partir de 5:
    /// 5..8 Gladiator, 9..12 Templar, 13..16 Ranger, 17..20 Assassin, 21..24 Spiritmaster,
    /// 25..28 Sorcerer, 29..32 Cleric, 33..36 Chanter, 37..40 Fighter.
    /// </summary>
    public static JobClass FromPcId(int pcId)
    {
        if (pcId < 5) return JobClass.Unknown;
        return ((pcId - 5) / 4) switch
        {
            0 => JobClass.Gladiator,
            1 => JobClass.Templar,
            2 => JobClass.Ranger,
            3 => JobClass.Assassin,
            4 => JobClass.Spiritmaster,
            5 => JobClass.Sorcerer,
            6 => JobClass.Cleric,
            7 => JobClass.Chanter,
            8 => JobClass.Fighter,
            _ => JobClass.Unknown,
        };
    }
}
