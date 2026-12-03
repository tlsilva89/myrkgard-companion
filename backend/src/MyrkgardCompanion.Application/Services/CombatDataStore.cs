using System.Collections.Concurrent;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Application.Services;

/// <summary>Armazenamento em memória thread-safe do estado do encontro e entidades conhecidas.</summary>
public sealed class CombatDataStore : ICombatDataStore
{
    private readonly object _eventsLock = new();
    private readonly List<DamageEvent> _damageEvents = new(4096);
    private readonly List<DamageEvent> _healEvents = new(1024);

    private readonly ConcurrentDictionary<int, (string Name, bool Confirmed)> _nicknames = new();
    private readonly ConcurrentDictionary<int, JobClass> _jobs = new();
    private readonly ConcurrentDictionary<int, string> _mobNames = new();
    private readonly ConcurrentDictionary<int, int> _entityNpcIds = new();
    private readonly ConcurrentDictionary<int, int> _summons = new();

    private int? _localPlayerEntityId;
    private string? _localPlayerName;
    private ServerClockInfo? _serverClock;

    public void AppendDamageEvent(DamageEvent e)
    {
        lock (_eventsLock) _damageEvents.Add(e);
    }

    public void AppendHealEvent(DamageEvent e)
    {
        lock (_eventsLock) _healEvents.Add(e);
    }

    public IReadOnlyList<DamageEvent> GetDamageEvents()
    {
        lock (_eventsLock) return _damageEvents.ToArray();
    }

    public IReadOnlyList<DamageEvent> GetHealEvents()
    {
        lock (_eventsLock) return _healEvents.ToArray();
    }

    public void FlushDamageData()
    {
        lock (_eventsLock)
        {
            _damageEvents.Clear();
            _healEvents.Clear();
        }
    }

    public void SetNickname(int playerId, string nickname, bool isConfirmedPlayer)
    {
        if (string.IsNullOrWhiteSpace(nickname)) return;
        _nicknames.AddOrUpdate(playerId,
            _ => (nickname, isConfirmedPlayer),
            (_, existing) => existing.Confirmed && !isConfirmedPlayer
                ? existing
                : (nickname, existing.Confirmed || isConfirmedPlayer));

        if (_localPlayerEntityId == playerId)
            _localPlayerName = nickname;
    }

    public string? GetNickname(int playerId) =>
        _nicknames.TryGetValue(playerId, out var entry) ? entry.Name : null;

    public bool IsConfirmedPlayer(int playerId) =>
        _nicknames.TryGetValue(playerId, out var entry) && entry.Confirmed;

    public void SetLocalPlayer(int entityId, string? nickname = null)
    {
        _localPlayerEntityId = entityId;
        if (!string.IsNullOrWhiteSpace(nickname))
        {
            _localPlayerName = nickname;
            SetNickname(entityId, nickname, isConfirmedPlayer: true);
        }
        else if (_nicknames.TryGetValue(entityId, out var existing))
        {
            _localPlayerName = existing.Name;
        }
    }

    public int? GetLocalPlayerEntityId() => _localPlayerEntityId;

    /// <summary>
    /// Esquece quem é o jogador. Usado na troca de mapa: o id de entidade muda, e o
    /// <c>MyCharAppear_NT</c> que vem logo em seguida traz o novo. Se esse pacote se perder, é melhor o
    /// medidor não filtrar nada do que filtrar por um id velho e ficar vazio durante a luta.
    /// </summary>
    public void ForgetLocalPlayer()
    {
        _localPlayerEntityId = null;
        _localPlayerName = null;
    }

    public string? GetLocalPlayerName() =>
        _localPlayerName ?? (_localPlayerEntityId is { } id ? GetNickname(id) : null);

    public void SetJobClass(int playerId, JobClass job)
    {
        if (job != JobClass.Unknown) _jobs[playerId] = job;
    }

    public JobClass GetJobClass(int playerId) =>
        _jobs.TryGetValue(playerId, out var job) ? job : JobClass.Unknown;

    public void SetMobName(int entityId, string name)
    {
        if (!string.IsNullOrWhiteSpace(name)) _mobNames[entityId] = name;
    }

    public string? GetMobName(int entityId) =>
        _mobNames.TryGetValue(entityId, out var name) ? name : null;

    public void RemoveMobName(int entityId)
    {
        _mobNames.TryRemove(entityId, out _);
        _entityNpcIds.TryRemove(entityId, out _);
    }

    public void SetEntityNpcId(int entityId, int npcId) => _entityNpcIds[entityId] = npcId;

    public int? GetEntityNpcId(int entityId) =>
        _entityNpcIds.TryGetValue(entityId, out var id) ? id : null;

    public void RegisterSummon(int summonId, int summonerId)
    {
        if (summonId != summonerId) _summons[summonId] = summonerId;
    }

    public int ResolveOwner(int entityId)
    {
        var current = entityId;
        for (var depth = 0; depth < 4 && _summons.TryGetValue(current, out var owner); depth++)
            current = owner;
        return current;
    }

    public void SetServerClock(GameRegion region, TimeSpan offset, long timestampMs) =>
        _serverClock = new ServerClockInfo(region, offset, IsLive: true);

    public ServerClockInfo? GetServerClock() => _serverClock;
}
