using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Application.Services;

/// <summary>
/// Gerencia o ciclo de vida das lutas: detecta fim de combate por ociosidade ou reset manual,
/// persiste o histórico no repositório SQLite e identifica novos Recordes Pessoais (PB) por chefe.
/// </summary>
public sealed class CombatSessionManager
{
    public const long DefaultIdleEndMs = 12_000;
    public const long MinFightDurationMs = 2_000;

    private readonly IDpsCalculator _calculator;
    private readonly ICombatDataStore _store;
    private readonly IMobRepository _mobs;
    private readonly IFightHistoryRepository _history;
    private readonly ILogger<CombatSessionManager> _logger;

    private long _lastEventMs;
    private long _lastMyEventMs;
    private long _pbBannerUntilMs;
    private PersonalBestRecord? _latestPb;

    public CombatSessionManager(
        CombatIngestionService ingestion,
        IDpsCalculator calculator,
        ICombatDataStore store,
        IMobRepository mobs,
        IFightHistoryRepository history,
        ILogger<CombatSessionManager> logger)
    {
        _calculator = calculator;
        _store = store;
        _mobs = mobs;
        _history = history;
        _logger = logger;

        ingestion.EventIngested += (_, e) =>
        {
            if (e.IsHeal || e.Damage <= 0) return;
            var ts = e.Timestamp > 0 ? e.Timestamp : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            Interlocked.Exchange(ref _lastEventMs, ts);
            var localId = _store.GetLocalPlayerEntityId();
            if (localId is null || _store.ResolveOwner(e.ActorId) == localId.Value)
                Interlocked.Exchange(ref _lastMyEventMs, ts);
        };
    }

    public event EventHandler<FightRecord>? FightSaved;
    public event EventHandler<PersonalBestRecord>? PersonalBestAchieved;

    public bool IsInCombat(long nowMs, long idleThresholdMs = DefaultIdleEndMs)
    {
        var last = Interlocked.Read(ref _lastEventMs);
        return last > 0 && (nowMs - last) < idleThresholdMs;
    }

    /// <summary>Retorna o recorde pessoal recém-batido durante a janela de aviso no overlay (10s).</summary>
    public PersonalBestRecord? ActivePersonalBestBanner(long nowMs) =>
        nowMs <= Interlocked.Read(ref _pbBannerUntilMs) ? _latestPb : null;

    /// <summary>
    /// Verifica se uma luta terminou por ociosidade e, em caso afirmativo, grava automaticamente no histórico.
    /// Retorna o registro salvo ou null.
    /// </summary>
    public FightRecord? TryAutoCommitOnIdle(long nowMs, bool isDemo, long idleThresholdMs = DefaultIdleEndMs)
    {
        var lastMy = Interlocked.Read(ref _lastMyEventMs);
        var lastAny = Interlocked.Read(ref _lastEventMs);

        var myIdle = lastMy > 0 && (nowMs - lastMy) >= idleThresholdMs;
        var anyIdle = lastMy == 0 && lastAny > 0 && (nowMs - lastAny) >= idleThresholdMs;
        if (!myIdle && !anyIdle) return null;

        var saved = myIdle ? CommitCurrentFight(isDemo) : null;
        // Sempre limpa o buffer ao encerrar o período de ociosidade — mesmo quando não havia luta
        // do jogador (ex.: apenas estranhos batendo perto na cidade), para que eventos antigos não
        // se acumulem em memória nem contaminem lutas futuras no mesmo boneco/alvo.
        Interlocked.Exchange(ref _lastMyEventMs, 0);
        Interlocked.Exchange(ref _lastEventMs, 0);
        _store.FlushDamageData();
        _calculator.Reset();
        return saved;
    }

