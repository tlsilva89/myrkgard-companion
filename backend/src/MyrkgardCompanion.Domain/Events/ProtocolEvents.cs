using MyrkgardCompanion.Domain.Enums;

namespace MyrkgardCompanion.Domain.Events;

public sealed record NicknameDiscoveredEvent(int PlayerId, string Nickname, bool IsConfirmedPlayer);
public sealed record LocalPlayerDiscoveredEvent(int EntityId, string? Nickname = null, int GearScore = 0, long CombatPower = 0);

/// <summary>Entrada em um mapa (PrepareEnterMap_NT): id do mapa e posição de chegada, em cm do mundo.</summary>
public sealed record MapEnteredEvent(int MapId, float X, float Y, float Z);

/// <summary>Um membro do grupo/aliança, com poder de combate (CP) e nível de equipamento (GS).</summary>
public sealed record PartyMemberEvent(
    int EntityId,
    string Nickname,
    int ClassId,
    int Level,
    int GearScore,
    long CombatPower,
    long CharacterId = 0,
    string? Legion = null,
    int ServerId = 0,
    int GroupIndex = 0);

/// <summary>Composição do grupo/aliança. <c>Complete</c> indica lista inteira (e não só alguém que entrou).</summary>
public sealed record PartyRosterEvent(IReadOnlyList<PartyMemberEvent> Members, bool Complete, long LeaderCharacterId = 0);

/// <summary>Atualização de status (GS, CP, nível, legião) de um membro do grupo/aliança.</summary>
public sealed record PartyMemberStatusEvent(long CharacterId, int ClassId, int Level, int GearScore, long CombatPower, string? Legion = null);

/// <summary>Remoção de um membro da aliança/grupo.</summary>
public sealed record PartyMemberRemovedEvent(long CharacterId);

/// <summary>Troca de líder do grupo.</summary>
public sealed record PartyLeaderChangedEvent(long LeaderCharacterId);

/// <summary>Saída, expulsão ou dissolução do grupo/aliança.</summary>
public sealed record PartyLeftEvent();

/// <summary>Um membro em uma sala do Party Finder (DungeonRoomInfo_NT / DungeonRoomAddMember_NT).</summary>
public sealed record DungeonRoomMemberEvent(
    long CharacterId,
    string Nickname,
    int ClassId,
    int Level,
    int GearScore,
    long CombatPower,
    bool IsReady,
    int ServerId = 0,
    byte PartyRole = 0);

/// <summary>Snapshot completo da sala ao entrar ou atualizar (DungeonRoomInfo_NT).</summary>
public sealed record DungeonRoomUpdatedEvent(
    int RoomId,
    string Title,
    int DungeonId,
    byte DungeonLevel,
    long LeaderCharacterId,
    IReadOnlyList<DungeonRoomMemberEvent> Members);

/// <summary>Novo jogador entrou na sala atual (DungeonRoomAddMember_NT).</summary>
public sealed record DungeonRoomMemberJoinedEvent(DungeonRoomMemberEvent Member);

/// <summary>Mudança de estado "Pronto" na sala (<c>CharacterId == null</c> significa o próprio jogador).</summary>
public sealed record DungeonRoomReadyEvent(long? CharacterId, bool IsReady);

/// <summary>Saída ou expulsão da sala atual (DungeonRoomLeave_RS / DungeonRoomKickout_NT).</summary>
public sealed record DungeonRoomLeftEvent();

/// <summary>Posição de uma entidade no mundo, em cm (eixos do UE5). Ver achados/05 §posição.</summary>
public sealed record EntityPositionEvent(int EntityId, float X, float Y, float Z);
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
