using Microsoft.Extensions.Logging.Abstractions;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.ValueObjects;
using MyrkgardCompanion.Infrastructure.Data;
using MyrkgardCompanion.Infrastructure.Localization;
using Xunit;

namespace MyrkgardCompanion.UnitTests;

public sealed class DpsCalculatorTests
{
    private static (CombatDataStore Store, DpsCalculatorService Calc) CreateSut()
    {
        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()) });
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        var mobs = new JsonMobRepository(paths, loc, NullLogger<JsonMobRepository>.Instance);
        var store = new CombatDataStore();
        return (store, new DpsCalculatorService(store, skills, mobs));
    }

    [Fact]
    public void CalculateDps_AggregatesDamageBreakdownAndSummons()
    {
        var (store, calc) = CreateSut();
        store.SetNickname(10, "Ventania", isConfirmedPlayer: true);
        store.RegisterSummon(99, 10);
        store.SetMobName(500, "Guardião");

        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = 10, TargetId = 500, Damage = 4000, SkillCode = 15010000, Flags = DamageFlags.Critical | DamageFlags.BackAttack });
        store.AppendDamageEvent(new DamageEvent { Timestamp = 3000, ActorId = 99, TargetId = 500, Damage = 2000, SkillCode = 15020000 });
        store.AppendDamageEvent(new DamageEvent { Timestamp = 3000, ActorId = 10, TargetId = 500, Damage = 1000, SkillCode = 15010000, IsDoT = true });

        var snap = calc.CalculateDps();

        Assert.Equal("Guardião", snap.TargetName);
        Assert.Equal(2000, snap.BattleTimeMs);
        Assert.Single(snap.PlayerStats);

        var p = snap.PlayerStats[10];
        Assert.Equal("Ventania", p.Nickname);
        Assert.Equal(JobClass.Sorcerer, p.Job);
        Assert.Equal(7000, p.TotalDamage);
        Assert.Equal(3500, p.Dps, precision: 2);
        Assert.Equal(100.0, p.DamageContribution, precision: 2);
        Assert.Equal(2, p.TotalHits);
        Assert.Equal(1, p.CritHits);
        Assert.Equal(1, p.BackHits);
        Assert.Equal(2, p.SkillBreakdown.Count);
        Assert.Equal(1000, p.SkillBreakdown[15010000].DotDamageAmount);
    }

    [Fact]
    public void CalculateDps_FiltersNpcAttackers()
    {
        var (store, calc) = CreateSut();
        store.SetNickname(10, "Lâmina", isConfirmedPlayer: true);
        store.SetEntityNpcId(500, 2300101);
        store.SetMobName(500, "Boss");

        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = 10, TargetId = 500, Damage = 3000, SkillCode = 11010000 });
        store.AppendDamageEvent(new DamageEvent { Timestamp = 2000, ActorId = 500, TargetId = 10, Damage = 9999, SkillCode = 90000001 });

        var snap = calc.CalculateDps();
        Assert.Single(snap.PlayerStats);
        Assert.True(snap.PlayerStats.ContainsKey(10));
    }

    [Fact]
    public void CalculateHealing_AggregatesDirectHealsInsideWindow()
    {
        var (store, calc) = CreateSut();
        store.SetNickname(20, "Prece", isConfirmedPlayer: true);

        store.AppendHealEvent(new DamageEvent { Timestamp = 1000, ActorId = 20, TargetId = 10, Damage = 5000, SkillCode = 17100000, IsHeal = true });
        store.AppendHealEvent(new DamageEvent { Timestamp = 3000, ActorId = 20, TargetId = 10, Damage = 5000, SkillCode = 17100000, IsHeal = true });
        store.AppendHealEvent(new DamageEvent { Timestamp = 9000, ActorId = 20, TargetId = 10, Damage = 9000, SkillCode = 17100000, IsHeal = true });

        var snap = calc.CalculateHealing(HealingFightWindow.For(false, 500, 1000, 4000));
        Assert.Single(snap.PlayerStats);
        Assert.Equal(10000, snap.PlayerStats[20].HealAmount);
        Assert.Equal(5000, snap.PlayerStats[20].Dps, precision: 2);
    }

    [Fact]
    public async Task SkillRepository_LoadsBundledCatalogAndResolvesSpecializationVariants()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? repoData = null;
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data");
            if (File.Exists(Path.Combine(candidate, "skills.json")))
            {
                repoData = candidate;
                break;
            }
            dir = dir.Parent;
        }

        Assert.NotNull(repoData);

        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = repoData });
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        await skills.ReloadAsync();

        Assert.True(skills.GetSkillCount() > 5000);
        Assert.Equal("Gale Arrow", skills.GetSkillName(14110000));
        Assert.Equal("Tempest Shot", skills.GetSkillName(14340000));
        Assert.Equal("Drill Dart", skills.GetSkillName(14050000));
        Assert.Equal("Snipe", skills.GetSkillName(14020000));
        Assert.Equal("Light of Regeneration", skills.GetSkillName(17090340));
        Assert.Equal("Debilitating Mark", skills.GetSkillName(17080230));
        Assert.Equal("Chain of Torment", skills.GetSkillName(17070240));

        var mobs = new JsonMobRepository(paths, loc, NullLogger<JsonMobRepository>.Instance);
        await mobs.ReloadAsync();
        Assert.Equal("Watcher Kaira", mobs.GetMobName(2600089));
        Assert.True(mobs.IsBoss(2600089));
        Assert.Equal("Training Scarecrow", mobs.GetMobName(2400032));

        var guides = new JsonBossGuideRepository(paths, NullLogger<JsonBossGuideRepository>.Instance);
        var ludra = guides.GetGuide(2301014);
        Assert.NotNull(ludra);
        Assert.Equal("Eternal Ludra", ludra!.Name);
        Assert.Contains(ludra.Mechanics, m => m.SkillCodes.Contains(1803200) && m.HpGatePercent == 90);
    }
}
