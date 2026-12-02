using MyrkgardCompanion.Domain.Enums;

namespace MyrkgardCompanion.Domain.Events;

public sealed record NicknameDiscoveredEvent(int PlayerId, string Nickname, bool IsConfirmedPlayer);
public sealed record LocalPlayerDiscoveredEvent(int EntityId, string? Nickname = null);
public sealed record MobNameDiscoveredEvent(int TargetId, string Name);
public sealed record NpcTemplateDiscoveredEvent(int EntityId, int TemplateCode);
public sealed record SummonDetectedEvent(int SummonId, int SummonerId);
public sealed record NpcAppearedEvent(int EntityId, int NpcId, long TimestampMs, bool FromDispatch = false);
public sealed record SummonAppearedEvent(int EntityId, int OwnerId, int NpcId, long TimestampMs);
public sealed record EntityRemovedEvent(int EntityId, int Reason, long TimestampMs);
public sealed record HpUpdateEvent(int EntityId, long CurrentHp, long MaxHp, long TimestampMs);
public sealed record BossSkillCastEvent(int BossEntityId, int SkillCode, long TimestampMs);
public sealed record BossEnrageEvent(int BossEntityId, long TimestampMs);
public sealed record ServerClockEvent(GameRegion Region, TimeSpan Offset, long TimestampMs);
public sealed record PetCollectionEvent(IReadOnlyDictionary<int, int> Levels, IReadOnlyDictionary<int, int> Souls);
public sealed record PetSoulGain(int PetId, int Souls);
public sealed record PetSoulsGainedEvent(IReadOnlyList<PetSoulGain> Gains);
public sealed record PetLeveledUpEvent(int PetId, int NewLevel);
