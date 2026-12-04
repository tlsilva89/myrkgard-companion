using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Application.Common;

/// <summary>Inicialização assíncrona dos repositórios de catálogo do jogo.</summary>
public static class GameDataBootstrap
{
    public static void UseAppDirectoryAsWorkingDirectory() =>
        Environment.CurrentDirectory = AppContext.BaseDirectory;

    public static async Task LoadGameDataAsync(IServiceProvider sp, CancellationToken ct = default)
    {
        UseAppDirectoryAsWorkingDirectory();
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
        var started = DateTime.UtcNow;

        async Task Load(string what, Func<CancellationToken, Task> reload)
        {
            try { await reload(ct).ConfigureAwait(false); }
            catch (Exception ex) { log.LogError(ex, "Falha ao carregar {What}; usando fallback interno", what); }
        }

        var skills = sp.GetRequiredService<ISkillRepository>();
        var mobs = sp.GetRequiredService<IMobRepository>();
        await Task.WhenAll(
            Load("skills", skills.ReloadAsync),
            Load("mobs", mobs.ReloadAsync)).ConfigureAwait(false);

        log.LogInformation("Dados de jogo carregados em {Ms} ms: {Skills} skills",
            (int)(DateTime.UtcNow - started).TotalMilliseconds, skills.GetSkillCount());
    }
}
