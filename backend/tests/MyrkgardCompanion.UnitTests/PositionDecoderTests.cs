using System.Buffers.Binary;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Infrastructure.Protocol;
using MyrkgardCompanion.Infrastructure.Protocol.Decoders;
using Xunit;

namespace MyrkgardCompanion.UnitTests;

/// <summary>
/// Posição do jogador no mapa de pets. Os corpos de pacote abaixo são bytes reais gravados do AION 2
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

    private sealed class CollectingSink : IPacketEventSink
    {
        public List<MapEnteredEvent> Maps { get; } = new();
        public List<EntityPositionEvent> Positions { get; } = new();

        public void EmitMapEntered(MapEnteredEvent e) => Maps.Add(e);
        public void EmitEntityPosition(EntityPositionEvent e) => Positions.Add(e);

        public void EmitDamage(MyrkgardCompanion.Domain.Entities.DamageEvent e) { }
        public void EmitNickname(NicknameDiscoveredEvent e) { }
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
