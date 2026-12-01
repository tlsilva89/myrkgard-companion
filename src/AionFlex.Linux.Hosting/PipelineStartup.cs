using AionFlex.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.Hosting;

/// <summary>
/// Inicialização dos dados de jogo, como o App.OnStartup original (App.xaml.cs:230-538), que dispara
/// <c>ReloadAsync()</c> de cada repositório em segundo plano. Sem isso, nomes de skills e de mobs não resolvem
/// (o repositório devolve o código numérico).
///
/// Também fixa o diretório de trabalho na pasta do app: os repositórios originais usam caminhos RELATIVOS
/// ("data/skills.json"), e pelo menu/launcher o processo começa com cwd = $HOME.
/// </summary>
public static class PipelineStartup
{
    public static void UseAppDirectoryAsWorkingDirectory() =>
        Environment.CurrentDirectory = AppContext.BaseDirectory;

    /// <summary>Carrega os repositórios de dados. Seguro chamar uma vez por processo.</summary>
    public static async Task LoadGameDataAsync(IServiceProvider sp)
    {
        UseAppDirectoryAsWorkingDirectory();
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
        var started = DateTime.UtcNow;

        async Task Load(string what, Func<Task> reload)
        {
            try { await reload().ConfigureAwait(false); }
            catch (Exception ex) { log.LogError(ex, "Falha ao carregar {What}; usando códigos no lugar dos nomes", what); }
        }

        var skills = sp.GetRequiredService<ISkillRepository>();
        var mobs = sp.GetRequiredService<IMobRepository>();
        await Task.WhenAll(
            Load("skills", skills.ReloadAsync),
            Load("mobs", mobs.ReloadAsync)).ConfigureAwait(false);

        log.LogInformation("Dados de jogo carregados em {Ms} ms: {Skills} skills", (int)(DateTime.UtcNow - started).TotalMilliseconds,
            skills.GetSkillCount());
    }
}
