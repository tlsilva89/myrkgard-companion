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
        // Se CompanionOptions.DataDirectory ou MYRKGARD_DATA_DIR foi informado explicitamente, respeita mesmo que vazio (ex.: testes).
        if (!string.IsNullOrWhiteSpace(options.DataDirectory))
        {
            DataDirectory = options.DataDirectory;
            return;
        }

        var envDir = Environment.GetEnvironmentVariable("MYRKGARD_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(envDir) && Directory.Exists(envDir))
        {
            DataDirectory = envDir;
            return;
        }

        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "data"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "myrkgard-companion",
                "data"),
        };

        // Prefere um diretório que efetivamente contenha o catálogo (skills.json), evitando que uma pasta vazia ofusque a outra.
        DataDirectory = candidates.FirstOrDefault(p => File.Exists(Path.Combine(p, "skills.json")))
                        ?? candidates.FirstOrDefault(Directory.Exists)
                        ?? candidates[0];
    }

    public string DataDirectory { get; }

    public string Resolve(params string[] relativeParts) =>
        Path.Combine([DataDirectory, .. relativeParts]);
}