    /// <summary>Persiste a luta atualmente no medidor e verifica se houve novo Personal Best.</summary>
    public FightRecord? CommitCurrentFight(bool isDemo)
    {
        var snap = _calculator.CalculateDps();
        if (snap.PlayerStats.Count == 0 || snap.BattleTimeMs < MinFightDurationMs)
            return null;

        var participants = snap.PlayerStats.Values
            .Where(p => p.TotalDamage > 0)
            .OrderByDescending(p => p.TotalDamage)
            .Select(p => new FightParticipantRecord(
                p.PlayerId,
                string.IsNullOrWhiteSpace(p.Nickname) ? $"#{p.PlayerId}" : p.Nickname,
                p.Job,
                p.TotalDamage,
                p.Dps,
                p.DamageContribution,
                p.HealAmount,
                p.TotalHits,
                p.CritHits,
                p.BackHits,
                p.SkillBreakdown.Values
                    .Where(s => s.DamageAmount + s.DotDamageAmount > 0)
                    .OrderByDescending(s => s.DamageAmount + s.DotDamageAmount)
                    .Take(10)
                    .Select(s => new FightSkillRecord(
                        s.SkillCode,
                        s.SkillName,
                        s.DamageAmount + s.DotDamageAmount,
                        s.Times + s.DotTimes,
                        s.CritTimes,
                        s.DotDamageAmount))
                    .ToList()))
            .ToList();

        if (participants.Count == 0) return null;

        var totalDamage = participants.Sum(p => p.TotalDamage);
        var seconds = Math.Max(1.0, snap.BattleTimeMs / 1000.0);
        var groupDps = totalDamage / seconds;

        var primaryTargetId = snap.TargetId ?? _calculator.GetCurrentTargetId();
        var npcId = primaryTargetId is { } tid ? _store.GetEntityNpcId(tid) : null;
        var isBoss = npcId is { } nid && _mobs.IsBoss(nid);
        var targetName = string.IsNullOrWhiteSpace(snap.TargetName) || snap.TargetName == "All Targets"
            ? "Todos os alvos"
            : snap.TargetName;

        var localId = _store.GetLocalPlayerEntityId();
        var local = (localId is { } lid ? participants.FirstOrDefault(p => p.PlayerId == lid) : null)
                    ?? participants[0];

        var fightId = Guid.NewGuid().ToString("N")[..12];
        var targetKey = BuildTargetKey(isDemo, npcId, targetName);
        var existingPb = _history.GetPersonalBest(targetKey);
        var isNewPb = local.Dps > 0 && (existingPb is null || local.Dps > existingPb.BestDps);

        var record = new FightRecord(
            fightId,
            DateTimeOffset.UtcNow.AddMilliseconds(-snap.BattleTimeMs),
            snap.BattleTimeMs,
            targetName,
            npcId,
            isBoss,
            isDemo,
            totalDamage,
            groupDps,
            local.Dps,
            local.TotalDamage,
            isNewPb,
            participants);

        _history.SaveFight(record);
        _logger.LogInformation("Luta salva: {Target} ({Ms} ms, grupo {Dps:N0} DPS, PB={Pb})",
            record.TargetName, record.DurationMs, record.GroupDps, isNewPb);

        if (isNewPb)
        {
            var pb = new PersonalBestRecord(
                targetKey,
                targetName,
                local.Job,
                local.Dps,
                local.TotalDamage,
                snap.BattleTimeMs,
                DateTimeOffset.UtcNow,
                fightId);
            _history.UpsertPersonalBest(pb);
            _latestPb = pb;
            Interlocked.Exchange(ref _pbBannerUntilMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 10_000);
            PersonalBestAchieved?.Invoke(this, pb);
        }

        FightSaved?.Invoke(this, record);
        return record;
    }

    public IReadOnlyList<FightRecord> GetHistory(int limit = 100, string? search = null) =>
        _history.GetRecentFights(limit, search);

    public IReadOnlyList<PersonalBestRecord> GetPersonalBests() =>
        _history.GetAllPersonalBests();

    public bool DeleteFight(string id) => _history.DeleteFight(id);

    private static string BuildTargetKey(bool isDemo, int? npcId, string targetName)
    {
        var prefix = isDemo ? "demo:" : "live:";
        return npcId is { } id
            ? $"{prefix}npc:{id}"
            : $"{prefix}name:{targetName.Trim().ToLowerInvariant()}";
    }
}
