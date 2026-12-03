using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Application.Services;

/// <summary>Snapshot imutável de um membro em sala (Party Finder) ou grupo/aliança ativa.</summary>
public sealed record RoomMemberSnapshot(
    long CharacterId,
    int EntityId,
    string Nickname,
    JobClass Job,
    int Level,
    int GearScore,
    long CombatPower,
    bool IsLeader,
    bool IsReady,
    bool IsLocalPlayer,
    string? Legion = null,
    int GroupIndex = 0);

/// <summary>Snapshot imutável da sala do Party Finder ou do grupo/aliança atual, com médias de GS e CP.</summary>
public sealed record RosterSnapshot(
    bool IsRoom,
    int RoomId,
    string Title,
    int DungeonId,
    byte DungeonLevel,
    IReadOnlyList<RoomMemberSnapshot> Members,
    int AverageGearScore,
    long AverageCombatPower)
{
    public static readonly RosterSnapshot Empty =
        new(false, 0, string.Empty, 0, 0, Array.Empty<RoomMemberSnapshot>(), 0, 0);

    public bool HasMembers => Members.Count > 0;
}

/// <summary>
/// Rastreia em tempo real:
///  1. A sala do Party Finder (<c>DungeonRoomInfo_NT</c>, <c>AddMember</c>, <c>Ready</c>, <c>Leave/Kickout</c>)
///     para exibir GS/CP de cada participante assim que o jogador entra na sala;
///  2. A composição ativa do grupo/aliança (<c>PartyInfo_NT</c>, <c>ForceInfo_NT</c>, atualizações de status),
///     sincronizando nomes, classes, GS e CP no <see cref="ICombatDataStore"/> para enriquecer também o DPS meter.
/// </summary>
public sealed class PartyService
{
    private readonly object _gate = new();
    private readonly ICombatDataStore _store;
    private readonly Dictionary<long, PartyMemberEvent> _partyMembers = new();
    private long _partyLeaderId;

    private ActiveRoomState? _room;
    private int? _dismissedRoomId;

    public PartyService(IPacketParser parser, ICombatDataStore store)
    {
        _store = store;

        parser.PartyRosterReceived += (_, e) => OnPartyRoster(e);
        parser.PartyMemberStatusUpdated += (_, e) => OnPartyMemberStatus(e);
        parser.PartyMemberRemoved += (_, e) => OnPartyMemberRemoved(e);
        parser.PartyLeaderChanged += (_, e) => OnPartyLeaderChanged(e);
        parser.PartyLeft += (_, _) => OnPartyLeft();

        parser.DungeonRoomUpdated += (_, e) => OnDungeonRoomUpdated(e);
        parser.DungeonRoomMemberJoined += (_, e) => OnDungeonRoomMemberJoined(e);
        parser.DungeonRoomReadyChanged += (_, e) => OnDungeonRoomReady(e);
        parser.DungeonRoomLeft += (_, _) => OnDungeonRoomLeft();

        parser.MapEntered += (_, _) => OnMapEntered();
    }

    public event EventHandler? Changed;

    /// <summary>Membros conhecidos do grupo/aliança ativa, do maior poder de combate para o menor.</summary>
    public IReadOnlyList<PartyMemberEvent> Members
    {
        get { lock (_gate) return _partyMembers.Values.OrderByDescending(m => m.CombatPower).ToList(); }
    }

    /// <summary>Retorna o snapshot da sala do Party Finder se o jogador estiver em uma sala aberta.</summary>
    public RosterSnapshot? GetActiveRoomSnapshot()
    {
        lock (_gate)
        {
            if (_room is null || _room.Members.Count == 0) return null;
            if (_room.Members.Count <= _partyMembers.Count) return null;
            return BuildRoomSnapshotLocked(_room);
        }
    }

    /// <summary>
    /// Retorna a sala ativa do Party Finder (prioritária enquanto o jogador está na sala) ou, caso não esteja
    /// em sala, o grupo/aliança ativa. Retorna <see cref="RosterSnapshot.Empty"/> se estiver solo.
    /// </summary>
    public RosterSnapshot GetActiveRosterSnapshot()
    {
        lock (_gate)
        {
            if (_room is not null && _room.Members.Count > 0 && _room.Members.Count > _partyMembers.Count)
                return BuildRoomSnapshotLocked(_room);

            if (_partyMembers.Count > 0)
                return BuildPartySnapshotLocked();

            return RosterSnapshot.Empty;
        }
    }

