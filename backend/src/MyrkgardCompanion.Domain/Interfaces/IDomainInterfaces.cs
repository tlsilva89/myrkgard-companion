using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Domain.Interfaces;

public interface IPacketCaptureService : IDisposable
{
    bool IsRunning { get; }
    IReadOnlyList<string> ActiveDeviceNames { get; }
    event EventHandler<CapturedPayload>? PayloadCaptured;
    void Start();
    void Stop();
    (long Received, long Dropped) GetCaptureStatistics();
}

public interface IPacketParser
{
    event EventHandler<DamageEvent>? DamageEventParsed;
    event EventHandler<NicknameDiscoveredEvent>? NicknameDiscovered;
    event EventHandler<LocalPlayerDiscoveredEvent>? LocalPlayerDiscovered;
    event EventHandler<MapEnteredEvent>? MapEntered;
    event EventHandler<EntityPositionEvent>? EntityPositionUpdated;
    event EventHandler<PartyRosterEvent>? PartyRosterReceived;
    event EventHandler<PartyMemberStatusEvent>? PartyMemberStatusUpdated;
    event EventHandler<PartyMemberRemovedEvent>? PartyMemberRemoved;
    event EventHandler<PartyLeaderChangedEvent>? PartyLeaderChanged;
    event EventHandler<PartyLeftEvent>? PartyLeft;
    event EventHandler<DungeonRoomUpdatedEvent>? DungeonRoomUpdated;
    event EventHandler<DungeonRoomMemberJoinedEvent>? DungeonRoomMemberJoined;
    event EventHandler<DungeonRoomReadyEvent>? DungeonRoomReadyChanged;
    event EventHandler<DungeonRoomLeftEvent>? DungeonRoomLeft;
    event EventHandler<MobNameDiscoveredEvent>? MobNameDiscovered;
    event EventHandler<NpcTemplateDiscoveredEvent>? NpcTemplateDiscovered;
    event EventHandler<SummonDetectedEvent>? SummonDetected;
    event EventHandler<SummonAppearedEvent>? SummonAppeared;
    event EventHandler<NpcAppearedEvent>? NpcAppeared;
    event EventHandler<EntityRemovedEvent>? EntityRemoved;
    event EventHandler<HpUpdateEvent>? HpUpdateEventParsed;
    event EventHandler<BossSkillCastEvent>? BossSkillCastEventParsed;
    event EventHandler<BossEnrageEvent>? BossEnrageDetected;
    event EventHandler<ServerClockEvent>? ServerClockDiscovered;
    event EventHandler<PetCollectionEvent>? PetCollectionReceived;
    event EventHandler<PetSoulsGainedEvent>? PetSoulsGained;
    event EventHandler<PetLeveledUpEvent>? PetLeveledUp;

    void ProcessPayload(CapturedPayload payload);
    void ResetEntityLife(int entityId);
}

public interface ICombatDataStore
{
    void AppendDamageEvent(DamageEvent e);
    void AppendHealEvent(DamageEvent e);
    IReadOnlyList<DamageEvent> GetDamageEvents();
    IReadOnlyList<DamageEvent> GetHealEvents();
    void FlushDamageData();

    void SetNickname(int playerId, string nickname, bool isConfirmedPlayer);
    string? GetNickname(int playerId);
    bool IsConfirmedPlayer(int playerId);

    void SetLocalPlayer(int entityId, string? nickname = null);
    int? GetLocalPlayerEntityId();
    string? GetLocalPlayerName();

    void SetJobClass(int playerId, JobClass job);
    JobClass GetJobClass(int playerId);

    void SetPlayerPower(int playerId, int gearScore, long combatPower, string? nickname = null);
    (int GearScore, long CombatPower) GetPlayerPower(int playerId, string? nickname = null);

    void SetMobName(int entityId, string name);
    string? GetMobName(int entityId);
    void RemoveMobName(int entityId);

    void SetEntityNpcId(int entityId, int npcId);
    int? GetEntityNpcId(int entityId);

    void RegisterSummon(int summonId, int summonerId);
    int ResolveOwner(int entityId);

    void SetServerClock(GameRegion region, TimeSpan offset, long timestampMs);
    ServerClockInfo? GetServerClock();
}

public interface IDpsCalculator
{
    bool IsBossOnlyMode { get; }
    void SetBossOnlyMode(bool bossOnly);

    /// <summary>Contar só as lutas das quais o jogador participa (ignora combates alheios por perto).</summary>
    void SetMyFightsOnly(bool only);

    /// <summary>Só listar quem o jogo confirmou ser jogador (evita linhas "#1234" de entidades quaisquer).</summary>
    void SetConfirmedPlayersOnly(bool only);
    void Reset();
    int? GetCurrentTargetId();
    IReadOnlyList<int> GetKnownTargetIds();
    long GetTargetFirstDamageTime(int targetId);
    DpsSnapshot CalculateDps();
    DpsSnapshot CalculateDpsForTarget(int targetId);
    DpsSnapshot CalculateHealing(HealingFightWindow window);
}

public interface ISkillRepository
{
    Task ReloadAsync(CancellationToken ct = default);
    string GetSkillName(int skillCode);
    int GetSkillCount();
    bool IsDirectHealSkill(int skillCode);
    IReadOnlyDictionary<int, int[]> GetAttackSkillsByClassPrefix();
}

public interface IMobRepository
{
    Task ReloadAsync(CancellationToken ct = default);
    string? GetMobName(int npcId);
    MobDefinition? GetMob(int npcId);
    bool IsBoss(int npcId);
}

public interface ISkillIconService
{
    string? GetIconPath(int skillCode);
}

public interface ILocalizationService
{
    Language CurrentLanguage { get; }
    event EventHandler<Language>? LanguageChanged;
    void SetLanguage(Language language);
}

public interface IEventSchedulerService
{
    void SetLiveServerClock(GameRegion region, TimeSpan offset);
    void SetRememberedServerClock(GameRegion region, TimeSpan offset);
    ServerClockInfo? GetServerClock(GameRegion region);
    IReadOnlyList<EventOccurrence> GetUpcomingEventOccurrences(GameRegion region, int days = 7);
    IReadOnlyList<RiftOccurrence> GetUpcomingRifts(GameRegion region, int days = 2);
    RiftOccurrence? GetNextRift(GameRegion region);
}
