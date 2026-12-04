using Microsoft.Extensions.Logging.Abstractions;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;
using MyrkgardCompanion.Infrastructure.Data;
using MyrkgardCompanion.Infrastructure.Localization;
using MyrkgardCompanion.Infrastructure.Persistence;
using MyrkgardCompanion.Infrastructure.Protocol;
using Xunit;

namespace MyrkgardCompanion.UnitTests;

public sealed class FightHistoryAndTrainingTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"myrkgard-test-{Guid.NewGuid():N}.db");

    private (
        CombatDataStore Store,
        CombatIngestionService Ingestion,
        DpsCalculatorService Calc,
        CombatSessionManager Sessions,
        TrainingSessionService Training,
        DeathRecapService DeathRecap) CreatePipeline()
    {
        var opts = new CompanionOptions
        {
            DatabasePath = _dbPath,
            DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()),
        };
        var db = new SqliteCompanionDatabase(opts);
        var fightRepo = new SqliteFightHistoryRepository(db);
        var trainingRepo = new SqliteTrainingRepository(db);

        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(opts);
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        var mobs = new JsonMobRepository(paths, loc, NullLogger<JsonMobRepository>.Instance);
        var store = new CombatDataStore();
        var hp = new HpTrackerService();
        var calc = new DpsCalculatorService(store, skills, mobs);
        var parser = new Aion2PacketParser(NullLogger<Aion2PacketParser>.Instance);
        var ingestion = new CombatIngestionService(new NoopCapture(), parser, store, mobs, skills, hp, NullLogger<CombatIngestionService>.Instance);
        var sessions = new CombatSessionManager(ingestion, calc, store, mobs, fightRepo, NullLogger<CombatSessionManager>.Instance);
        var training = new TrainingSessionService(ingestion, calc, store, trainingRepo);
        var deathRecap = new DeathRecapService(ingestion, store, skills, hp);

        return (store, ingestion, calc, sessions, training, deathRecap);
    }

    [Fact]
    public void CombatSessionManager_PersistsFightInSqliteAndTracksPersonalBest()
    {
        var (store, ingestion, _, sessions, _, _) = CreatePipeline();
        store.SetLocalPlayer(1, "Ventania");
        store.SetMobName(500, "Kromede");

        // Primeira luta: 10.000 dano em 2s = 5.000 DPS → novo PB
        ingestion.Ingest(new DamageEvent { Timestamp = 1000, ActorId = 1, TargetId = 500, Damage = 5000, SkillCode = 15010000, Flags = DamageFlags.Critical });
        ingestion.Ingest(new DamageEvent { Timestamp = 3000, ActorId = 1, TargetId = 500, Damage = 5000, SkillCode = 15020000 });

        var first = sessions.CommitCurrentFight(isDemo: false);
        Assert.NotNull(first);
        Assert.True(first!.IsNewPersonalBest);
        Assert.Equal(5000, first.LocalPlayerDps, precision: 1);

        // Segunda luta mais fraca (3.000 DPS) → não é PB
        ingestion.ResetCombat();
        ingestion.Ingest(new DamageEvent { Timestamp = 10_000, ActorId = 1, TargetId = 500, Damage = 3000, SkillCode = 15010000 });
        ingestion.Ingest(new DamageEvent { Timestamp = 12_000, ActorId = 1, TargetId = 500, Damage = 3000, SkillCode = 15010000 });

        var second = sessions.CommitCurrentFight(isDemo: false);
        Assert.NotNull(second);
        Assert.False(second!.IsNewPersonalBest);

        // Terceira luta mais forte (8.000 DPS) → novo PB substitui o anterior
        ingestion.ResetCombat();
        ingestion.Ingest(new DamageEvent { Timestamp = 20_000, ActorId = 1, TargetId = 500, Damage = 8000, SkillCode = 15010000 });
        ingestion.Ingest(new DamageEvent { Timestamp = 22_000, ActorId = 1, TargetId = 500, Damage = 8000, SkillCode = 15010000 });

        var third = sessions.CommitCurrentFight(isDemo: false);
        Assert.NotNull(third);
        Assert.True(third!.IsNewPersonalBest);

        var history = sessions.GetHistory(10, "Kromede");
        Assert.Equal(3, history.Count);
        var pbs = sessions.GetPersonalBests();
        Assert.Single(pbs);
        Assert.Equal(8000, pbs[0].BestDps, precision: 1);

        // Resumo para clipboard
        var summary = CombatSummaryFormatter.FormatFightRecord(third);
        Assert.Contains("[Myrkgard] Kromede", summary);
        Assert.Contains("★PB", summary);
        Assert.Contains("Ventania", summary);
    }

    [Fact]
    public void TrainingSessionService_SavesRunsAndComputesAbComparison()
    {
        var (store, ingestion, _, _, training, _) = CreatePipeline();
        store.SetLocalPlayer(1, "Ventania");
        store.SetMobName(900, "Boneco");

        // Run A: 10.000 dano em 10s = 1.000 DPS
        training.Start(10, "Build A", nowMs: 1000);
        ingestion.Ingest(new DamageEvent { Timestamp = 2000, ActorId = 1, TargetId = 900, Damage = 6000, SkillCode = 15010000 });
        ingestion.Ingest(new DamageEvent { Timestamp = 5000, ActorId = 1, TargetId = 900, Damage = 4000, SkillCode = 15020000 });
        var runA = training.Tick(11_000);
        Assert.NotNull(runA);
        Assert.False(training.IsRunning);

        // Run B: 15.000 dano em 10s = 1.500 DPS (+50%)
        training.Start(10, "Build B", nowMs: 20_000);
        ingestion.Ingest(new DamageEvent { Timestamp = 21_000, ActorId = 1, TargetId = 900, Damage = 11_000, SkillCode = 15010000, Flags = DamageFlags.Critical });
        ingestion.Ingest(new DamageEvent { Timestamp = 25_000, ActorId = 1, TargetId = 900, Damage = 4000, SkillCode = 15020000 });
        var runB = training.StopAndSave(nowMs: 30_000);
        Assert.NotNull(runB);

        var cmp = TrainingSessionService.Compare(runA!, runB!);
        Assert.Equal(500, cmp.DpsDelta, precision: 1);
        Assert.Equal(50.0, cmp.DpsDeltaPercent, precision: 1);
        Assert.Equal(2, cmp.SkillDeltas.Count);
        Assert.Equal(15010000, cmp.SkillDeltas[0].SkillCode);
        Assert.Equal(500, cmp.SkillDeltas[0].DpsDelta, precision: 1);
        Assert.Equal(2, training.GetRuns().Count);
    }

    [Fact]
    public void DeathRecapService_RecordsIncomingHitsOnLocalPlayerOnly()
    {
        var (store, ingestion, _, _, _, deathRecap) = CreatePipeline();
        store.SetLocalPlayer(1, "Ventania");
        store.SetMobName(500, "Boss");

        ingestion.Ingest(new DamageEvent { Timestamp = 1000, ActorId = 500, TargetId = 1, Damage = 2500, SkillCode = 9001, Flags = DamageFlags.Critical });
        ingestion.Ingest(new DamageEvent { Timestamp = 2000, ActorId = 500, TargetId = 2, Damage = 9999, SkillCode = 9001 }); // outro jogador

        var hits = deathRecap.GetRecentHits();
        Assert.Single(hits);
        Assert.Equal(2500, deathRecap.TotalDamageTaken);
        Assert.Equal("Boss", hits[0].AttackerName);
        Assert.True(hits[0].IsCrit);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (File.Exists(_dbPath)) File.Delete(_dbPath); } catch { }
        try { if (File.Exists(_dbPath + "-wal")) File.Delete(_dbPath + "-wal"); } catch { }
        try { if (File.Exists(_dbPath + "-shm")) File.Delete(_dbPath + "-shm"); } catch { }
    }

    private sealed class NoopCapture : IPacketCaptureService
    {
        public bool IsRunning => false;
        public IReadOnlyList<string> ActiveDeviceNames => Array.Empty<string>();
        public event EventHandler<CapturedPayload>? PayloadCaptured { add { } remove { } }
        public void Start() { }
        public void Stop() { }
        public (long Received, long Dropped) GetCaptureStatistics() => (0, 0);
        public void Dispose() { }
    }
}
