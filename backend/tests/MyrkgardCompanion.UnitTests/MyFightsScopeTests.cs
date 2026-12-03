using Microsoft.Extensions.Logging.Abstractions;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.ValueObjects;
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

/// <summary>
/// Identidade guardada entre execuções: sem ela, reabrir o app no meio da sessão deixa o medidor sem
/// saber quem é o jogador (o jogo só conta isso no login e na troca de mapa).
/// </summary>
public sealed class LocalIdentityStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "myrkgard-identity-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void GuardaERecupera()
    {
        new LocalIdentityStore(_dir).Save(1587, "Elaenora");

        var lido = new LocalIdentityStore(_dir).Load();

        Assert.NotNull(lido);
        Assert.Equal(1587, lido!.EntityId);
        Assert.Equal("Elaenora", lido.Nickname);
    }

    [Fact]
    public void IdentidadeVelha_EDescartada()
    {
        Directory.CreateDirectory(_dir);
        var antiga = DateTimeOffset.UtcNow - LocalIdentityStore.MaxAge - TimeSpan.FromMinutes(1);
        File.WriteAllText(Path.Combine(_dir, "identity.json"),
            $"{{\"EntityId\":1587,\"Nickname\":\"Elaenora\",\"SeenAt\":\"{antiga:O}\"}}");

        Assert.Null(new LocalIdentityStore(_dir).Load());
    }

    [Fact]
    public void ArquivoCorrompido_NaoDerruba()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "identity.json"), "{ isso não é json");

        Assert.Null(new LocalIdentityStore(_dir).Load());
    }
}

/// <summary>
/// Linhas "#1234": entidades que batem no mesmo alvo mas que o jogo nunca confirmou como jogador
/// (invocação alheia, NPC aliado, jogador de quem a identidade não chegou). O app oficial não as mostra.
/// </summary>
public sealed class ConfirmedPlayersOnlyTests
{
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
        store.SetLocalPlayer(100, "Elaenora");
        store.SetNickname(200, "Chanteler", isConfirmedPlayer: true);
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = 100, TargetId = 500, Damage = 3000, SkillCode = 15010000 });
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1500, ActorId = 200, TargetId = 500, Damage = 2000, SkillCode = 15010000 });
        // Entidade sem identidade nenhuma batendo no mesmo alvo: é o "#26746" dos prints.
        store.AppendDamageEvent(new DamageEvent { Timestamp = 2000, ActorId = 26746, TargetId = 500, Damage = 719, SkillCode = 15010000 });
    }

    [Fact]
    public void PorPadrao_DesconhecidoNaoViraLinha()
    {
        var (store, calc) = CreateSut();
        Cenario(store);

        var snap = calc.CalculateDps();

        Assert.Equal(new[] { 100, 200 }, snap.PlayerStats.Keys.OrderBy(k => k).ToArray());
        Assert.DoesNotContain(26746, snap.PlayerStats.Keys);
    }

    [Fact]
    public void Desligado_VoltaAMostrarODesconhecido()
    {
        var (store, calc) = CreateSut();
        Cenario(store);
        calc.SetConfirmedPlayersOnly(false);

        Assert.Contains(26746, calc.CalculateDps().PlayerStats.Keys);
    }

    [Fact]
    public void OProprioJogador_EntraMesmoSemConfirmacao()
    {
        var (store, calc) = CreateSut();
        store.SetLocalPlayer(100);   // sem apelido: identidade recuperada de uma execução anterior
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = 100, TargetId = 500, Damage = 3000, SkillCode = 15010000 });

        Assert.Contains(100, calc.CalculateDps().PlayerStats.Keys);
    }
}

/// <summary>
/// Sem identidade do jogador, ser exigente esvaziaria o medidor — e no modo sob demanda o overlay
/// nunca apareceria. Nesse estado o filtro afrouxa de propósito.
/// </summary>
public sealed class SemIdentidadeTests
{
    [Fact]
    public void IdentidadeDefasada_MasComJogadoresNomeados_NaoMostraDesconhecido()
    {
        // Caso do print: o id guardado é de outro mapa (não aparece batendo), e na luta há gente
        // identificada junto com entidades sem nome. Antes, perder a confiança na identidade soltava
        // os dois filtros e as linhas "#34935" voltavam.
        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()) });
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        var mobs = new JsonMobRepository(paths, loc, NullLogger<JsonMobRepository>.Instance);
        var store = new CombatDataStore();
        var calc = new DpsCalculatorService(store, skills, mobs);

        store.SetLocalPlayer(99999, "EuDeOutroMapa");            // id que não bate em nada
        store.SetNickname(300, "Clery", isConfirmedPlayer: true);
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = 300, TargetId = 700, Damage = 20000, SkillCode = 15010000 });
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1100, ActorId = 34935, TargetId = 700, Damage = 698, SkillCode = 15010000 });

        var snap = calc.CalculateDps();

        Assert.Contains(300, snap.PlayerStats.Keys);
        Assert.DoesNotContain(34935, snap.PlayerStats.Keys);
    }

    [Fact]
    public void SemSaberQuemEuSou_DesconhecidoAindaAparece()
    {
        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()) });
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        var mobs = new JsonMobRepository(paths, loc, NullLogger<JsonMobRepository>.Instance);
        var store = new CombatDataStore();
        var calc = new DpsCalculatorService(store, skills, mobs);

        // Nenhum SetLocalPlayer: o app abriu no meio da sessão.
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = 26746, TargetId = 500, Damage = 719, SkillCode = 15010000 });

        var snap = calc.CalculateDps();
        Assert.Contains(26746, snap.PlayerStats.Keys);
    }
}

