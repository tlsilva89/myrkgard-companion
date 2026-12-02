using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Application.Services;

/// <summary>
/// Rastreia dano recebido pelo jogador local (Death Recap: últimos 20 golpes recebidos + total de dano sofrido).
/// </summary>
public sealed class DeathRecapService
{
    private const int MaxEntries = 20;
    private readonly ICombatDataStore _store;
    private readonly ISkillRepository _skills;
    private readonly HpTrackerService _hp;
    private readonly object _lock = new();
    private readonly Queue<DamageTakenEntry> _recent = new(MaxEntries + 1);
    private long _totalDamageTaken;

    public DeathRecapService(
        CombatIngestionService ingestion,
        ICombatDataStore store,
        ISkillRepository skills,
        HpTrackerService hp)
    {
        _store = store;
        _skills = skills;
        _hp = hp;

        ingestion.EventIngested += (_, e) => OnEvent(e);
    }

    public long TotalDamageTaken => Interlocked.Read(ref _totalDamageTaken);

    public IReadOnlyList<DamageTakenEntry> GetRecentHits()
    {
        lock (_lock) return _recent.Reverse().ToArray();
    }

    public void Reset()
    {
        lock (_lock) _recent.Clear();
        Interlocked.Exchange(ref _totalDamageTaken, 0);
    }

    public void RecordIncoming(DamageEvent e) => OnEvent(e);

    private void OnEvent(DamageEvent e)
    {
        if (e.IsHeal || e.Damage <= 0) return;
        var localId = _store.GetLocalPlayerEntityId();
        if (localId is null || e.TargetId != localId.Value) return;

        Interlocked.Add(ref _totalDamageTaken, e.Damage);
        var attackerName = _store.GetMobName(e.ActorId)
                           ?? _store.GetNickname(e.ActorId)
                           ?? $"Entidade #{e.ActorId}";
        var entry = new DamageTakenEntry(
            e.Timestamp,
            e.ActorId,
            attackerName,
            e.SkillCode,
            _skills.GetSkillName(e.SkillCode),
            e.Damage,
            e.IsCrit,
            _hp.GetHpPercent(e.TargetId));

        lock (_lock)
        {
            if (_recent.Count >= MaxEntries) _recent.Dequeue();
            _recent.Enqueue(entry);
        }
    }
}
