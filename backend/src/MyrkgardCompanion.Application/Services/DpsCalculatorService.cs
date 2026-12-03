using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Application.Services;

/// <summary>
/// Motor próprio de cálculo de DPS, HPS e detalhamento por skill.
/// Faz atribuição de invocações ao dono, filtragem de NPCs atacantes, inferência de classe por prefixo de skill
/// e recorte por modo Chefe/Todos ou alvo específico.
/// </summary>
public sealed class DpsCalculatorService : IDpsCalculator
{
    private readonly ICombatDataStore _store;
    private readonly ISkillRepository _skills;
    private readonly IMobRepository _mobs;
    private volatile bool _bossOnly;
    private int? _lastPrimaryTargetId;

    public DpsCalculatorService(ICombatDataStore store, ISkillRepository skills, IMobRepository mobs)
    {
        _store = store;
        _skills = skills;
        _mobs = mobs;
    }

    public bool IsBossOnlyMode => _bossOnly;

    public void SetBossOnlyMode(bool bossOnly) => _bossOnly = bossOnly;

    /// <summary>
    /// Só conta as lutas das quais o jogador participa. Sem isso o medidor soma qualquer briga que
    /// aconteça por perto — gente desconhecida aparecendo com 15 de dano enquanto você nem está lutando.
    /// Um alvo é "meu" quando eu (ou uma invocação minha) causei dano nele.
    /// Enquanto o jogo não disser quem eu sou (MyCharAppear_NT só vem no login/troca de mapa) não dá para
    /// filtrar, e aí tudo volta a ser contado — melhor mostrar demais do que esconder a sua própria luta.
    /// </summary>
    public bool MyFightsOnly { get; set; } = true;

    public void SetMyFightsOnly(bool only) => MyFightsOnly = only;

    /// <summary>
    /// Só mostra como jogador quem o jogo confirmou ser um (apelido recebido em <c>CharAppear_NT</c> ou
    /// <c>MyCharAppear_NT</c>), como faz o app oficial. É o que impede uma entidade qualquer de virar uma
    /// linha "#1234" no medidor. O próprio jogador é sempre exceção.
    /// </summary>
    public bool ConfirmedPlayersOnly { get; set; } = true;

    public void SetConfirmedPlayersOnly(bool only) => ConfirmedPlayersOnly = only;

    /// <summary>
    /// Alvos em que o jogador bateu, e se dá para confiar na identidade que temos. A identidade só é
    /// confiável quando vemos o jogador <b>batendo</b>: o id muda a cada mapa e o pacote que traz o novo
    /// se perde às vezes, e um id velho pode até aparecer como alvo de outra pessoa. Sem confiança,
    /// nenhum dos dois filtros vale — medidor vazio no meio da luta é pior do que mostrar demais.
    /// </summary>
    private (HashSet<int>? Mine, bool Trusted) Scope(IReadOnlyList<DamageEvent> events)
    {
        if (_store.GetLocalPlayerEntityId() is not { } me) return (null, false);

        var mine = new HashSet<int>();
        foreach (var e in events)
        {
            if (e.IsHeal || e.Damage <= 0) continue;
            if (_store.ResolveOwner(e.ActorId) != me) continue;
            mine.Add(e.TargetId);
        }

        // Confiança é só sobre o escopo: sem ver o jogador batendo, o id pode ser de outro mapa.
        if (mine.Count == 0) return (null, false);
        return (MyFightsOnly ? mine : null, true);
    }

    /// <summary>Há dano de alguém no registro? Usado para decidir se um medidor vazio é suspeito.</summary>
    private static bool HouveDano(IReadOnlyList<DamageEvent> events)
    {
        foreach (var e in events)
            if (!e.IsHeal && e.Damage > 0) return true;
        return false;
    }

    public void Reset() => _lastPrimaryTargetId = null;

    public int? GetCurrentTargetId()
    {
        var events = _store.GetDamageEvents();
        if (events.Count == 0) return _lastPrimaryTargetId;

        var (mine, _) = Scope(events);
        var targetDamage = new Dictionary<int, long>();
        foreach (var e in events)
        {
            if (e.IsHeal || e.Damage <= 0) continue;
            if (!IsPlayerActor(e.ActorId)) continue;
            if (mine is not null && !mine.Contains(e.TargetId)) continue;
            if (_bossOnly && !IsBossTarget(e.TargetId)) continue;
            targetDamage[e.TargetId] = targetDamage.GetValueOrDefault(e.TargetId) + e.Damage;
        }

        if (targetDamage.Count == 0) return _lastPrimaryTargetId;
        var primary = targetDamage.OrderByDescending(kv => kv.Value).First().Key;
        _lastPrimaryTargetId = primary;
        return primary;
    }

