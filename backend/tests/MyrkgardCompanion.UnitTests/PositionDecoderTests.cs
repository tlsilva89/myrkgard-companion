using System.Buffers.Binary;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Domain.ValueObjects;
using MyrkgardCompanion.Infrastructure.Protocol;
using MyrkgardCompanion.Infrastructure.Protocol.Decoders;
using Xunit;

namespace MyrkgardCompanion.UnitTests;

/// <summary>
/// Posição do jogador no mapa de pets e apelidos vindos do CharAppear_NT. Os corpos de pacote abaixo
/// são bytes reais gravados do AION 2
/// (`--record`), descritos em achados/05 §posição e achados/11.
/// </summary>
public sealed class PositionDecoderTests
{
    private static byte[] Hex(string s) =>
        s.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(b => Convert.ToByte(b, 16)).ToArray();

    [Fact]
    public void EnterMap_LeMapaEPosicaoDeChegada()
    {
        // [int32 ticket=1][int32 mapId=1110][int64 gameTime][float X][float Y][float Z]
        var body = new byte[28];
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(0, 4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4, 4), 1110);
        BinaryPrimitives.WriteInt64LittleEndian(body.AsSpan(8, 8), 1_700_000_000);
        BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(16, 4), -88440f);
        BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(20, 4), -124451f);
        BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(24, 4), 34146f);

        var sink = new CollectingSink();
        new EnterMapRecordDecoder().Decode(body, 0, sink);

        var e = Assert.Single(sink.Maps);
        Assert.Equal(1110, e.MapId);
        Assert.Equal(-88440f, e.X);
        Assert.Equal(-124451f, e.Y);
        Assert.Equal(34146f, e.Z);
    }

    [Fact]
    public void AbnormalAdd_ComRangeBase_DaAPosicaoDeQuemLancou()
    {
        // Captura real: efeito aplicado pela própria jogadora (entidade 10887), flags 0x11
        // (casterKey + rangeBase), com a posição de lançamento nos 12 bytes finais.
        var body = Hex("87-55-01-11-01-EB-2E-00-00-FF-FF-FF-FF-FF-FF-FF-FF-80-75-D5-2A-BB-03-00-00-" +
                       "87-55-01-00-CF-BB-AC-C7-72-11-F3-C7-00-62-05-47");

        var sink = new CollectingSink();
        new AbnormalPositionRecordDecoder().Decode(body, 0, sink);

        var e = Assert.Single(sink.Positions);
        Assert.Equal(10887, e.EntityId);
        Assert.Equal(-88440f, e.X, 0.5f);
        Assert.Equal(-124451f, e.Y, 0.5f);
        Assert.Equal(34146f, e.Z, 0.5f);
    }

    [Fact]
    public void CharMoveUpdateSnapshot_DaAPosicaoDaEntidade()
    {
        // Captura real: CharMoveUpdateSnapshot_NT da entidade 18696, flags 0x04 (sem isRunning).
        var body = Hex("88-92-01-04-55-16-B1-C7-88-8C-01-C8-00-F8-05-47-C8-A5-C8-A5-01");

        var sink = new CollectingSink();
        new CharMoveRecordDecoder(0x1C37).Decode(body, 0, sink);

        var e = Assert.Single(sink.Positions);
        Assert.Equal(18696, e.EntityId);
        Assert.Equal(-90669f, e.X, 1f);
        Assert.Equal(-132658f, e.Y, 1f);
        Assert.Equal(34296f, e.Z, 1f);
    }

    [Fact]
    public void CoordenadaAbsurda_EDescartada()
    {
        var body = new byte[28];
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4, 4), 1110);
        BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(16, 4), float.NaN);

        var sink = new CollectingSink();
        new EnterMapRecordDecoder().Decode(body, 0, sink);

        Assert.Empty(sink.Maps);
    }

    [Theory]
    // Pacotes reais: [varint key][uint32 flags][byte descFlags=0x07][varint tam][UTF-8][int32 classe]
    [InlineData("E1-11-03-20-A0-03-07-07-4E-6F-48-65-61-6C-73-20-00-00-00", 2273, "NoHeals")]
    [InlineData("FF-4A-07-30-A0-01-07-05-44-61-72-6B-69-0F-00-00-00", 9599, "Darki")]
    [InlineData("AF-43-03-20-A0-01-07-06-49-61-6F-6D-61-69-1F-00-00-00", 8623, "Iaomai")]
    public void CharAppear_LeOApelidoDoPersonagem(string hex, int entityId, string nickname)
    {
        var sink = new CollectingSink();
        new CharAppearRecordDecoder(0x4536).Decode(Hex(hex), 0, sink);

        var e = Assert.Single(sink.Nicknames);
        Assert.Equal(entityId, e.PlayerId);
        Assert.Equal(nickname, e.Nickname);
        Assert.True(e.IsConfirmedPlayer);
    }

    [Fact]
    public void CharAppear_SemApelido_NaoInventaNome()
    {
        // descFlags sem o bit 1: personagem anônimo, a mensagem não traz apelido nenhum.
        var sink = new CollectingSink();
        new CharAppearRecordDecoder(0x4536).Decode(Hex("E1-11-03-20-A0-03-06-20-00-00-00"), 0, sink);

        Assert.Empty(sink.Nicknames);
    }

    internal sealed class CollectingSink : IPacketEventSink
    {
        public List<MapEnteredEvent> Maps { get; } = new();
        public List<EntityPositionEvent> Positions { get; } = new();
        public List<NicknameDiscoveredEvent> Nicknames { get; } = new();

        public void EmitMapEntered(MapEnteredEvent e) => Maps.Add(e);
        public void EmitEntityPosition(EntityPositionEvent e) => Positions.Add(e);
        public List<PartyRosterEvent> Rosters { get; } = new();
        public void EmitPartyRoster(PartyRosterEvent e) => Rosters.Add(e);

        public void EmitDamage(MyrkgardCompanion.Domain.Entities.DamageEvent e) { }
        public void EmitNickname(NicknameDiscoveredEvent e) => Nicknames.Add(e);
        public void EmitLocalPlayer(LocalPlayerDiscoveredEvent e) { }
        public void EmitMobName(MobNameDiscoveredEvent e) { }
        public void EmitNpcTemplate(NpcTemplateDiscoveredEvent e) { }
        public void EmitSummonDetected(SummonDetectedEvent e) { }
        public void EmitSummonAppeared(SummonAppearedEvent e) { }
        public void EmitNpcAppeared(NpcAppearedEvent e) { }
        public void EmitEntityRemoved(EntityRemovedEvent e) { }
        public void EmitHpUpdate(HpUpdateEvent e) { }
        public void EmitBossSkillCast(BossSkillCastEvent e) { }
        public void EmitBossEnrage(BossEnrageEvent e) { }
        public void EmitServerClock(ServerClockEvent e) { }
        public void EmitPetCollection(PetCollectionEvent e) { }
        public void EmitPetSoulsGained(PetSoulsGainedEvent e) { }
        public void EmitPetLeveledUp(PetLeveledUpEvent e) { }
        public void DispatchEmbeddedRecord(ReadOnlySpan<byte> rawRecord, long timestampMs) { }
    }
}

