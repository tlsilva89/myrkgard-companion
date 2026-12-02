using MyrkgardCompanion.Application.Common;

namespace MyrkgardCompanion.Infrastructure.Data;

/// <summary>
/// Resolve onde estão os arquivos JSON opcionais de catálogo (skills, mobs, pets, guias).
/// Ordem de busca: CompanionOptions.DataDirectory → MYRKGARD_DATA_DIR → <AppBase>/data →
/// ~/.local/share/myrkgard-companion/data.
/// </summary>
public sealed class GameDataPathResolver
{
    public GameDataPathResolver(CompanionOptions options)
    {
        var candidates = new List<string?>
        {
            options.DataDirectory,
            Environment.GetEnvironmentVariable("MYRKGARD_DATA_DIR"),
            Path.Combine(AppContext.BaseDirectory, "data"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "myrkgard-companion",
                "data"),
        };

        DataDirectory = candidates.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                        ?? Path.Combine(AppContext.BaseDirectory, "data");
    }

    public string DataDirectory { get; }

    public string Resolve(params string[] relativeParts) =>
        Path.Combine([DataDirectory, .. relativeParts]);
}
