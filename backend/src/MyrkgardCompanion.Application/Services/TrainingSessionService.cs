using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Application.Services;

/// <summary>
/// Modo treino em boneco (dummy): cronômetro configurável (∞, 30s, 1m, 2m, 3m, 5m),
/// gravação da sessão do jogador local e comparação A/B detalhada por skill.
/// </summary>
public sealed class TrainingSessionService
{
    private readonly CombatIngestionService _ingestion;
    private readonly IDpsCalculator _calculator;
    private readonly ICombatDataStore _store;
    private readonly ITrainingRepository _repository;

    private readonly object _lock = new();
    private bool _running;
    private int _targetSeconds;
    private long _startedAtMs;
    private string _label = string.Empty;

    public TrainingSessionService(
        CombatIngestionService ingestion,
        IDpsCalculator calculator,
        ICombatDataStore store,
        ITrainingRepository repository)
    {
        _ingestion = ingestion;
        _calculator = calculator;
        _store = store;
        _repository = repository;
    }

    public event EventHandler<TrainingRun>? RunCompleted;

    public bool IsRunning { get { lock (_lock) return _running; } }
    public int TargetDurationSeconds { get { lock (_lock) return _targetSeconds; } }

    public TimeSpan Elapsed(long nowMs)
    {
        lock (_lock)
            return _running ? TimeSpan.FromMilliseconds(Math.Max(0, nowMs - _startedAtMs)) : TimeSpan.Zero;
    }

    public TimeSpan? Remaining(long nowMs)
    {
        lock (_lock)
        {
            if (!_running || _targetSeconds <= 0) return null;
            var leftMs = (_startedAtMs + _targetSeconds * 1000L) - nowMs;
            return TimeSpan.FromMilliseconds(Math.Max(0, leftMs));
        }
    }

    public void Start(int durationSeconds, string? label = null, long? nowMs = null)
    {
        var ts = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _ingestion.ResetCombat();
        _calculator.Reset();

        lock (_lock)
        {
            _running = true;
            _targetSeconds = Math.Max(0, durationSeconds);
            _startedAtMs = ts;
            _label = string.IsNullOrWhiteSpace(label)
                ? $"Treino {DateTime.Now:HH:mm:ss}"
                : label.Trim();
        }
    }

    /// <summary>Chamar periodicamente (ex.: 500 ms). Encerra e salva automaticamente ao atingir a duração alvo.</summary>
    public TrainingRun? Tick(long nowMs)
    {
        bool shouldStop;
        lock (_lock)
            shouldStop = _running && _targetSeconds > 0 && (nowMs - _startedAtMs) >= _targetSeconds * 1000L;

        return shouldStop ? StopAndSave(nowMs) : null;
    }

    public TrainingRun? StopAndSave(long? nowMs = null)
    {
        int targetSec;
        long startedMs;
        string label;

        lock (_lock)
        {
            if (!_running) return null;
            _running = false;
            targetSec = _targetSeconds;
            startedMs = _startedAtMs;
            label = _label;
        }

        var endMs = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var snap = _calculator.CalculateDps();
        if (snap.PlayerStats.Count == 0) return null;

        var localId = _store.GetLocalPlayerEntityId();
        var player = (localId is { } id && snap.PlayerStats.TryGetValue(id, out var lp))
            ? lp
            : snap.PlayerStats.Values.OrderByDescending(p => p.TotalDamage).FirstOrDefault();

        if (player is null || player.TotalDamage <= 0) return null;

        var actualMs = Math.Max(1000, Math.Max(endMs - startedMs, snap.BattleTimeMs));
        var dps = player.TotalDamage / (actualMs / 1000.0);

        var skills = player.SkillBreakdown.Values
            .Where(s => s.DamageAmount + s.DotDamageAmount > 0)
            .OrderByDescending(s => s.DamageAmount + s.DotDamageAmount)
            .Select(s => new FightSkillRecord(
                s.SkillCode,
                s.SkillName,
                s.DamageAmount + s.DotDamageAmount,
                s.Times + s.DotTimes,
                s.CritTimes,
                s.DotDamageAmount))
            .ToList();

        var run = new TrainingRun(
            Guid.NewGuid().ToString("N")[..12],
            label,
            DateTimeOffset.FromUnixTimeMilliseconds(startedMs),
            targetSec,
            actualMs,
            player.TotalDamage,
            dps,
            player.TotalHits,
            player.CritHits,
            player.BackHits,
            skills);

        _repository.SaveRun(run);
        RunCompleted?.Invoke(this, run);
        return run;
    }

    public IReadOnlyList<TrainingRun> GetRuns(int limit = 50) => _repository.GetRecentRuns(limit);

    public bool DeleteRun(string id) => _repository.DeleteRun(id);

    /// <summary>Compara a sessão B em relação à linha de base A (delta total e por skill).</summary>
    public static TrainingComparisonResult Compare(TrainingRun runA, TrainingRun runB)
    {
        var dpsDelta = runB.Dps - runA.Dps;
        var dpsPct = runA.Dps > 0 ? (dpsDelta / runA.Dps) * 100.0 : 0;
        var critDelta = runB.CritRate - runA.CritRate;

        var secA = Math.Max(1.0, runA.ActualDurationMs / 1000.0);
        var secB = Math.Max(1.0, runB.ActualDurationMs / 1000.0);

        var mapA = runA.Skills.ToDictionary(s => s.SkillCode);
        var mapB = runB.Skills.ToDictionary(s => s.SkillCode);
        var allCodes = mapA.Keys.Union(mapB.Keys);

        var deltas = new List<TrainingSkillDelta>();
        foreach (var code in allCodes)
        {
            mapA.TryGetValue(code, out var sa);
            mapB.TryGetValue(code, out var sb);
            var name = sb?.SkillName ?? sa?.SkillName ?? $"Skill {code}";
            var dpsA = (sa?.TotalDamage ?? 0) / secA;
            var dpsB = (sb?.TotalDamage ?? 0) / secB;
            var diff = dpsB - dpsA;
            var pct = dpsA > 0 ? (diff / dpsA) * 100.0 : (dpsB > 0 ? 100.0 : 0);
            deltas.Add(new TrainingSkillDelta(code, name, dpsA, dpsB, diff, pct, sa?.Hits ?? 0, sb?.Hits ?? 0));
        }

        deltas.Sort((x, y) => Math.Abs(y.DpsDelta).CompareTo(Math.Abs(x.DpsDelta)));
        return new TrainingComparisonResult(runA, runB, dpsDelta, dpsPct, critDelta, deltas);
    }
}