/// <summary>
/// O id de entidade do jogador muda a cada mapa. Um id que ficou para trás não pode esvaziar o medidor
/// no meio da luta (medidor vazio, no modo sob demanda, esconde o overlay) — mas jogador parado deve
/// mesmo dar medidor vazio. O que separa os dois casos é o id aparecer, ou não, em algum evento.
/// </summary>
public sealed class IdentidadeVelhaTests
{
    private static (CombatDataStore Store, DpsCalculatorService Calc) CreateSut()
    {
        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()) });
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        var mobs = new JsonMobRepository(paths, loc, NullLogger<JsonMobRepository>.Instance);
        var store = new CombatDataStore();
        return (store, new DpsCalculatorService(store, skills, mobs));
    }

    [Fact]
    public void IdQueNaoApareceEmLugarNenhum_NaoFiltra()
    {
        var (store, calc) = CreateSut();
        calc.SetConfirmedPlayersOnly(false);
        store.SetLocalPlayer(1092, "Syanna");            // id do mapa anterior, já morto
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = 7777, TargetId = 500, Damage = 5000, SkillCode = 15010000 });

        Assert.Contains(7777, calc.CalculateDps().PlayerStats.Keys);
    }

    [Fact]
    public void SemLutaMinhaNoRegistro_NaoFiltra()
    {
        var (store, calc) = CreateSut();
        calc.SetConfirmedPlayersOnly(false);
        store.SetLocalPlayer(1774, "Nittra");
        // Caso real: o id guardado ficou para trás na troca de mapa e ainda aparece como alvo de alguém.
        // Antes isso bastava para o filtro continuar valendo, e o medidor ficava vazio durante a luta.
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = 600, TargetId = 1774, Damage = 300, SkillCode = 15010000 });
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1100, ActorId = 1265, TargetId = 22100, Damage = 2847, SkillCode = 15010000 });

        Assert.Contains(1265, calc.CalculateDps().PlayerStats.Keys);
    }

    [Fact]
    public void EuLutando_SoAMinhaLuta()
    {
        var (store, calc) = CreateSut();
        calc.SetConfirmedPlayersOnly(false);
        store.SetLocalPlayer(1092, "Syanna");
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = 1092, TargetId = 500, Damage = 4000, SkillCode = 15010000 });
        store.AppendDamageEvent(new DamageEvent { Timestamp = 1100, ActorId = 7777, TargetId = 900, Damage = 5000, SkillCode = 15010000 });

        Assert.Equal(new[] { 500 }, calc.GetKnownTargetIds());
        Assert.DoesNotContain(7777, calc.CalculateDps().PlayerStats.Keys);
    }
}

/// <summary>Medidor de cura: mesmas regras do dano, inclusive a segunda passada contra tela vazia.</summary>
public sealed class CuraTests
{
    private static (CombatDataStore Store, DpsCalculatorService Calc) CreateSut()
    {
        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()) });
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        var mobs = new JsonMobRepository(paths, loc, NullLogger<JsonMobRepository>.Instance);
        var store = new CombatDataStore();
        return (store, new DpsCalculatorService(store, skills, mobs));
    }

    [Fact]
    public void SomaCuraPorJogadorIdentificado()
    {
        var (store, calc) = CreateSut();
        store.SetNickname(300, "Clery", isConfirmedPlayer: true);
        store.AppendHealEvent(new DamageEvent { Timestamp = 1000, ActorId = 300, TargetId = 400, Damage = 5000, SkillCode = 15010000, IsHeal = true });
        store.AppendHealEvent(new DamageEvent { Timestamp = 3000, ActorId = 300, TargetId = 400, Damage = 3000, SkillCode = 15010000, IsHeal = true });
        store.AppendHealEvent(new DamageEvent { Timestamp = 3500, ActorId = 34935, TargetId = 400, Damage = 90, SkillCode = 15010000, IsHeal = true });

        var snap = calc.CalculateHealing(HealingFightWindow.Unbounded);

        Assert.Equal(8000, snap.PlayerStats[300].HealAmount);
        Assert.DoesNotContain(34935, snap.PlayerStats.Keys);   // sem nome não vira linha
    }

    [Fact]
    public void SoCuradorDesconhecido_AindaApareceEmVezDeTelaVazia()
    {
        var (store, calc) = CreateSut();
        store.AppendHealEvent(new DamageEvent { Timestamp = 1000, ActorId = 34935, TargetId = 400, Damage = 90, SkillCode = 15010000, IsHeal = true });

        Assert.Contains(34935, calc.CalculateHealing(HealingFightWindow.Unbounded).PlayerStats.Keys);
    }
}