/// <summary>
/// Fenda Espaço-Temporal: o evento dura 1 h, mas o portal de entrada fecha em 10 min — o aviso tem de
/// contar até o fechamento do portal, não até o fim do evento (dados conferidos com a agenda do QuestLog:
/// `spacetime-rift: times a cada 180 min desde 02:00, durationMinutes 60, entryMinutes 10`).
/// </summary>
public sealed class RiftWindowTests
{
    private static RiftOccurrence Rift(double minutosDesdeAAbertura)
    {
        var start = DateTime.Now.AddMinutes(-minutosDesdeAAbertura);
        return new RiftOccurrence(start, start.AddMinutes(60), start.AddMinutes(10));
    }

    [Fact]
    public void PortalAberto_ContaAteOFechamentoDoPortal()
    {
        var rift = Rift(minutosDesdeAAbertura: 3);

        Assert.True(rift.IsEntryOpen);
        Assert.True(rift.IsActive);
        Assert.InRange(rift.TimeUntilEntryClose.TotalMinutes, 6.5, 7.0);
    }

    [Fact]
    public void PortalFechado_EventoAindaRodando_NaoDaMaisParaEntrar()
    {
        var rift = Rift(minutosDesdeAAbertura: 25);

        Assert.False(rift.IsEntryOpen);
        Assert.True(rift.IsActive);                       // o evento continua
        Assert.Equal(TimeSpan.Zero, rift.TimeUntilEntryClose);
    }

