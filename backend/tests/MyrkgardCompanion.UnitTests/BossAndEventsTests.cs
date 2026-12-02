using Microsoft.Extensions.Logging.Abstractions;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Infrastructure.Data;
using MyrkgardCompanion.Infrastructure.Localization;
using MyrkgardCompanion.Infrastructure.Protocol;
using Xunit;

namespace MyrkgardCompanion.UnitTests;

public sealed class BossAndEventsTests
{
    [Fact]
    public void HpTracker_RaisesBossHpResetWhenReturningToFull()
    {
        var tracker = new HpTrackerService();
        int? resetEntity = null;
        tracker.BossHpReset += (_, id) => resetEntity = id;

        tracker.ProcessHpUpdate(new HpUpdateEvent(500, 1000, 1000, 1000));
        tracker.ProcessHpUpdate(new HpUpdateEvent(500, 600, 1000, 2000));
        Assert.Null(resetEntity);

        tracker.ProcessHpUpdate(new HpUpdateEvent(500, 1000, 1000, 3000));
        Assert.Equal(500, resetEntity);
    }

    [Fact]
    public void BossEncounterService_ComputesActiveMechanicAndUnlockedEnrage()
    {
        var parser = new Aion2PacketParser(NullLogger<Aion2PacketParser>.Instance);
        var store = new CombatDataStore();
        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()) });
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        var mobs = new JsonMobRepository(paths, loc, NullLogger<JsonMobRepository>.Instance);
        var dps = new DpsCalculatorService(store, skills, mobs);
        var hp = new HpTrackerService();
        var guideRepo = new StubBossGuideRepo();

        var service = new BossEncounterService(parser, hp, dps, store, mobs, guideRepo);

        store.SetNickname(10, "Herói", isConfirmedPlayer: true);
        store.SetEntityNpcId(500, 7777);
        store.SetMobName(500, "Dragão");
        var dmg = new DamageEvent { Timestamp = 10_000, ActorId = 10, TargetId = 500, Damage = 5000, SkillCode = 11010000 };
        store.AppendDamageEvent(dmg);
        parser.EmitDamage(dmg);
        parser.EmitBossSkillCast(new BossSkillCastEvent(500, 888, 12_000));

        var encounter = service.Evaluate(13_000);
        Assert.NotNull(encounter.Guide.Now);
        Assert.Equal("Sopro Flamejante", encounter.Guide.Now!.Title);
        Assert.True(encounter.Enrage.Visible);
        Assert.False(encounter.Enrage.IsLocked);
        Assert.Equal(EnrageTimerTone.Warning, encounter.Enrage.Tone); // 60s total - 3s elapsed = 57s <= 90s
    }

    [Fact]
    public void EventScheduler_GeneratesUpcomingRiftsWithoutExternalFile()
    {
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()) });
        var scheduler = new JsonEventSchedulerService(paths, NullLogger<JsonEventSchedulerService>.Instance);

        var rifts = scheduler.GetUpcomingRifts(GameRegion.LA, days: 1);
        Assert.NotEmpty(rifts);
        Assert.NotNull(scheduler.GetNextRift(GameRegion.LA));
    }

    private sealed class StubBossGuideRepo : IBossGuideRepository
    {
        public BossGuideDefinition? GetGuide(int npcId) => npcId == 7777
            ? new BossGuideDefinition(7777, "Dragão", 60,
                [new BossGuideMechanic("breath", [888], "Sopro Flamejante", "Esquive", BossGuideSeverity.Wipe, 5000, 30_000)])
            : null;
    }
}
