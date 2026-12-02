using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;

namespace MyrkgardCompanion.Application.Common;

public sealed class CompanionOptions
{
    /// <summary>Diretório de logs/diagnósticos (default: ~/.local/share/myrkgard-companion/logs).</summary>
    public string LogDirectory { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "myrkgard-companion",
        "logs");

    /// <summary>Diretório opcional de arquivos JSON de catálogo (skills, mobs, pets, guias).</summary>
    public string? DataDirectory { get; init; }

    /// <summary>Caminho do banco SQLite local (default: ~/.local/share/myrkgard-companion/myrkgard.db).</summary>
    public string DatabasePath { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "myrkgard-companion",
        "myrkgard.db");
}

public interface IBossGuideRepository
{
    BossGuideDefinition? GetGuide(int npcId);
}

public interface IPetCatalogRepository
{
    IReadOnlyList<PetInfo> GetAllPets();
    IReadOnlyList<PetSource> GetSources(int petId);
    IReadOnlyList<PetMapDefinition> GetMaps();
    int GetSoulsForNextLevel(int currentLevel);
    string? GetPetIconPath(int petId);
    void Reload();
}

public interface IKiskTimersClient : IDisposable
{
    DTOs.KiskTimers Latest(GameRegion region);
    void RefreshInBackground(GameRegion region);
    Task<DTOs.KiskTimers> GetAsync(GameRegion region, CancellationToken ct = default);
}
