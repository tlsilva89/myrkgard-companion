using Microsoft.Extensions.Logging.Abstractions;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Infrastructure.Data;
using MyrkgardCompanion.Infrastructure.Localization;
using Xunit;

namespace MyrkgardCompanion.UnitTests;

/// <summary>
/// Escopo do medidor: contar só as lutas das quais o jogador participa. Sem isso o overlay somava
/// qualquer briga por perto — gente desconhecida com 15 de dano enquanto o jogador nem estava lutando.
/// </summary>
public sealed class MyFightsScopeTests
{
    private const int Eu = 100;
    private const int MinhaInvocacao = 101;
    private const int Estranho = 200;
    private const int MeuAlvo = 500;
    private const int AlvoAlheio = 900;

    private static (CombatDataStore Store, DpsCalculatorService Calc) CreateSut()
    {
        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()) });
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        var mobs = new JsonMobRepository(paths, loc, NullLogger<JsonMobRepository>.Instance);
        var store = new CombatDataStore();
        return (store, new DpsCalculatorService(store, skills, mobs));
    }

    private static void Cenario(CombatDataStore store)
    {
        store.SetNickname(Eu, "Elaenora", isConfirmedPlayer: true);
        store.SetNickname(Estranho, "PassanteQualquer", isConfirmedPlayer: true);
        store.RegisterSummon(MinhaInvocacao, Eu);

        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = Eu, TargetId = MeuAlvo, Damage = 4000, SkillCode = 15010000 });
        store.AppendDamageEvent(new DamageEvent { Timestamp = 2000, ActorId = MinhaInvocacao, TargetId = MeuAlvo, Damage = 1000, SkillCode = 15020000 });
        // Outro jogador bate no MESMO alvo: faz parte da minha luta, entra.
        store.AppendDamageEvent(new DamageEvent { Timestamp = 2500, ActorId = Estranho, TargetId = MeuAlvo, Damage = 500, SkillCode = 15030000 });
        // E uma briga alheia, em outro alvo: não é minha.
        store.AppendDamageEvent(new DamageEvent { Timestamp = 3000, ActorId = Estranho, TargetId = AlvoAlheio, Damage = 9999, SkillCode = 15030000 });
    }

    [Fact]
    public void ComEscopoLigado_SoContaOsAlvosEmQueEuBati()
    {
        var (store, calc) = CreateSut();
        Cenario(store);
        store.SetLocalPlayer(Eu, "Elaenora");

        Assert.Equal(new[] { MeuAlvo }, calc.GetKnownTargetIds());

        var snap = calc.CalculateDps();
        Assert.Equal(5000, snap.PlayerStats[Eu].TotalDamage);     // meu dano + o da invocação
        Assert.Equal(500, snap.PlayerStats[Estranho].TotalDamage); // ajudou no meu alvo
        Assert.DoesNotContain(snap.PlayerStats.Values, p => p.TotalDamage == 9999);
    }

    [Fact]
    public void SemSaberQuemEuSou_NaoFiltraNada()
    {
        var (store, calc) = CreateSut();
        Cenario(store);
        // Nenhum SetLocalPlayer: o jogo ainda não disse quem é o jogador (acontece se o app abrir no
        // meio da sessão). Esconder a luta do próprio jogador seria pior do que mostrar demais.
        Assert.Contains(AlvoAlheio, calc.GetKnownTargetIds());
        Assert.Equal(9999 + 500, calc.CalculateDps().PlayerStats[Estranho].TotalDamage);
    }

    [Fact]
    public void ComEscopoDesligado_VoltaAContarTudo()
    {
        var (store, calc) = CreateSut();
        Cenario(store);
        store.SetLocalPlayer(Eu, "Elaenora");
        calc.SetMyFightsOnly(false);

        Assert.Contains(AlvoAlheio, calc.GetKnownTargetIds());
    }

    [Fact]
    public void AlvoFixado_ContinuaValendoMesmoComEscopo()
    {
        var (store, calc) = CreateSut();
        Cenario(store);
        store.SetLocalPlayer(Eu, "Elaenora");

        // Travar num alvo é escolha explícita do usuário: o escopo não atrapalha.
        var snap = calc.CalculateDpsForTarget(AlvoAlheio);
        Assert.Equal(9999, snap.PlayerStats[Estranho].TotalDamage);
    }
}