    public IReadOnlyList<int> GetKnownTargetIds()
    {
        var events = _store.GetDamageEvents();
        if (events.Count == 0) return Array.Empty<int>();

        var (mine, _) = Scope(events);
        var totals = new Dictionary<int, long>();
        foreach (var e in events)
        {
            if (e.IsHeal || e.Damage <= 0) continue;
            if (!IsPlayerActor(e.ActorId)) continue;
            if (mine is not null && !mine.Contains(e.TargetId)) continue;
            if (_bossOnly && !IsBossTarget(e.TargetId)) continue;
            totals[e.TargetId] = totals.GetValueOrDefault(e.TargetId) + e.Damage;
        }

        return totals.OrderByDescending(kv => kv.Value).Select(kv => kv.Key).ToList();
    }

    public long GetTargetFirstDamageTime(int targetId)
    {
        var events = _store.GetDamageEvents();
        var min = long.MaxValue;
        foreach (var e in events)
        {
            if (e.IsHeal || e.TargetId != targetId || e.Damage <= 0) continue;
            if (e.Timestamp < min) min = e.Timestamp;
        }
        return min == long.MaxValue ? 0 : min;
    }

    public DpsSnapshot CalculateDps()
    {
        var events = _store.GetDamageEvents();
        if (events.Count == 0) return DpsSnapshot.Empty;

        int? targetFilter = null;
        string targetName = "All Targets";

        if (_bossOnly)
        {
            targetFilter = GetCurrentTargetId();
            if (targetFilter is null) return DpsSnapshot.Empty;
            targetName = _store.GetMobName(targetFilter.Value) ?? $"Chefe #{targetFilter.Value}";
        }
        else
        {
            var targets = GetKnownTargetIds();
            if (targets.Count == 1)
            {
                targetName = _store.GetMobName(targets[0]) ?? $"Alvo #{targets[0]}";
                _lastPrimaryTargetId = targets[0];
            }
            else if (targets.Count > 1)
            {
                _lastPrimaryTargetId = targets[0];
            }
        }

        var exigente = BuildDamageSnapshot(events, targetFilter, targetName);
        if (exigente.PlayerStats.Count > 0 || !HouveDano(events)) return exigente;

        // Vazio com gente lutando: ou ninguém foi identificado ainda, ou o id que temos ficou para trás.
        // Melhor mostrar de mais do que esconder a luta (e, no modo sob demanda, o overlay inteiro).
        return BuildDamageSnapshot(events, targetFilter, targetName, exigente: false);
    }

    public DpsSnapshot CalculateDpsForTarget(int targetId)
    {
        var events = _store.GetDamageEvents();
        if (events.Count == 0) return DpsSnapshot.Empty;
        var name = _store.GetMobName(targetId) ?? $"Alvo #{targetId}";
        return BuildDamageSnapshot(events, targetId, name);
    }

    public DpsSnapshot CalculateHealing(HealingFightWindow window)
    {
        var events = _store.GetHealEvents();
        if (events.Count == 0) return DpsSnapshot.Empty;

        var exigente = BuildHealingSnapshot(events, window);
        if (exigente.PlayerStats.Count > 0) return exigente;

        // Mesma rede do medidor de dano: cura acontecendo e ninguém identificado não pode virar tela vazia.
        return BuildHealingSnapshot(events, window, exigente: false);
    }

    private DpsSnapshot BuildHealingSnapshot(IReadOnlyList<DamageEvent> events, HealingFightWindow window,
        bool exigente = true)
    {
        var players = new Dictionary<int, PlayerStatistics>();
        var minTs = long.MaxValue;
        var maxTs = long.MinValue;
        long totalHeal = 0;

        foreach (var e in events)
        {
            if (e.Damage <= 0) continue;
            if (e.Timestamp < window.StartMs || e.Timestamp > window.EndMs) continue;

            var ownerId = _store.ResolveOwner(e.ActorId);
            if (!IsPlayerActor(ownerId, exigente)) continue;

            if (e.Timestamp < minTs) minTs = e.Timestamp;
            if (e.Timestamp > maxTs) maxTs = e.Timestamp;

            var stat = GetOrCreatePlayer(players, ownerId, e.SkillCode);
            stat.HealAmount += e.Damage;
            stat.TotalDamage += e.Damage;
            stat.TotalHits++;
            if (e.IsCrit) stat.CritHits++;
            totalHeal += e.Damage;
            AccumulateSkill(stat, e);
        }

        if (players.Count == 0) return DpsSnapshot.Empty;
        var durationMs = Math.Max(1000, maxTs - minTs);
        var seconds = durationMs / 1000.0;
        foreach (var p in players.Values)
        {
            p.Dps = p.HealAmount / seconds;
            p.DamageContribution = totalHeal > 0 ? 100.0 * p.HealAmount / totalHeal : 0;
        }

        return new DpsSnapshot
        {
            TargetName = "Cura",
            BattleTimeMs = durationMs,
            PlayerStats = players,
        };
    }

