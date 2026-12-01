using System.Text.Json;
using AionFlex.Core.Interfaces;
using AionFlex.Core.Models;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.Hosting;

/// <summary>
/// Gera um combate fictício (party de 4 contra um alvo) passando pelo MESMO caminho de ingestão
/// do modo ao vivo (DataRepository → DpsCalculator originais). Permite testar a UI sem o jogo e
/// sem CAP_NET_RAW. Nomes e IDs são inventados; skills vêm de data/skills.json.
/// </summary>
public sealed class DemoCombatSource : IDisposable
{
    private static readonly (string Name, JobClass Job, int Prefix, double Power)[] Party =
    [
        ("Ventania", JobClass.Sorcerer, 15, 1.30),
        ("Lâmina", JobClass.Gladiator, 11, 1.10),
        ("Sombra", JobClass.Assassin, 13, 1.20),
        ("Prece", JobClass.Cleric, 17, 0.45),
    ];

    private const int FirstActorId = 900001;
    private const int TargetId = 990001;

    private readonly CombatIngestionService _ingestion;
    private readonly IDataRepository _repo;
    private readonly ILogger<DemoCombatSource> _logger;
    private readonly Random _rng = new();
    private Dictionary<int, int[]> _skillsByPrefix = new();
    private Timer? _timer;

    public DemoCombatSource(CombatIngestionService ingestion, IDataRepository repo, ILogger<DemoCombatSource> logger)
    {
        _ingestion = ingestion;
        _repo = repo;
        _logger = logger;
    }

    public bool IsRunning => _timer is not null;

    public void Start()
    {
        if (_timer is not null) return;
        _skillsByPrefix = LoadAttackSkills();
        for (var i = 0; i < Party.Length; i++)
        {
            _repo.SetNickname(FirstActorId + i, Party[i].Name, isConfirmedPlayer: true);
            _repo.SetJobClass(FirstActorId + i, Party[i].Job);
        }
        _repo.SetMobName(TargetId, "Boneco de Treino (demo)");
        _timer = new Timer(_ => Tick(), null, 0, 250);
        _logger.LogInformation("Modo demo iniciado: party de {N} contra alvo fictício", Party.Length);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void Tick()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        for (var i = 0; i < Party.Length; i++)
        {
            var (_, _, prefix, power) = Party[i];
            if (_rng.NextDouble() > 0.7) continue;
            var skills = _skillsByPrefix.GetValueOrDefault(prefix) ?? [prefix * 1_000_000 + 10000];
            var crit = _rng.NextDouble() < 0.2;
            var dmg = (int)(power * _rng.Next(1500, 6000) * (crit ? 1.8 : 1.0));
            _ingestion.Ingest(new DamageEvent
            {
                Timestamp = now,
                ActorId = FirstActorId + i,
                TargetId = TargetId,
                Damage = dmg,
                SkillCode = skills[_rng.Next(skills.Length)],
            });
        }
    }

    private Dictionary<int, int[]> LoadAttackSkills()
    {
        var result = new Dictionary<int, int[]>();
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "data", "skills.json")));
            foreach (var cls in doc.RootElement.GetProperty("classes").EnumerateObject())
            {
                var prefix = cls.Value.GetProperty("prefix").GetInt32();
                var codes = cls.Value.GetProperty("skills").EnumerateObject()
                    .Where(s => s.Value.TryGetProperty("cat", out var cat) &&
                                cat.EnumerateArray().Any(c => c.GetString() == "Attack"))
                    .Select(s => int.Parse(s.Name))
                    .Take(8)
                    .ToArray();
                if (codes.Length > 0) result[prefix] = codes;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "skills.json indisponível; usando códigos genéricos no demo");
        }
        return result;
    }

    public void Dispose() => Stop();
}
