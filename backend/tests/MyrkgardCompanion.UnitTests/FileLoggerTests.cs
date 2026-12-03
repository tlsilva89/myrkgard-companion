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
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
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
    public void RetencaoPadraoSaoSeteDias() =>
        Assert.Equal(TimeSpan.FromDays(7), FileLoggerExtensions.DefaultRetention);
}
