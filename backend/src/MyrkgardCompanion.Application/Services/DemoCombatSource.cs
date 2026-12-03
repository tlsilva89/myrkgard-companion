using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Application.DTOs;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Application.Services;

/// <summary>
/// Gera um combate simulado (party de 4 contra um alvo) passando pelo mesmo pipeline real
/// (CombatIngestionService → CombatDataStore → DpsCalculatorService).
/// </summary>
public sealed class DemoCombatSource : IDisposable
{
    private static readonly (string Name, JobClass Job, int Prefix, double Power, int PcId, int Gs, long Cp)[] Party =
    [
        ("Ventania", JobClass.Sorcerer, 15, 1.30, 21, 2640, 4_520_000),
        ("Lâmina", JobClass.Gladiator, 11, 1.10, 1, 2580, 4_210_000),
        ("Sombra", JobClass.Assassin, 13, 1.20, 13, 2510, 3_980_000),
        ("Prece", JobClass.Cleric, 17, 0.45, 25, 2490, 3_760_000),
    ];

    private const int FirstActorId = 900001;
    private const int TargetId = 990001;
    private const int ClericHealingLight = 17100000;
    private const int GladiatorSelfHeal = 11260030;

    private readonly CombatIngestionService _ingestion;
    private readonly ICombatDataStore _store;
    private readonly ISkillRepository _skills;
    private readonly PartyService _party;
    private readonly ILogger<DemoCombatSource> _logger;
    private readonly Random _rng = new();
    private IReadOnlyDictionary<int, int[]> _skillsByPrefix = new Dictionary<int, int[]>();
    private Timer? _timer;
    private long _encounterStartMs;

    public DemoCombatSource(
        CombatIngestionService ingestion,
        ICombatDataStore store,
        ISkillRepository skills,
        PartyService party,
        ILogger<DemoCombatSource> logger)
    {
        _ingestion = ingestion;
        _store = store;
        _skills = skills;
        _party = party;
        _logger = logger;
    }

    public bool IsRunning => _timer is not null;

    public void Start()
    {
        if (_timer is not null) return;
        _skillsByPrefix = _skills.GetAttackSkillsByClassPrefix();
        var demoRoster = new List<PartyMemberEvent>(Party.Length);
        for (var i = 0; i < Party.Length; i++)
        {
            var id = FirstActorId + i;
            var p = Party[i];
            _store.SetNickname(id, p.Name, isConfirmedPlayer: true);
            _store.SetJobClass(id, p.Job);
            _store.SetPlayerPower(id, p.Gs, p.Cp, p.Name);
            demoRoster.Add(new PartyMemberEvent(id, p.Name, p.PcId, 45, p.Gs, p.Cp, CharacterId: 1000 + i, Legion: "Myrkgard"));
        }
        _store.SetLocalPlayer(FirstActorId, Party[0].Name);
        _party.SeedDemoParty(demoRoster, leaderCharacterId: 1000);
        _store.SetMobName(TargetId, "Boneco de Treino (demo)");
        _timer = new Timer(_ => Tick(), null, 0, 250);
        _logger.LogInformation("Modo demo iniciado: party de {Count} contra alvo fictício", Party.Length);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public BossEncounter SampleEncounter(long nowMs)
    {
        if (_encounterStartMs == 0) _encounterStartMs = nowMs;
        var elapsedSec = (nowMs - _encounterStartMs) / 1000;
        var t = elapsedSec % 16;

        BossGuideMechanic? now = t < 6
            ? new("demo-now", [0], "Explosão Arcana", "Saia da área marcada no chão — dano fatal.",
                BossGuideSeverity.Wipe, 6000)
            : null;

        var next = new List<BossGuideUpcoming>
        {
            new(new("demo-a", [0], "Investida", "Desvie para o lado", BossGuideSeverity.Dodge, 3000), Math.Max(0, 7000 - t * 1000)),
            new(new("demo-b", [0], "Conjuração de adds", "Foque os invocados", BossGuideSeverity.Dodge, 3000), Math.Max(0, 13000 - t * 1000)),
        };

        var guide = new BossGuideView(now, next, "Guardião de Myrkgard (demo)", 0);
        var rem = Math.Max(0, 300 - (int)(elapsedSec % 300));
        var tone = rem <= 30 ? EnrageTimerTone.Critical : rem <= 90 ? EnrageTimerTone.Warning : EnrageTimerTone.Neutral;
        var enrage = new EnrageTimerView(true, false, $"Enrage {rem / 60:D2}:{rem % 60:D2}", tone);
        return new BossEncounter(guide, enrage);
    }

    private void Tick()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        TickHeals(now);

        for (var i = 0; i < Party.Length; i++)
        {
            var (_, _, prefix, power, _, _, _) = Party[i];
            if (_rng.NextDouble() > 0.7) continue;

            var skills = _skillsByPrefix.GetValueOrDefault(prefix) ?? [prefix * 1_000_000 + 10000];
            var crit = _rng.NextDouble() < 0.22;
            var back = _rng.NextDouble() < 0.35;
            var flags = (crit ? DamageFlags.Critical : DamageFlags.None)
                        | (back ? DamageFlags.BackAttack : DamageFlags.None);
            var dmg = (long)(power * _rng.Next(1500, 6000) * (crit ? 1.8 : 1.0));

            _ingestion.Ingest(new DamageEvent
            {
                Timestamp = now,
                ActorId = FirstActorId + i,
                TargetId = TargetId,
                Damage = dmg,
                SkillCode = skills[_rng.Next(skills.Length)],
                Flags = flags,
            });
        }
    }

    private void TickHeals(long now)
    {
        var clericId = FirstActorId + Array.FindIndex(Party, p => p.Job == JobClass.Cleric);
        if (_rng.NextDouble() < 0.45)
        {
            _ingestion.Ingest(new DamageEvent
            {
                Timestamp = now,
                ActorId = clericId,
                TargetId = FirstActorId + _rng.Next(Party.Length),
                Damage = _rng.Next(2500, 7000),
                SkillCode = ClericHealingLight,
                IsHeal = true,
                Flags = DamageFlags.Heal,
            });
        }

        var gladId = FirstActorId + Array.FindIndex(Party, p => p.Job == JobClass.Gladiator);
        if (_rng.NextDouble() < 0.08)
        {
            _ingestion.Ingest(new DamageEvent
            {
                Timestamp = now,
                ActorId = gladId,
                TargetId = gladId,
                Damage = _rng.Next(1500, 4000),
                SkillCode = GladiatorSelfHeal,
                IsHeal = true,
                Flags = DamageFlags.Heal,
            });
        }
    }

    public void Dispose() => Stop();
}