    [Fact]
    public void AntesDeAbrir_NadaDeJanelaDeEntrada()
    {
        var start = DateTime.Now.AddMinutes(4);
        var rift = new RiftOccurrence(start, start.AddMinutes(60), start.AddMinutes(10));

        Assert.False(rift.IsEntryOpen);
        Assert.False(rift.IsActive);
        Assert.InRange(rift.TimeUntilStart.TotalMinutes, 3.5, 4.0);
    }
}

/// <summary>
/// Grupo: a única fonte de CP (poder de combate) e GS (nível de equipamento) dos companheiros.
/// Layout do membro em achados/05; o corpo abaixo é montado campo a campo conforme ele.
/// </summary>
public sealed class PartyDecoderTests
{
    private static byte[] Membro(int key, string nick, int level, int gs, long cp)
    {
        var b = new List<byte>();
        void Varint(long v) { while (v >= 0x80) { b.Add((byte)(v | 0x80)); v >>= 7; } b.Add((byte)v); }
        void I32(int v) => b.AddRange(BitConverter.GetBytes(v));
        void I64(long v) => b.AddRange(BitConverter.GetBytes(v));
        void F32(float v) => b.AddRange(BitConverter.GetBytes(v));
        void Texto(string s) { var raw = System.Text.Encoding.UTF8.GetBytes(s); Varint(raw.Length); b.AddRange(raw); }

        b.Add(0x00);                       // flags: sem guilda, sem rebirth
        b.Add(1);                          // number
        I32(key);
        b.AddRange(BitConverter.GetBytes((ushort)1));   // bornServerId
        b.AddRange(BitConverter.GetBytes((ushort)1));   // currentServerId
        Texto("conta");
        I64(42);                           // dbid
        Texto(nick);
        I32(12);                           // pcId
        Varint(28874); Varint(28874);      // hp, hpMax
        for (var i = 0; i < 6; i++) I32(100);
        I64(1110);                         // mapKey
        I32(0);                            // subzoneId
        F32(-88440); F32(-124451); F32(34146);
        b.Add(1);                          // live
        I32(level);
        I32(0);                            // conquerorLevel
        I32(gs);
        b.Add(1);                          // canTakeDropItem
        b.Add(1);                          // login
        I64(cp);
        b.Add(0);                          // networkLatencyState
        return b.ToArray();
    }

    [Fact]
    public void MembroQueEntra_TrazNomeNivelGsECp()
    {
        var sink = new PositionDecoderTests.CollectingSink();
        new PartyMemberRecordDecoder(0x0D92).Decode(Membro(1092, "Syanna", 45, 2500, 4_102_977), 0, sink);

        var m = Assert.Single(Assert.Single(sink.Rosters).Members);
        Assert.Equal(1092, m.EntityId);
        Assert.Equal("Syanna", m.Nickname);
        Assert.Equal(45, m.Level);
        Assert.Equal(2500, m.GearScore);
        Assert.Equal(4_102_977, m.CombatPower);
    }

    [Fact]
    public void GrupoInteiro_TrazTodosOsMembros()
    {
        var corpo = new List<byte> { 0x00 };                      // flags sem listas opcionais
        corpo.AddRange(BitConverter.GetBytes(1L));                // key
        corpo.AddRange(BitConverter.GetBytes(2L));                // leaderDbid
        corpo.AddRange(BitConverter.GetBytes(5));                 // limitMember
        corpo.AddRange(new byte[] { 0, 0, 0, 0 });                // tipos
        corpo.Add(2);                                             // quantidade de membros
        corpo.AddRange(Membro(1092, "Syanna", 45, 2500, 4_102_977));
        corpo.AddRange(Membro(1354, "Azmissa", 45, 2100, 3_500_000));

        var sink = new PositionDecoderTests.CollectingSink();
        new PartyInfoRecordDecoder().Decode(corpo.ToArray(), 0, sink);

        var roster = Assert.Single(sink.Rosters);
        Assert.True(roster.Complete);
        Assert.Equal(new[] { "Syanna", "Azmissa" }, roster.Members.Select(m => m.Nickname).ToArray());
        Assert.Equal(2100, roster.Members[1].GearScore);
    }

    [Fact]
    public void CorpoTruncado_NaoInventaMembro()
    {
        var sink = new PositionDecoderTests.CollectingSink();
        new PartyMemberRecordDecoder(0x0D92).Decode(Membro(1092, "Syanna", 45, 2500, 999)[..20], 0, sink);

        Assert.Empty(sink.Rosters);
    }
}
