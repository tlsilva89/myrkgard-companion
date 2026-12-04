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
using MyrkgardCompanion.Infrastructure.Protocol.Decoders;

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

        // Captura e protocolo próprio (AION 2 TCP 13328 + túneis)
        services.AddSingleton<GameLatencyEstimator>();
        services.AddSingleton<IPacketCaptureService, PcapCaptureService>();
        services.AddSingleton<IPacketRecordDecoder, DamageRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, DotRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, SkillCastRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, BatchContainerDecoder>();
        services.AddSingleton<IPacketRecordDecoder, NicknameRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, LocalPlayerRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, EnterMapRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, AbnormalPositionRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, PartyInfoRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyMemberRecordDecoder(0x0D92));
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyMemberRecordDecoder(0x2292));
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyMemberStatusRecordDecoder(0x1C92));
        services.AddSingleton<IPacketRecordDecoder, PartyLeaderRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyLeaveResultRecordDecoder(0x1392));
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyLeaveRecordDecoder(0x1992));
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyLeaveRecordDecoder(0x1F92));
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyLeaveRecordDecoder(0x1F93));
        services.AddSingleton<IPacketRecordDecoder, ForceInfoRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder>(_ => new ForceMemberRecordDecoder(0x0A96, hasLeadingPartyKey: true));
        services.AddSingleton<IPacketRecordDecoder>(_ => new ForceMemberRecordDecoder(0x1B96, hasLeadingPartyKey: false));
        services.AddSingleton<IPacketRecordDecoder>(_ => new ForcePartiesRecordDecoder(0x1D96, isList: false));
        services.AddSingleton<IPacketRecordDecoder>(_ => new ForcePartiesRecordDecoder(0x1E96, isList: true));
        services.AddSingleton<IPacketRecordDecoder, ForceRemoveMemberRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyMemberStatusRecordDecoder(0x2C96));
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyLeaveResultRecordDecoder(0x0C96));
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyLeaveRecordDecoder(0x1A96));
        services.AddSingleton<IPacketRecordDecoder>(_ => new PartyLeaveRecordDecoder(0x2E96));
        services.AddSingleton<IPacketRecordDecoder, DungeonRoomInfoRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, DungeonRoomAddMemberRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, DungeonRoomReadyResultRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, DungeonRoomReadyRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, DungeonRoomLeaveResultRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, DungeonRoomKickoutRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder>(_ => new CharMoveRecordDecoder(0x1A37));
        services.AddSingleton<IPacketRecordDecoder>(_ => new CharMoveRecordDecoder(0x1B37));
        services.AddSingleton<IPacketRecordDecoder>(_ => new CharMoveRecordDecoder(0x1C37));
        services.AddSingleton<IPacketRecordDecoder>(_ => new PlayerInfoRecordDecoder(0x4436));
        services.AddSingleton<IPacketRecordDecoder>(_ => new CharAppearRecordDecoder(0x4536));
        services.AddSingleton<IPacketRecordDecoder>(_ => new NpcSpawnRecordDecoder(0x4036));
        services.AddSingleton<IPacketRecordDecoder>(_ => new NpcSpawnRecordDecoder(0x4136));
        services.AddSingleton<IPacketRecordDecoder, EntityRemovalRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, SummonSpawnRecordDecoder>();
        services.AddSingleton<IPacketRecordDecoder, HpUpdateRecordDecoder>();
        services.AddSingleton<Aion2PacketParser>();
        services.AddSingleton<IPacketParser>(sp => sp.GetRequiredService<Aion2PacketParser>());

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
        services.AddSingleton<PlayerLocationService>();
        services.AddSingleton<PartyService>();
        services.AddSingleton<DemoCombatSource>();

        // Integração externa (Myrkgard-Aion2 Worker → kisk.app)
        services.AddSingleton<IKiskTimersClient, KiskTimersService>();

        return services;
    }
}