    /// <summary>Popula sala/grupo fictício para o modo demonstração (--demo).</summary>
    public void SeedDemoParty(IReadOnlyList<PartyMemberEvent> members, long leaderCharacterId)
    {
        lock (_gate)
        {
            _partyMembers.Clear();
            _partyLeaderId = leaderCharacterId;
            foreach (var m in members)
            {
                _partyMembers[MemberKey(m)] = m;
                SyncMemberToStore(m);
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnPartyRoster(PartyRosterEvent e)
    {
        lock (_gate)
        {
            if (e.Complete)
            {
                _partyMembers.Clear();
                _partyLeaderId = e.LeaderCharacterId;
            }
            else if (e.LeaderCharacterId != 0)
            {
                _partyLeaderId = e.LeaderCharacterId;
            }

            foreach (var m in e.Members)
            {
                _partyMembers[MemberKey(m)] = m;
                SyncMemberToStore(m);
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnPartyMemberStatus(PartyMemberStatusEvent e)
    {
        var updated = false;
        lock (_gate)
        {
            if (_partyMembers.TryGetValue(e.CharacterId, out var existing))
            {
                var next = existing with
                {
                    ClassId = e.ClassId > 0 ? e.ClassId : existing.ClassId,
                    Level = e.Level > 0 ? e.Level : existing.Level,
                    GearScore = e.GearScore > 0 ? e.GearScore : existing.GearScore,
                    CombatPower = e.CombatPower > 0 ? e.CombatPower : existing.CombatPower,
                    Legion = e.Legion ?? existing.Legion,
                };
                _partyMembers[e.CharacterId] = next;
                SyncMemberToStore(next);
                updated = true;
            }
        }
        if (updated) Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnPartyMemberRemoved(PartyMemberRemovedEvent e)
    {
        bool removed;
        lock (_gate) removed = _partyMembers.Remove(e.CharacterId);
        if (removed) Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnPartyLeaderChanged(PartyLeaderChangedEvent e)
    {
        lock (_gate) _partyLeaderId = e.LeaderCharacterId;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnPartyLeft()
    {
        bool changed;
        lock (_gate)
        {
            changed = _partyMembers.Count > 0 || _partyLeaderId != 0;
            _partyMembers.Clear();
            _partyLeaderId = 0;
        }
        if (changed) Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnDungeonRoomUpdated(DungeonRoomUpdatedEvent e)
    {
        var changed = false;
        lock (_gate)
        {
            if (e.RoomId != 0 && _dismissedRoomId == e.RoomId) return;

            var localName = _store.GetLocalPlayerName();
            var localInRoom = string.IsNullOrWhiteSpace(localName)
                || e.Members.Any(m => string.Equals(m.Nickname, localName, StringComparison.OrdinalIgnoreCase));

            if (!localInRoom)
            {
                if (_room is not null && _room.RoomId == e.RoomId)
                {
                    _room = null;
                    changed = true;
                }
            }
            else
            {
                _room = new ActiveRoomState(e.RoomId, e.Title, e.DungeonId, e.DungeonLevel, e.LeaderCharacterId,
                    new List<DungeonRoomMemberEvent>(e.Members));
                foreach (var m in e.Members)
                    _store.SetPlayerPower(0, m.GearScore, m.CombatPower, m.Nickname);
                changed = true;
            }
        }
        if (changed) Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnDungeonRoomMemberJoined(DungeonRoomMemberJoinedEvent e)
    {
        var changed = false;
        lock (_gate)
        {
            _store.SetPlayerPower(0, e.Member.GearScore, e.Member.CombatPower, e.Member.Nickname);
            if (_room is not null)
            {
                _room.Members.RemoveAll(m => m.CharacterId == e.Member.CharacterId);
                _room.Members.Add(e.Member);
                changed = true;
            }
        }
        if (changed) Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnDungeonRoomReady(DungeonRoomReadyEvent e)
    {
        var changed = false;
        lock (_gate)
        {
            if (_room is null) return;
            var localName = _store.GetLocalPlayerName();
            for (var i = 0; i < _room.Members.Count; i++)
            {
                var m = _room.Members[i];
                var match = e.CharacterId is { } targetId
                    ? m.CharacterId == targetId
                    : !string.IsNullOrWhiteSpace(localName) && string.Equals(m.Nickname, localName, StringComparison.OrdinalIgnoreCase);
                if (match && m.IsReady != e.IsReady)
                {
                    _room.Members[i] = m with { IsReady = e.IsReady };
                    changed = true;
                }
            }
        }
        if (changed) Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnDungeonRoomLeft()
    {
        bool changed;
        lock (_gate)
        {
            changed = _room is not null;
            _room = null;
        }
        if (changed) Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnMapEntered()
    {
        // Quando o grupo já está formado e o jogador entra no mapa da dungeon, a tela de sala fecha sozinha.
        var changed = false;
        lock (_gate)
        {
            if (_room is not null && _room.Members.Count <= _partyMembers.Count)
            {
                _dismissedRoomId = _room.RoomId;
                _room = null;
                changed = true;
            }
        }
        if (changed) Changed?.Invoke(this, EventArgs.Empty);
    }

    private void SyncMemberToStore(PartyMemberEvent m)
    {
        if (m.EntityId > 0)
        {
            _store.SetNickname(m.EntityId, m.Nickname, isConfirmedPlayer: true);
            var job = JobClassExtensions.FromPcId(m.ClassId);
            if (job != JobClass.Unknown) _store.SetJobClass(m.EntityId, job);
        }
        _store.SetPlayerPower(m.EntityId, m.GearScore, m.CombatPower, m.Nickname);
    }

    private RosterSnapshot BuildRoomSnapshotLocked(ActiveRoomState room)
    {
        var localId = _store.GetLocalPlayerEntityId();
        var localName = _store.GetLocalPlayerName();
        var (selfGs, selfCp) = localId is { } id
            ? _store.GetPlayerPower(id, localName)
            : _store.GetPlayerPower(0, localName);

        var list = room.Members
            .Select(m =>
            {
                var isLocal = !string.IsNullOrWhiteSpace(localName)
                    && string.Equals(m.Nickname, localName, StringComparison.OrdinalIgnoreCase);
                var gs = m.GearScore > 0 ? m.GearScore : (isLocal ? selfGs : 0);
                var cp = m.CombatPower > 0 ? m.CombatPower : (isLocal ? selfCp : 0);
                return new RoomMemberSnapshot(
                    CharacterId: m.CharacterId,
                    EntityId: 0,
                    Nickname: m.Nickname,
                    Job: JobClassExtensions.FromPcId(m.ClassId),
                    Level: m.Level,
                    GearScore: gs,
                    CombatPower: cp,
                    IsLeader: m.CharacterId == room.LeaderCharacterId,
                    IsReady: m.IsReady,
                    IsLocalPlayer: isLocal);
            })
            .OrderByDescending(m => m.IsLeader)
            .ThenByDescending(m => m.CombatPower)
            .ThenByDescending(m => m.GearScore)
            .ToList();

        var (avgGs, avgCp) = ComputeAverages(list);
        var title = string.IsNullOrWhiteSpace(room.Title) ? "Sala de Dungeon" : room.Title;
        return new RosterSnapshot(
            IsRoom: true,
            RoomId: room.RoomId,
            Title: title,
            DungeonId: room.DungeonId,
            DungeonLevel: room.DungeonLevel,
            Members: list,
            AverageGearScore: avgGs,
            AverageCombatPower: avgCp);
    }

    private RosterSnapshot BuildPartySnapshotLocked()
    {
        var localId = _store.GetLocalPlayerEntityId();
        var localName = _store.GetLocalPlayerName();

        var list = _partyMembers.Values
            .Select(m =>
            {
                var isLocal = (localId is { } lid && m.EntityId == lid)
                    || (!string.IsNullOrWhiteSpace(localName) && string.Equals(m.Nickname, localName, StringComparison.OrdinalIgnoreCase));
                return new RoomMemberSnapshot(
                    CharacterId: m.CharacterId,
                    EntityId: m.EntityId,
                    Nickname: m.Nickname,
                    Job: JobClassExtensions.FromPcId(m.ClassId),
                    Level: m.Level,
                    GearScore: m.GearScore,
                    CombatPower: m.CombatPower,
                    IsLeader: _partyLeaderId != 0 && m.CharacterId == _partyLeaderId,
                    IsReady: false,
                    IsLocalPlayer: isLocal,
                    Legion: m.Legion,
                    GroupIndex: m.GroupIndex);
            })
            .OrderBy(m => m.GroupIndex)
            .ThenByDescending(m => m.IsLeader)
            .ThenByDescending(m => m.CombatPower)
            .ToList();

        var (avgGs, avgCp) = ComputeAverages(list);
        var title = list.Count > 4 ? $"Aliança ({list.Count})" : $"Grupo ({list.Count})";
        return new RosterSnapshot(
            IsRoom: false,
            RoomId: 0,
            Title: title,
            DungeonId: 0,
            DungeonLevel: 0,
            Members: list,
            AverageGearScore: avgGs,
            AverageCombatPower: avgCp);
    }

    private static (int AvgGs, long AvgCp) ComputeAverages(List<RoomMemberSnapshot> members)
    {
        var gsValues = members.Where(m => m.GearScore > 0).Select(m => m.GearScore).ToList();
        var cpValues = members.Where(m => m.CombatPower > 0).Select(m => m.CombatPower).ToList();
        var avgGs = gsValues.Count > 0 ? (int)Math.Round(gsValues.Average()) : 0;
        var avgCp = cpValues.Count > 0 ? (long)Math.Round(cpValues.Average()) : 0L;
        return (avgGs, avgCp);
    }

    private static long MemberKey(PartyMemberEvent m) =>
        m.CharacterId != 0 ? m.CharacterId : -(long)m.EntityId;

    private sealed class ActiveRoomState(
        int roomId,
        string title,
        int dungeonId,
        byte dungeonLevel,
        long leaderCharacterId,
        List<DungeonRoomMemberEvent> members)
    {
        public int RoomId { get; } = roomId;
        public string Title { get; } = title;
        public int DungeonId { get; } = dungeonId;
        public byte DungeonLevel { get; } = dungeonLevel;
        public long LeaderCharacterId { get; } = leaderCharacterId;
        public List<DungeonRoomMemberEvent> Members { get; } = members;
    }
}
