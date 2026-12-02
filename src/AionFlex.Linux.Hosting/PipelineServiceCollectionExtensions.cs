using AionFlex.Application.Data;
using AionFlex.Application.DpsCalculation;
using AionFlex.Application.HpTracking;
using AionFlex.Application.Mobs;
using AionFlex.Application.RiftScheduler;
using AionFlex.Application.Skills;
using AionFlex.Core.Interfaces;
using AionFlex.Core.Network;
using AionFlex.Infrastructure.Localization;
using AionFlex.Infrastructure.PacketCapture;
using AionFlex.Infrastructure.PacketParsing;
using AionFlex.Infrastructure.PacketParsing.Diagnostics;
using AionFlex.Infrastructure.PacketParsing.Dps;
using AionFlex.Infrastructure.PacketParsing.Features.Daevanion;
using AionFlex.Infrastructure.PacketParsing.Features.Gear;
using AionFlex.Infrastructure.PacketParsing.Features.Genus;
using AionFlex.Infrastructure.PacketParsing.Features.Pet;
using AionFlex.Infrastructure.PacketParsing.Features.PlayerStats;
using AionFlex.Infrastructure.PacketParsing.Features.Titles;
using AionFlex.Infrastructure.PacketParsing.Features.Wing;
using AionFlex.Linux.Hosting.Licensing;
using AionFlex.Linux.Platform.Capture;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.Hosting;

public sealed class PipelineOptions
{
    /// <summary>Usa o NpcapCaptureService original (abre todos os devices libpcap). Só para comparação.</summary>
    public bool UseOriginalCapture { get; init; }

    /// <summary>Diretório de logs/dumps (default: ~/.local/share/aionflex-linux/logs).</summary>
    public string LogDirectory { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aionflex-linux", "logs");
}

public static class PipelineServiceCollectionExtensions
{
    /// <summary>
    /// Registra o subconjunto captura → parsing → DPS do App.ConfigureServices original
    /// (App.xaml.cs:920-959), trocando apenas IPacketCaptureService pela implementação Linux.
    /// O host registra o logging.
    /// </summary>
    public static IServiceCollection AddAionFlexPipeline(this IServiceCollection services, PipelineOptions? options = null)
    {
        options ??= new PipelineOptions();
        Directory.CreateDirectory(options.LogDirectory);

        services.AddSingleton(options);
        services.AddSingleton<IDataRepository, DataRepository>();
        // Idioma de skills/mobs: os repositórios recebem um provedor, como no App.ConfigureServices original (:921-944)
        services.AddSingleton<LocalizationService>();
        services.AddSingleton<ISkillRepository>(sp =>
        {
            var loc = sp.GetRequiredService<LocalizationService>();
            return new SkillRepository(sp.GetRequiredService<ILogger<SkillRepository>>(), () => loc.CurrentLanguage);
        });
        services.AddSingleton<IMobRepository>(sp =>
        {
            var loc = sp.GetRequiredService<LocalizationService>();
            return new MobRepository(sp.GetRequiredService<ILogger<MobRepository>>(), () => loc.CurrentLanguage);
        });
        services.AddSingleton<GameLatencyEstimator>();

        if (options.UseOriginalCapture)
            services.AddSingleton<IPacketCaptureService, NpcapCaptureService>();
        else
            services.AddSingleton<IPacketCaptureService, LinuxPcapCaptureService>();

        services.AddSingleton(sp => new ProtocolHealthMonitor(sp.GetRequiredService<ILogger<ProtocolHealthMonitor>>()));
        services.AddSingleton(sp => new RejectedRecordDump(options.LogDirectory, sp.GetRequiredService<ILogger<RejectedRecordDump>>(), saveFiles: false));
        services.AddSingleton<IDpsPacketParser, DpsPacketParser>();
        services.AddSingleton<IPlayerStatsPacketParser, PlayerStatsPacketParser>();
        services.AddSingleton<IPetPacketParser, PetPacketParser>();
        services.AddSingleton<IGenusPacketParser, GenusPacketParser>();
        services.AddSingleton<IWingPacketParser, WingPacketParser>();
        services.AddSingleton<IGearPacketParser, GearPacketParser>();
        services.AddSingleton<IDaevanionPacketParser, DaevanionPacketParser>();
        services.AddSingleton<ITitlesPacketParser, TitlesPacketParser>();
        services.AddSingleton<IPacketParser, PacketParserFacade>();
        services.AddSingleton<IDpsCalculator, DpsCalculator>();
        services.AddSingleton<HpTracker>();
        services.AddSingleton<ISkillIconService, SkillIconService>();
        // Plano gratuito até o entitlement real estar ligado (ADR-004 / B-045)
        services.AddSingleton<IFeatureGate, FreeTierFeatureGate>();

        // Vida de entidades: compartilhado entre ingestão e encontro de chefe (precisa ser a MESMA instância)
        services.AddSingleton(sp => new EntityLifeRebaser(
            sp.GetRequiredService<ILogger<EntityLifeRebaser>>(),
            sp.GetRequiredService<IDataRepository>(),
            sp.GetRequiredService<HpTracker>(),
            sp.GetRequiredService<IPacketParser>().ResetEntityLife));

        // Eventos e timers (Lote 3): agenda de rifts/cerco/Abismo/chefes. knownSpawnTimes = null por ora
        // (timers dinâmicos de chefe de campo ficam para depois).
        services.AddSingleton<IEventScheduleRepository, EventScheduleRepository>();
        services.AddSingleton<IEventSchedulerService>(sp =>
            new EventSchedulerService(sp.GetRequiredService<IEventScheduleRepository>()));

        services.AddSingleton<CombatIngestionService>();
        services.AddSingleton<BossEncounterService>();
        services.AddSingleton<EventsService>();
        services.AddSingleton<KiskTimersService>();
        services.AddSingleton<PetsService>();
        services.AddSingleton<DemoCombatSource>();
        return services;
    }
}
