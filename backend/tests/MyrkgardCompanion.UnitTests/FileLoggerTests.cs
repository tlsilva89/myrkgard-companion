using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Infrastructure.Logging;
using Xunit;

namespace MyrkgardCompanion.UnitTests;

/// <summary>Log em arquivo: um por dia, apagando o que passou da retenção (7 dias no app).</summary>
public sealed class FileLoggerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "myrkgard-log-" + Guid.NewGuid());

    public void Dispose()
    {
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public void EscreveNoArquivoDoDia()
    {
        using (var provider = new FileLoggerProvider(_dir, TimeSpan.FromDays(7)))
        {
            provider.CreateLogger("MyrkgardCompanion.Infrastructure.Capture.PcapCaptureService")
                .LogInformation("Captura ativa em {Count} interface(s)", 2);
        }

        var arquivo = Path.Combine(_dir, $"myrkgard-{DateTime.Now:yyyy-MM-dd}.log");
        var conteudo = File.ReadAllText(arquivo);

        Assert.Contains("info", conteudo);
        Assert.Contains("PcapCaptureService", conteudo);          // categoria encurtada
        Assert.Contains("Captura ativa em 2 interface(s)", conteudo);
    }

    [Fact]
    public void AbaixoDoNivelMinimo_NaoEscreve()
    {
        using (var provider = new FileLoggerProvider(_dir, TimeSpan.FromDays(7), LogLevel.Warning))
        {
            provider.CreateLogger("x").LogInformation("não deve aparecer");
            provider.CreateLogger("x").LogWarning("deve aparecer");
        }

        var conteudo = File.ReadAllText(Directory.GetFiles(_dir).Single());
        Assert.DoesNotContain("não deve aparecer", conteudo);
        Assert.Contains("deve aparecer", conteudo);
    }

    [Fact]
    public void ApagaOsMaisVelhosQueARetencao()
    {
        Directory.CreateDirectory(_dir);
        var velho = Path.Combine(_dir, "myrkgard-2020-01-01.log");
        var recente = Path.Combine(_dir, "myrkgard-2020-01-02.log");
        File.WriteAllText(velho, "antigo");
        File.WriteAllText(recente, "recente");
        File.SetLastWriteTimeUtc(velho, DateTime.UtcNow.AddDays(-8));
        File.SetLastWriteTimeUtc(recente, DateTime.UtcNow.AddDays(-6));

        using var _ = new FileLoggerProvider(_dir, TimeSpan.FromDays(7));

        Assert.False(File.Exists(velho));
        Assert.True(File.Exists(recente));
    }

    [Fact]
    public void DiretorioInvalido_NaoDerruba()
    {
        var impossivel = Path.Combine(Path.GetTempPath(), "myrkgard-log-test", "\0invalido");
        using var provider = new FileLoggerProvider(impossivel, TimeSpan.FromDays(7));

        provider.CreateLogger("x").LogError("isto não pode lançar");   // só não pode explodir
    }

    [Fact]
    public void ViradaDeDia_AbreArquivoNovoEExpiraOsVelhos()
    {
        var agora = new DateTime(2026, 12, 3, 23, 59, 50);
        var velho = Path.Combine(_dir, "myrkgard-2026-11-26.log");

        // No Windows, File.ReadAllText abre com FileShare.Read (rejeita writers abertos);
        // encerrar o provider antes de ler o arquivo garante comportamento idêntico em Linux e Windows.
        using (var provider = new FileLoggerProvider(_dir, TimeSpan.FromDays(7), clock: () => agora))
        {
            var log = provider.CreateLogger("x");

            log.LogInformation("véspera");

            // Passa da meia-noite: a próxima linha tem de ir para o arquivo do dia seguinte...
            agora = new DateTime(2026, 12, 4, 0, 0, 10);
            // ...e o arquivo de 8 dias atrás tem de sumir nessa virada.
            File.WriteAllText(velho, "antigo");
            File.SetLastWriteTimeUtc(velho, agora.ToUniversalTime().AddDays(-8));

            log.LogInformation("madrugada");
        }

        Assert.Contains("véspera", File.ReadAllText(Path.Combine(_dir, "myrkgard-2026-12-03.log")));
        Assert.Contains("madrugada", File.ReadAllText(Path.Combine(_dir, "myrkgard-2026-12-04.log")));
        Assert.False(File.Exists(velho));
    }

    [Fact]
    public void ArquivoGrandeDemais_ContinuaNoSeguinte()
    {
        var dia = new DateTime(2026, 12, 3, 10, 0, 0);
        using (var provider = new FileLoggerProvider(_dir, TimeSpan.FromDays(7), clock: () => dia, maxFileBytes: 400))
        {
            var log = provider.CreateLogger("Categoria");
            for (var i = 0; i < 40; i++) log.LogInformation("linha {N} com algum conteúdo para encher", i);
        }

        // Um provedor novo no mesmo dia encontra o arquivo cheio e segue no -2.
        using (var provider = new FileLoggerProvider(_dir, TimeSpan.FromDays(7), clock: () => dia, maxFileBytes: 400))
            provider.CreateLogger("Categoria").LogInformation("depois da rotação");

        Assert.True(File.Exists(Path.Combine(_dir, "myrkgard-2026-12-03.log")));
        Assert.Contains("depois da rotação", File.ReadAllText(Path.Combine(_dir, "myrkgard-2026-12-03-2.log")));
    }

    [Fact]
    public void RetencaoPadraoSaoSeteDias() =>
        Assert.Equal(TimeSpan.FromDays(7), FileLoggerExtensions.DefaultRetention);
}
