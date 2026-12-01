using AionFlex.Application.BossGuides;
using AionFlex.Application.Data;
using AionFlex.Application.HpTracking;
using AionFlex.Application.Mechanics;
using AionFlex.Core.BossGuides;
using AionFlex.Core.Combat;
using AionFlex.Core.Interfaces;
using AionFlex.Core.Models;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.Hosting;

/// <summary>
/// Guia de chefe + timer de enrage. Porta das assinaturas e do loop de atualização do MainViewModel:
///   BossSkillCastEventParsed → BossGuideMonitor.OnSkillCast   (MainViewModel.cs:2863/2433)
///   DamageEventParsed        → BossGuideMonitor.OnDamage + BossEnrageTimer.OnDamageEvent
///   HpTracker.BossHpReset    → OnBackToFull (guia e enrage)   (:2868-2870)
///   EntityLifeRebaser.LifeRebased → OnLifeRebased              (:2880-2882)
///   BossEnrageDetected       → BossEnrageTimer.OnBossEnrage
/// O "chefe atual" é o alvo corrente do DpsCalculator; o BossGuideMonitor resolve o NpcId pelo repositório
/// e devolve <see cref="BossGuideView.Empty"/> quando não há guia (o guia só existe para chefes conhecidos).
///
/// O guia de chefe é livre (no original é só um toggle de Settings, sem Feature). O timer de enrage é Pro:
/// o <see cref="EnrageTimerPresenter"/> mostra "Enrage timer · Pro" bloqueado enquanto não há entitlement.
/// </summary>
public sealed class BossEncounterService
{
    private readonly IDpsCalculator _dps;
    private readonly BossGuideMonitor _guide;
    private readonly BossEnrageTimer _enrage;
    private readonly IFeatureGate _features;

    public BossEncounterService(IPacketParser parser, HpTracker hp, EntityLifeRebaser lifeRebaser,
        IDpsCalculator dps, IDataRepository repo, IMobRepository mobs, IFeatureGate features,
        ILogger<BossEncounterService> logger)
    {
        _dps = dps;
        _features = features;
        _guide = new BossGuideMonitor(BossGuideRepository.Load(null, logger), hp, repo);
        _enrage = new BossEnrageTimer(mobs, hp, repo);

        parser.BossSkillCastEventParsed += (_, e) => _guide.OnSkillCast(e);
        parser.DamageEventParsed += (_, e) => { _guide.OnDamage(e); _enrage.OnDamageEvent(e); };
        parser.BossEnrageDetected += (_, e) => _enrage.OnBossEnrage(e);
        hp.BossHpReset += (_, e) => { _guide.OnBackToFull(e); _enrage.OnBackToFull(e); };
        lifeRebaser.LifeRebased += (_, r) => { _guide.OnLifeRebased(r); _enrage.OnLifeRebased(r); };
    }

    /// <summary>Guia + enrage para o chefe que está sendo atacado agora. Chamar na thread de UI/polling.</summary>
    public BossEncounter Evaluate(long nowMs)
    {
        var bossEntity = _dps.GetCurrentTargetId();
        var view = _guide.Evaluate(bossEntity, nowMs);
        var enrageState = _enrage.Evaluate(bossEntity, nowMs);
        // O enrage é gated por MechanicsAlerts (MainViewModel.cs:2345): sem entitlement mostra "Enrage timer · Pro".
        var enrage = EnrageTimerPresenter.Present(enrageState, _features.IsEnabled(Feature.MechanicsAlerts));
        return new BossEncounter(view, enrage);
    }
}

/// <summary>Resultado de um tick do encontro de chefe.</summary>
public readonly record struct BossEncounter(BossGuideView Guide, EnrageTimerView Enrage);
