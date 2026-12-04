using System.Collections.Concurrent;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.DTOs;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Application.Services;

/// <summary>
/// Monitor próprio de encontros de chefe: guia de mecânicas atual/próximas + timer de enrage real.
/// </summary>
public sealed class BossEncounterService
{
    private readonly IDpsCalculator _dps;
    private readonly ICombatDataStore _store;
    private readonly IMobRepository _mobs;
    private readonly IBossGuideRepository _guides;

    private readonly ConcurrentDictionary<int, long> _fightStartMs = new();
    private readonly ConcurrentDictionary<int, (BossGuideMechanic Mechanic, long EndMs)> _activeMechanics = new();
    private readonly ConcurrentDictionary<(int EntityId, string MechanicId), long> _lastCastMs = new();
    private readonly ConcurrentDictionary<int, bool> _enraged = new();

    public BossEncounterService(
        IPacketParser parser,
        HpTrackerService hp,
        IDpsCalculator dps,
        ICombatDataStore store,
        IMobRepository mobs,
        IBossGuideRepository guides)
    {
        _dps = dps;
        _store = store;
        _mobs = mobs;
        _guides = guides;

        parser.DamageEventParsed += (_, e) =>
        {
            if (!e.IsHeal && e.Damage > 0)
                _fightStartMs.TryAdd(e.TargetId, e.Timestamp);
        };

        parser.BossSkillCastEventParsed += (_, e) =>
        {
            var npcId = _store.GetEntityNpcId(e.BossEntityId);
            if (npcId is null) return;
            var guide = _guides.GetGuide(npcId.Value);
            if (guide is null) return;

            var mech = guide.Mechanics.FirstOrDefault(m => m.SkillCodes.Contains(e.SkillCode));
            if (mech is null) return;

            _activeMechanics[e.BossEntityId] = (mech, e.TimestampMs + Math.Max(1500, mech.DurationMs));
            _lastCastMs[(e.BossEntityId, mech.Id)] = e.TimestampMs;
        };

        parser.BossEnrageDetected += (_, e) => _enraged[e.BossEntityId] = true;

        hp.BossHpReset += (_, entityId) => ResetBossState(entityId);
        parser.EntityRemoved += (_, e) => ResetBossState(e.EntityId);
    }

    public void ResetBossState(int entityId)
    {
        _fightStartMs.TryRemove(entityId, out _);
        _activeMechanics.TryRemove(entityId, out _);
        _enraged.TryRemove(entityId, out _);
    }

    public BossEncounter Evaluate(long nowMs)
    {
        var bossEntity = _dps.GetCurrentTargetId();
        if (bossEntity is null)
            return new BossEncounter(BossGuideView.Empty, EnrageTimerView.Hidden);

        var entityId = bossEntity.Value;
        var npcId = _store.GetEntityNpcId(entityId);
        if (npcId is null)
            return new BossEncounter(BossGuideView.Empty, EnrageTimerView.Hidden);

        var guide = _guides.GetGuide(npcId.Value);
        var mob = _mobs.GetMob(npcId.Value);

        var guideView = EvaluateGuide(entityId, npcId.Value, guide, nowMs);
        var enrageView = EvaluateEnrage(entityId, guide?.EnrageSeconds ?? mob?.EnrageSeconds, nowMs);
        return new BossEncounter(guideView, enrageView);
    }

    private BossGuideView EvaluateGuide(int entityId, int npcId, BossGuideDefinition? guide, long nowMs)
    {
        if (guide is null) return BossGuideView.Empty;

        BossGuideMechanic? now = null;
        if (_activeMechanics.TryGetValue(entityId, out var active) && nowMs <= active.EndMs)
            now = active.Mechanic;

        var upcoming = new List<BossGuideUpcoming>();
        var fightStart = _fightStartMs.GetValueOrDefault(entityId, nowMs);
        foreach (var mech in guide.Mechanics)
        {
            if (mech.CooldownMs is not { } cd || cd <= 0) continue;
            var reference = _lastCastMs.TryGetValue((entityId, mech.Id), out var last) ? last : fightStart;
            var eta = (reference + cd) - nowMs;
            if (eta > 0 && eta <= 60_000)
                upcoming.Add(new BossGuideUpcoming(mech, eta));
        }

        upcoming.Sort((a, b) => a.EtaMs.CompareTo(b.EtaMs));
        return new BossGuideView(now, upcoming, guide.Name, npcId);
    }

    private EnrageTimerView EvaluateEnrage(int entityId, int? enrageSeconds, long nowMs)
    {
        if (_enraged.GetValueOrDefault(entityId))
            return new EnrageTimerView(true, false, "ENRAGE ATIVO", EnrageTimerTone.Enraged);

        if (enrageSeconds is not { } totalSec || totalSec <= 0)
            return EnrageTimerView.Hidden;

        if (!_fightStartMs.TryGetValue(entityId, out var startMs))
            return EnrageTimerView.Hidden;

        var elapsedSec = Math.Max(0, (nowMs - startMs) / 1000.0);
        var remaining = totalSec - elapsedSec;

        if (remaining <= 0)
            return new EnrageTimerView(true, false, "ENRAGE", EnrageTimerTone.Enraged);

        var ts = TimeSpan.FromSeconds(Math.Ceiling(remaining));
        var label = $"Enrage {(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}";
        var tone = remaining <= 30 ? EnrageTimerTone.Critical
            : remaining <= 90 ? EnrageTimerTone.Warning
            : EnrageTimerTone.Neutral;

        return new EnrageTimerView(true, false, label, tone);
    }
}
