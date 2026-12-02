using MyrkgardCompanion.Domain.Enums;

namespace MyrkgardCompanion.Domain.Entities;

/// <summary>Definição de uma mecânica de chefe no guia de encontro.</summary>
public sealed record BossGuideMechanic(
    string Id,
    IReadOnlyList<int> SkillCodes,
    string Title,
    string Action,
    BossGuideSeverity Severity,
    int DurationMs,
    int? CooldownMs = null,
    int? HpGatePercent = null);

/// <summary>Próxima mecânica esperada com estimativa de tempo restante.</summary>
public sealed record BossGuideUpcoming(BossGuideMechanic Mechanic, long EtaMs);

/// <summary>Estado calculado do guia de chefe para exibição no banner do overlay.</summary>
public sealed record BossGuideView(
    BossGuideMechanic? Now,
    IReadOnlyList<BossGuideUpcoming> Next,
    string? BossName,
    int BossNpcId)
{
    public static readonly BossGuideView Empty = new(null, Array.Empty<BossGuideUpcoming>(), null, 0);
}

/// <summary>Definição completa de um chefe no catálogo de guias.</summary>
public sealed record BossGuideDefinition(
    int NpcId,
    string Name,
    int EnrageSeconds,
    IReadOnlyList<BossGuideMechanic> Mechanics);

/// <summary>Um pet do catálogo de AION 2.</summary>
public sealed record PetInfo(int Id, string Name, string Family, int Unlock);

/// <summary>Monstro que dropa almas de um pet.</summary>
public sealed record PetSource(int MonsterId, string MonsterName, int MonsterLevel);

/// <summary>Estado atual de um pet na coleção do jogador.</summary>
public sealed record PetStatus(PetInfo Pet, int Level, int Souls, int SoulsForNext, IReadOnlyList<PetSource> Sources)
{
    public bool Owned => Level > 0 || Souls > 0;
    public double Progress => SoulsForNext <= 0 ? 1 : Math.Clamp((double)Souls / SoulsForNext, 0, 1);
}

/// <summary>Ponto de spawn projetado em coordenadas normalizadas [0..1] sobre a imagem do mapa.</summary>
public readonly record struct PetSpawnPoint(double U, double V, int WorldX, int WorldY, int WorldZ);

/// <summary>Conjunto de pontos de spawn de um monstro em um mapa específico.</summary>
public sealed record PetMapSpawnGroup(
    int MonsterId,
    string MonsterName,
    int MonsterLevel,
    IReadOnlyList<int> PetIds,
    IReadOnlyList<PetSpawnPoint> Points);

/// <summary>Ponto de teleporte (Kibelisk) em um mapa.</summary>
public sealed record MapKibelisk(string Name, string Race, double U, double V, int WorldX, int WorldY);

/// <summary>Mapa do Atlas de Pets com imagem, spawns de monstros e Kibelisks.</summary>
public sealed record PetMapDefinition(
    int MapId,
    string Key,
    string Name,
    int CanvasPx,
    string? ImagePath,
    IReadOnlyList<PetMapSpawnGroup> Spawns,
    IReadOnlyList<MapKibelisk> Kibelisks);

/// <summary>Metadados de um NPC/Mob carregados do catálogo.</summary>
public sealed record MobDefinition(int NpcId, string Name, MobRole Role, int Level, int? EnrageSeconds = null);
