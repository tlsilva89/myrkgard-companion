using System.Buffers.Binary;
using K4os.Compression.LZ4;
using Microsoft.Extensions.Logging.Abstractions;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.ValueObjects;
using MyrkgardCompanion.Infrastructure.Protocol;
using Xunit;

namespace MyrkgardCompanion.UnitTests;

public sealed class ProtocolTests
{
    [Theory]
    [InlineData(0u)]
    [InlineData(127u)]
    [InlineData(128u)]
    [InlineData(16384u)]
    [InlineData(262144u)]
    public void VarintReader_RoundTripsUInt32(uint expected)
    {
        Span<byte> buf = stackalloc byte[5];
        var written = VarintReader.WriteUInt32(buf, expected);

        var offset = 0;
        var ok = VarintReader.TryReadUInt32(buf[..written], ref offset, out var actual);

        Assert.True(ok);
        Assert.Equal(expected, actual);
        Assert.Equal(written, offset);
    }

    [Fact]
    public void GameStreamReassembler_ReassemblesFragmentedFrames()
    {
        var reassembler = new GameStreamReassembler();
        var payload = new byte[] { 0x05, 0x01, 0x02, 0x03, 0x04, 0x05 };

        reassembler.Append(payload.AsSpan(0, 3));
        Assert.Empty(reassembler.DrainFrames());

        reassembler.Append(payload.AsSpan(3));
        var frames = reassembler.DrainFrames();

        Assert.Single(frames);
        Assert.Equal(new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05 }, frames[0]);
    }

    [Fact]
    public void Aion2PacketParser_DecompressesLz4AndDispatchesOpcode()
    {
        var parser = new Aion2PacketParser(NullLogger<Aion2PacketParser>.Instance, [new FakeDamageDecoder()]);
        DamageEvent? received = null;
        parser.DamageEventParsed += (_, e) => received = e;

        // Registro interno: opcode 0x0123 + int32 damage = 4321
        var record = new byte[6];
        BinaryPrimitives.WriteUInt16BigEndian(record.AsSpan(0, 2), 0x0123);
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(2, 4), 4321);

        // Comprime com LZ4 e envelopa com header 0xFF + int32 len + varint frame length
        var compressed = new byte[LZ4Codec.MaximumOutputSize(record.Length)];
        var compLen = LZ4Codec.Encode(record, compressed);
        var frameBody = new byte[1 + 4 + compLen];
        frameBody[0] = 0xFF;
        BinaryPrimitives.WriteInt32LittleEndian(frameBody.AsSpan(1, 4), record.Length);
        Buffer.BlockCopy(compressed, 0, frameBody, 5, compLen);

        Span<byte> prefix = stackalloc byte[5];
        var prefixLen = VarintReader.WriteUInt32(prefix, (uint)frameBody.Length);
        var wire = new byte[prefixLen + frameBody.Length];
        prefix[..prefixLen].CopyTo(wire);
        frameBody.CopyTo(wire.AsSpan(prefixLen));

        parser.ProcessPayload(new CapturedPayload(Aion2PacketParser.DefaultGamePort, 54321, wire, "eno1"));

        Assert.NotNull(received);
        Assert.Equal(4321, received!.Damage);
        Assert.Equal(1, parser.FramesDecoded);
        Assert.Equal("eno1", parser.LockedDevice);
    }

    private sealed class FakeDamageDecoder : IPacketRecordDecoder
    {
        public ushort Opcode => 0x0123;

        public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
        {
            var dmg = BinaryPrimitives.ReadInt32LittleEndian(body);
            sink.EmitDamage(new DamageEvent { Timestamp = timestampMs, ActorId = 1, TargetId = 2, Damage = dmg, SkillCode = 11010000 });
        }
    }
}
