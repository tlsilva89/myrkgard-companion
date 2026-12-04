using MyrkgardCompanion.Domain.Enums;

namespace MyrkgardCompanion.Domain.Entities;

/// <summary>Resumo de uma skill gravada em uma luta ou sessão de treino.</summary>
public sealed record FightSkillRecord(
    int SkillCode,
    string SkillName,
    long TotalDamage,
    int Hits,
    int CritHits,
    long DotDamage);

/// <summary>Estatísticas de um participante em uma luta salva.</summary>
public sealed record FightParticipantRecord(
    int PlayerId,
    string Nickname,
    JobClass Job,
    long TotalDamage,
    double Dps,
    double DamageContribution,
    long HealAmount,
    int TotalHits,
    int CritHits,
    int BackHits,
    IReadOnlyList<FightSkillRecord> TopSkills);

/// <summary>Registro persistido de uma luta encerrada (chefe ou encontro).</summary>
public sealed record FightRecord(
    string Id,
    DateTimeOffset StartedAtUtc,
    long DurationMs,
    string TargetName,
    int? TargetNpcId,
    bool IsBoss,
    bool IsDemo,
    long TotalGroupDamage,
    double GroupDps,
    double LocalPlayerDps,
    long LocalPlayerDamage,
    bool IsNewPersonalBest,
    IReadOnlyList<FightParticipantRecord> Participants);

/// <summary>Recorde pessoal de DPS por alvo/chefe.</summary>
public sealed record PersonalBestRecord(
    string TargetKey,
    string TargetName,
    JobClass Job,
    double BestDps,
    long BestDamage,
    long DurationMs,
    DateTimeOffset AchievedAtUtc,
    string FightId);

/// <summary>Sessão de treino em boneco (dummy) salva para comparação A/B.</summary>
public sealed record TrainingRun(
    string Id,
    string Label,
    DateTimeOffset StartedAtUtc,
    int TargetDurationSeconds,
    long ActualDurationMs,
    long TotalDamage,
    double Dps,
    int TotalHits,
    int CritHits,
    int BackHits,
    IReadOnlyList<FightSkillRecord> Skills)
{
    public double CritRate => TotalHits > 0 ? 100.0 * CritHits / TotalHits : 0;
    public double BackRate => TotalHits > 0 ? 100.0 * BackHits / TotalHits : 0;
}

/// <summary>Variação de uma skill específica na comparação A/B entre duas sessões de treino.</summary>
public sealed record TrainingSkillDelta(
    int SkillCode,
    string SkillName,
    double DpsA,
    double DpsB,
    double DpsDelta,
    double DpsDeltaPercent,
    int HitsA,
    int HitsB);

/// <summary>Resultado completo da comparação A/B entre duas sessões de treino (B em relação a A).</summary>
public sealed record TrainingComparisonResult(
    TrainingRun RunA,
    TrainingRun RunB,
    double DpsDelta,
    double DpsDeltaPercent,
    double CritRateDelta,
    IReadOnlyList<TrainingSkillDelta> SkillDeltas);

/// <summary>Entrada de dano recebido pelo jogador local (para Death Recap / análise defensiva).</summary>
public sealed record DamageTakenEntry(
    long TimestampMs,
    int AttackerId,
    string AttackerName,
    int SkillCode,
    string SkillName,
    long Damage,
    bool IsCrit,
    double? TargetHpPercentAfter);
