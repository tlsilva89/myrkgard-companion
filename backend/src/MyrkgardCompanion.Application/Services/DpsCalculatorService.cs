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
    /// Alvos em que o jogador (ou uma invocação sua) causou dano.
    /// Quando <see cref="MyFightsOnly"/> está ligado e sabemos quem é o jogador local, devolve SEMPRE o conjunto
    /// (mesmo vazio!) para nunca exibir brigas de terceiros por perto enquanto o jogador não está lutando.
    /// Só devolve <c>null</c> (sem filtro) quando o filtro está desligado ou a identidade ainda é desconhecida.
    /// </summary>
    private (HashSet<int>? Mine, bool StrictScope) Scope(IReadOnlyList<DamageEvent> events)
    {
        if (!MyFightsOnly) return (null, false);
        if (_store.GetLocalPlayerEntityId() is not { } me) return (null, false);

        var mine = new HashSet<int>();
        foreach (var e in events)
        {
            if (e.IsHeal || e.Damage <= 0) continue;
            if (_store.ResolveOwner(e.ActorId) != me) continue;
            mine.Add(e.TargetId);
        }

        return (mine, true);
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

        var (mine, strictScope) = Scope(events);
        // Com escopo ativo ("só minhas lutas"), se o jogador ainda não bateu em nenhum alvo,
        // retorna vazio imediatamente — nunca exibe combates alheios acontecendo por perto.
        if (strictScope && mine is { Count: 0 }) return DpsSnapshot.Empty;

        var exigente = BuildDamageSnapshot(events, targetFilter, targetName, mine);
        if (exigente.PlayerStats.Count > 0 || !HouveDano(events)) return exigente;

        // Segunda passada relaxa apenas ConfirmedPlayersOnly (ex.: luta real onde nenhum jogador
        // recebeu apelido ainda), mas PRESERVA o escopo `mine` para nunca vazar brigas de terceiros.
        return BuildDamageSnapshot(events, targetFilter, targetName, mine, exigente: false);
    }

    public DpsSnapshot CalculateDpsForTarget(int targetId)
    {
        var events = _store.GetDamageEvents();
        if (events.Count == 0) return DpsSnapshot.Empty;
        var name = _store.GetMobName(targetId) ?? $"Alvo #{targetId}";
        return BuildDamageSnapshot(events, targetId, name, mine: null);
    }

    public DpsSnapshot CalculateHealing(HealingFightWindow window)
    {
        var events = _store.GetHealEvents();
        if (events.Count == 0) return DpsSnapshot.Empty;

        var participants = BuildHealingScope();
        var exigente = BuildHealingSnapshot(events, window, participants);
        if (exigente.PlayerStats.Count > 0) return exigente;

        // Se o escopo estrito de "minhas lutas" filtrou tudo (só estranhos se curando por perto),
        // devolve vazio em vez de relaxar para curas alheias.
        if (participants is not null && !HasAnyScopedHeal(events, window, participants))
            return DpsSnapshot.Empty;

        return BuildHealingSnapshot(events, window, participants, exigente: false);
    }

    private HashSet<int>? BuildHealingScope()
    {
        if (!MyFightsOnly || _store.GetLocalPlayerEntityId() is not { } me) return null;

        var allowed = new HashSet<int> { me };
        var damageEvents = _store.GetDamageEvents();
        var (mine, _) = Scope(damageEvents);
        if (mine is { Count: > 0 })
        {
            foreach (var e in damageEvents)
            {
                if (e.IsHeal || e.Damage <= 0 || !mine.Contains(e.TargetId)) continue;
                var owner = _store.ResolveOwner(e.ActorId);
                if (IsPlayerActor(owner, exigirIdentificado: false))
                    allowed.Add(owner);
            }
        }
        return allowed;
    }

    private bool HasAnyScopedHeal(IReadOnlyList<DamageEvent> events, HealingFightWindow window, HashSet<int> allowed)
    {
        foreach (var e in events)
        {
            if (e.Damage <= 0 || e.Timestamp < window.StartMs || e.Timestamp > window.EndMs) continue;
            var owner = _store.ResolveOwner(e.ActorId);
            if (allowed.Contains(owner) || allowed.Contains(e.TargetId)) return true;
        }
        return false;
    }

    private DpsSnapshot BuildHealingSnapshot(IReadOnlyList<DamageEvent> events, HealingFightWindow window,
        HashSet<int>? allowedParticipants, bool exigente = true)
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
            if (allowedParticipants is not null && !allowedParticipants.Contains(ownerId) && !allowedParticipants.Contains(e.TargetId))
                continue;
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
        HashSet<int>? mine, bool exigente = true)
    {
        var players = new Dictionary<int, PlayerStatistics>();
        var minTs = long.MaxValue;
        var maxTs = long.MinValue;
        long totalGroupDamage = 0;
        var activeMine = targetFilter is null ? mine : null;

        foreach (var e in events)
        {
            if (e.IsHeal || e.Damage <= 0) continue;
            if (targetFilter is { } tid && e.TargetId != tid) continue;
            if (activeMine is not null && !activeMine.Contains(e.TargetId)) continue;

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

            var nickname = _store.GetNickname(playerId) ?? string.Empty;
            var (gs, cp) = _store.GetPlayerPower(playerId, nickname);
            stat = new PlayerStatistics
            {
                PlayerId = playerId,
                Nickname = nickname,
                Job = job,
                GearScore = gs,
                CombatPower = cp,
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