    private DpsSnapshot BuildDamageSnapshot(IReadOnlyList<DamageEvent> events, int? targetFilter, string targetName,
        bool exigente = true)
    {
        var players = new Dictionary<int, PlayerStatistics>();
        var minTs = long.MaxValue;
        var maxTs = long.MinValue;
        long totalGroupDamage = 0;
        var (scopeMine, _) = Scope(events);
        var mine = exigente && targetFilter is null ? scopeMine : null;

        foreach (var e in events)
        {
            if (e.IsHeal || e.Damage <= 0) continue;
            if (targetFilter is { } tid && e.TargetId != tid) continue;
            if (mine is not null && !mine.Contains(e.TargetId)) continue;

            var ownerId = _store.ResolveOwner(e.ActorId);
            if (!IsPlayerActor(ownerId, exigente)) continue;

            if (e.Timestamp < minTs) minTs = e.Timestamp;
            if (e.Timestamp > maxTs) maxTs = e.Timestamp;

            var stat = GetOrCreatePlayer(players, ownerId, e.SkillCode);
            stat.TotalDamage += e.Damage;
            totalGroupDamage += e.Damage;

            if (!e.IsDoT)
            {
                stat.TotalHits++;
                if (e.IsCrit) stat.CritHits++;
                if (e.IsBack) stat.BackHits++;
            }

            AccumulateSkill(stat, e);
        }

        if (players.Count == 0) return new DpsSnapshot { TargetName = targetName, TargetId = targetFilter };

        var durationMs = Math.Max(1000, maxTs - minTs);
        var seconds = durationMs / 1000.0;

        foreach (var p in players.Values)
        {
            p.Dps = p.TotalDamage / seconds;
            p.DamageContribution = totalGroupDamage > 0 ? 100.0 * p.TotalDamage / totalGroupDamage : 0;
        }

        return new DpsSnapshot
        {
            TargetName = targetName,
            TargetId = targetFilter,
            BattleTimeMs = durationMs,
            PlayerStats = players,
        };
    }

    private PlayerStatistics GetOrCreatePlayer(Dictionary<int, PlayerStatistics> map, int playerId, int skillCode)
    {
        if (!map.TryGetValue(playerId, out var stat))
        {
            var job = _store.GetJobClass(playerId);
            if (job == JobClass.Unknown)
            {
                job = JobClassExtensions.InferFromSkillCode(skillCode);
                if (job != JobClass.Unknown) _store.SetJobClass(playerId, job);
            }

            stat = new PlayerStatistics
            {
                PlayerId = playerId,
                Nickname = _store.GetNickname(playerId) ?? string.Empty,
                Job = job,
            };
            map[playerId] = stat;
        }
        else if (stat.Job == JobClass.Unknown)
        {
            var inferred = JobClassExtensions.InferFromSkillCode(skillCode);
            if (inferred != JobClass.Unknown)
            {
                stat.Job = inferred;
                _store.SetJobClass(playerId, inferred);
            }
        }

        return stat;
    }

    private void AccumulateSkill(PlayerStatistics stat, DamageEvent e)
    {
        if (!stat.SkillBreakdown.TryGetValue(e.SkillCode, out var skill))
        {
            skill = new SkillStatistics
            {
                SkillCode = e.SkillCode,
                SkillName = _skills.GetSkillName(e.SkillCode),
            };
            stat.SkillBreakdown[e.SkillCode] = skill;
        }

        if (e.IsDoT)
        {
            skill.DotTimes++;
            skill.DotDamageAmount += e.Damage;
        }
        else
        {
            skill.Times++;
            skill.DamageAmount += e.Damage;
            if (e.Damage < skill.MinDamage) skill.MinDamage = e.Damage;
            if (e.Damage > skill.MaxDamage) skill.MaxDamage = e.Damage;
            if (e.IsCrit) skill.CritTimes++;
            if (e.IsBack) skill.BackTimes++;
            if (e.IsPerfect) skill.PerfectTimes++;
            if (e.IsDouble) skill.DoubleTimes++;
        }

        if (e.MultiHitCount > 0)
        {
            skill.MultiHitCount += e.MultiHitCount;
            skill.MultiHitDamage += e.MultiHitDamage;
        }
    }

    private bool IsPlayerActor(int actorId, bool exigirIdentificado = true)
    {
        if (_store.IsConfirmedPlayer(actorId)) return true;
        if (_store.GetLocalPlayerEntityId() == actorId) return true;   // eu sempre entro

        // Desconhecido: ou é jogador de quem nunca recebemos a identidade, ou é um NPC/invocação alheia.
        // Com ConfirmedPlayersOnly tratamos como "não é linha de jogador" — é o que tira do medidor as
        // linhas "#1234" de quem nem está no grupo.
        //
        // Desconhecido fora: é o que tira as linhas "#1234". Isto NÃO depende de sabermos quem é o
        // jogador — essa confusão era o que trazia o lixo de volta sempre que a identidade defasava.
        // A rede de segurança contra medidor vazio é outra: a segunda passada, sem exigência nenhuma.
        if (ConfirmedPlayersOnly && exigirIdentificado) return false;

        // Se foi explicitamente classificado como NPC/mob e não é jogador confirmado, filtra das linhas de DPS.
        return _store.GetEntityNpcId(actorId) is null && _store.GetMobName(actorId) is null;
    }

    private bool IsBossTarget(int targetId)
    {
        var npcId = _store.GetEntityNpcId(targetId);
        return npcId is { } id && _mobs.IsBoss(id);
    }
}
