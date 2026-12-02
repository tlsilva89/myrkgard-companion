using Microsoft.Extensions.DependencyInjection;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Infrastructure.Capture;
using MyrkgardCompanion.Infrastructure.Data;
using MyrkgardCompanion.Infrastructure.External;
using MyrkgardCompanion.Infrastructure.Localization;
using MyrkgardCompanion.Infrastructure.Persistence;
using MyrkgardCompanion.Infrastructure.Protocol;

namespace MyrkgardCompanion.Infrastructure;

/// <summary>Composição completa de DI do backend próprio do Myrkgard Companion.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddMyrkgardBackend(this IServiceCollection services, CompanionOptions? options = null)
    {
        options ??= new CompanionOptions();
        Directory.CreateDirectory(options.LogDirectory);

        services.AddSingleton(options);
        services.AddSingleton<GameDataPathResolver>();
        services.AddSingleton<ILocalizationService, LocalizationService>();

        // Persistência local (SQLite)
        services.AddSingleton<SqliteCompanionDatabase>();
        services.AddSingleton<IFightHistoryRepository, SqliteFightHistoryRepository>();
        services.AddSingleton<ITrainingRepository, SqliteTrainingRepository>();

        // Repositórios de catálogo
        services.AddSingleton<ISkillRepository, JsonSkillRepository>();
        services.AddSingleton<IMobRepository, JsonMobRepository>();
        services.AddSingleton<IBossGuideRepository, JsonBossGuideRepository>();
        services.AddSingleton<IPetCatalogRepository, JsonPetCatalogRepository>();
        services.AddSingleton<ISkillIconService, SkillIconService>();
        services.AddSingleton<IEventSchedulerService, JsonEventSchedulerService>();

        // Captura e protocolo próprio
        services.AddSingleton<GameLatencyEstimator>();
        services.AddSingleton<IPacketCaptureService, LinuxPcapCaptureService>();
        services.AddSingleton<IPacketParser, Aion2PacketParser>();

        // Estado e serviços de aplicação
        services.AddSingleton<ICombatDataStore, CombatDataStore>();
        services.AddSingleton<IDpsCalculator, DpsCalculatorService>();
        services.AddSingleton<HpTrackerService>();
        services.AddSingleton<CombatIngestionService>();
        services.AddSingleton<DeathRecapService>();
        services.AddSingleton<CombatSessionManager>();
        services.AddSingleton<TrainingSessionService>();
        services.AddSingleton<BossEncounterService>();
        services.AddSingleton<EventsService>();
        services.AddSingleton<PetsService>();
        services.AddSingleton<DemoCombatSource>();

        // Integração externa (Myrkgard-Aion2 Worker → kisk.app)
        services.AddSingleton<IKiskTimersClient, KiskTimersService>();

        return services;
    }
}
