using System.Buffers.Binary;
using System.Text;
using K4os.Compression.LZ4;
using Microsoft.Extensions.Logging.Abstractions;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Domain.ValueObjects;
using MyrkgardCompanion.Infrastructure.Data;
using MyrkgardCompanion.Infrastructure.Localization;
using MyrkgardCompanion.Infrastructure.Protocol;
using MyrkgardCompanion.Infrastructure.Protocol.Decoders;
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
    public void GameStreamReassembler_ReassemblesFragmentedAion2Frames()
    {
        var reassembler = new GameStreamReassembler();
        var rec1 = BuildAion2Record(0x0438, [0x11, 0x22, 0x33, 0x44]);
        var rec2 = BuildAion2Record(0x008D, [0x55, 0x66]);
        var delimiter = new byte[] { 0x06, 0x00, 0x36 };

        var wire = Combine(rec1, rec2, delimiter);

        // Envia fragmentado byte a byte e em blocos irregulares
        reassembler.Append(wire.AsSpan(0, 4));
        Assert.Empty(reassembler.DrainFrames());

        reassembler.Append(wire.AsSpan(4));
        var frames = reassembler.DrainFrames();

        Assert.Equal(3, frames.Count);
        Assert.Equal(rec1, frames[0]);
        Assert.Equal(rec2, frames[1]);
        Assert.Equal(delimiter, frames[2]);
    }

    [Fact]
    public void Aion2PacketParser_DecompressesLz4BundleAndDecodes0438WithFlagsAndMultiHit()
    {
        var (parser, _, _) = CreateParser();
        var events = new List<DamageEvent>();
        parser.DamageEventParsed += (_, e) => events.Add(e);

        var dmgBody = BuildDamage0438Body(
            targetId: 9001,
            switchVar: 0x05, // flagsKind = 1 -> 13 bytes de flags
            actorId: 1234,
            rawSkill: 14020001,
            counter: 7,
            hitType: 3, // Critical
            flagsByte0: 0x01 | 0x08, // BackAttack | Perfect
            damage: 45200,
            multiHits: [12000, 12500]);

        var inner = Combine(BuildAion2Record(0x0438, dmgBody), [0x06, 0x00, 0x36]);
        var lz4Wire = BuildLz4Bundle(inner);

        parser.ProcessPayload(new CapturedPayload(Aion2PacketParser.DefaultGamePort, 54321, lz4Wire, "eno1"), 100_000);

        Assert.Single(events);
        var ev = events[0];
        Assert.Equal(1234, ev.ActorId);
        Assert.Equal(9001, ev.TargetId);
        Assert.Equal(14020000, ev.SkillCode);
        Assert.Equal(45200, ev.Damage);
        Assert.True(ev.Flags.HasFlag(DamageFlags.Critical));
        Assert.True(ev.Flags.HasFlag(DamageFlags.BackAttack));
        Assert.True(ev.Flags.HasFlag(DamageFlags.Perfect));
        Assert.True(ev.Flags.HasFlag(DamageFlags.MultiHit));
        Assert.Equal(2, ev.MultiHitCount);
        Assert.Equal(24500, ev.MultiHitDamage);
        Assert.Equal("eno1", parser.LockedDevice);
        Assert.True(parser.DecodedHits >= 1);
    }

    [Fact]
    public void DamageRecordDecoder_DeduplicatesSameCounterWithin400ms()
    {
        var (parser, _, _) = CreateParser();
        var events = new List<DamageEvent>();
        parser.DamageEventParsed += (_, e) => events.Add(e);

        var rec = BuildAion2Record(0x0438, BuildDamage0438Body(
            targetId: 9001, switchVar: 0x04, actorId: 500, rawSkill: 11010000,
            counter: 42, hitType: 1, flagsByte0: 0, damage: 8000));

        parser.ProcessPayload(new CapturedPayload(Aion2PacketParser.DefaultGamePort, 50000, rec, "eno1"), 10_000);
        parser.ProcessPayload(new CapturedPayload(Aion2PacketParser.DefaultGamePort, 50000, rec, "eno1"), 10_150);
        parser.ProcessPayload(new CapturedPayload(Aion2PacketParser.DefaultGamePort, 50000, rec, "eno1"), 10_600);

        Assert.Equal(2, events.Count);
    }

    [Fact]
    public void DotAndBatchContainerDecoders_DecodeDot0538InsideBatch3D38()
    {
        var (parser, _, _) = CreateParser();
        var events = new List<DamageEvent>();
        parser.DamageEventParsed += (_, e) => events.Add(e);

        var dotBody = BuildDot0538Body(targetId: 8800, actorId: 777, rawSkill: 16010000 * 100, damage: 3450);
        var dmgBody = BuildDamage0438Body(targetId: 8800, switchVar: 0x04, actorId: 777, rawSkill: 16020000, counter: 1, hitType: 1, flagsByte0: 0, damage: 9100);

        var batchBody = Combine(BuildAion2Record(0x0538, dotBody), BuildAion2Record(0x0438, dmgBody));
        var outer = BuildAion2Record(0x3D38, batchBody);

        parser.ProcessPayload(new CapturedPayload(Aion2PacketParser.DefaultGamePort, 50001, outer, "eno1"), 20_000);

        Assert.Equal(2, events.Count);
        Assert.True(events[0].IsDoT);
        Assert.Equal(3450, events[0].Damage);
        Assert.Equal(16010000, events[0].SkillCode);
        Assert.False(events[1].IsDoT);
        Assert.Equal(9100, events[1].Damage);
    }

    [Fact]
    public void EntityDecoders_DecodeNicknamePlayerNpcSummonHpCastAndRemoval()
    {
        var (parser, _, _) = CreateParser();
        NicknameDiscoveredEvent? nick1 = null;
        NicknameDiscoveredEvent? nick2 = null;
        NpcTemplateDiscoveredEvent? npc = null;
        SummonDetectedEvent? summon = null;
        HpUpdateEvent? hp = null;
        BossSkillCastEvent? cast = null;
        EntityRemovedEvent? removed = null;

        parser.NicknameDiscovered += (_, e) => { if (e.PlayerId == 501) nick1 = e; else if (e.PlayerId == 502) nick2 = e; };
        parser.NpcTemplateDiscovered += (_, e) => npc = e;
        parser.SummonDetected += (_, e) => summon = e;
        parser.HpUpdateEventParsed += (_, e) => hp = e;
        parser.BossSkillCastEventParsed += (_, e) => cast = e;
        parser.EntityRemoved += (_, e) => removed = e;

        // 0x048D: targetId(varint), 4B skip, playerId(varint), 2B serverId, nameLen, utf8
        var nickBody = new MemoryStream();
        WriteVarint(nickBody, 9001);
        nickBody.Write([0, 0, 0, 0]);
        WriteVarint(nickBody, 501);
        nickBody.Write([0x01, 0x00]);
        var n1Bytes = Encoding.UTF8.GetBytes("Ninthara");
        nickBody.WriteByte((byte)n1Bytes.Length);
        nickBody.Write(n1Bytes);

        // 0x4436: entityId(varint), padding, 0x07, nameLen, utf8
        var playerBody = new MemoryStream();
        WriteVarint(playerBody, 502);
        playerBody.Write([0x00, 0x01, 0x07]);
        var n2Bytes = Encoding.UTF8.GetBytes("Ventania");
        playerBody.WriteByte((byte)n2Bytes.Length);
        playerBody.Write(n2Bytes);

        // 0x4036: entityId(varint), 3B hdr, 2B pad, int32 LE npcId, 1B, 0x02
        var npcBody = new MemoryStream();
        WriteVarint(npcBody, 9001);
        npcBody.Write([0x01, 0x02, 0x03, 0x00, 0x00]);
        Span<byte> npcIdBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(npcIdBytes, 2_150_301);
        npcBody.Write(npcIdBytes);
        npcBody.Write([0x00, 0x02]);

        // 0x3538: summonId(varint), 0x00, ownerId(varint)
        var summonBody = new MemoryStream();
        WriteVarint(summonBody, 7001);
        summonBody.WriteByte(0x00);
        WriteVarint(summonBody, 501);

        // 0x008D: entityId(varint), 0x02, 0x01, 0x00, uint32 LE hp
        var hpBody = new MemoryStream();
        WriteVarint(hpBody, 9001);
        hpBody.Write([0x02, 0x01, 0x00]);
        Span<byte> hpBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(hpBytes, 1_250_000);
        hpBody.Write(hpBytes);

        // 0x0938: casterId(varint), 1B ctrl, int32 LE skillCode
        var castBody = new MemoryStream();
        WriteVarint(castBody, 9001);
        castBody.WriteByte(0x01);
        Span<byte> castSkill = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(castSkill, 504_120);
        castBody.Write(castSkill);

        // 0x4236: entityId(varint), reason byte
        var remBody = new MemoryStream();
        WriteVarint(remBody, 9001);
        remBody.WriteByte(0x02);

        var stream = Combine(
            BuildAion2Record(0x048D, nickBody.ToArray()),
            BuildAion2Record(0x4436, playerBody.ToArray()),
            BuildAion2Record(0x4036, npcBody.ToArray()),
            BuildAion2Record(0x3538, summonBody.ToArray()),
            BuildAion2Record(0x008D, hpBody.ToArray()),
            BuildAion2Record(0x0938, castBody.ToArray()),
            BuildAion2Record(0x4236, remBody.ToArray()));

        parser.ProcessPayload(new CapturedPayload(Aion2PacketParser.DefaultGamePort, 50002, stream, "eno1"), 30_000);

        Assert.Equal("Ninthara", nick1?.Nickname);
        Assert.Equal("Ventania", nick2?.Nickname);
        Assert.Equal(2_150_301, npc?.TemplateCode);
        Assert.Equal(501, summon?.SummonerId);
        Assert.Equal(1_250_000L, hp?.CurrentHp);
        Assert.Equal(504_120, cast?.SkillCode);
        Assert.Equal(9001, removed?.EntityId);
        Assert.Equal(2, removed?.Reason);
    }

    [Fact]
    public void LocalPlayerRecordDecoder_Decodes0x3336AndSetsLocalPlayerName()
    {
        var (parser, store, _) = CreateParser();
        LocalPlayerDiscoveredEvent? local = null;
        parser.LocalPlayerDiscovered += (_, e) =>
        {
            local = e;
            store.SetLocalPlayer(e.EntityId, e.Nickname);
        };

        // 0x3336: entityId(varint=10506), 4B header (com byte 0x37 espúrio para testar anti-falso-positivo),
        // 0x37, nameLen, UTF-8 name, uint16 serverId, uint32 classInfo, 1B facção, uint32 level
        using var body = new MemoryStream();
        WriteVarint(body, 10506);
        body.Write([0x37, 0x02, 0xE9, 0x2A]); // 0x37 espúrio antes do marcador real
        body.WriteByte(0x37);
        var nameBytes = Encoding.UTF8.GetBytes("Valyria");
        body.WriteByte((byte)nameBytes.Length);
        body.Write(nameBytes);
        body.Write([0x65, 0x09]);             // serverId = 2405
        body.Write([0x24, 0x00, 0x00, 0x00]); // classInfo = 36
        body.WriteByte(0x02);                 // faction = 2
        body.Write([0x2D, 0x00, 0x00, 0x00]); // level = 45

        var record = BuildAion2Record(0x3336, body.ToArray());
        parser.ProcessPayload(new CapturedPayload(Aion2PacketParser.DefaultGamePort, 61767, record, "wifi"), 40_000);

        Assert.NotNull(local);
        Assert.Equal(10506, local!.EntityId);
        Assert.Equal("Valyria", local.Nickname);
        Assert.Equal(10506, store.GetLocalPlayerEntityId());
        Assert.Equal("Valyria", store.GetLocalPlayerName());
        Assert.True(store.IsConfirmedPlayer(10506));
    }

    [Fact]
    public void LocalPlayerRecordDecoder_Decodes0x3336InCrossServerDungeonWithOverrideRaceFlag()
    {
        var (parser, _, _) = CreateParser();
        LocalPlayerDiscoveredEvent? local = null;
        parser.LocalPlayerDiscovered += (_, e) => local = e;

        // Em instâncias/dungeons cross-server, detailFlags pode incluir overrideRace (0x08 -> 0x3F),
        // além de equipItemLevel (GS) logo após charLevel.
        using var body = new MemoryStream();
        WriteVarint(body, 887);
        body.Write([0x01, 0x00, 0x00, 0x00]); // flags
        body.WriteByte(0x3F);                 // detailFlags (inclui bit 3 = overrideRace)
        var nameBytes = Encoding.UTF8.GetBytes("Ninthara");
        body.WriteByte((byte)nameBytes.Length);
        body.Write(nameBytes);
        body.Write([0xE9, 0x03]);             // serverId = 1001
        body.Write([0x15, 0x00, 0x00, 0x00]); // pcId = 21 (Sorcerer)
        body.WriteByte(0x01);                 // race
        body.Write([0x2D, 0x00, 0x00, 0x00]); // level = 45
        body.Write([0x50, 0x0A, 0x00, 0x00]); // equipItemLevel (GS) = 2640

        var record = BuildAion2Record(0x3336, body.ToArray());
        parser.ProcessPayload(new CapturedPayload(Aion2PacketParser.DefaultGamePort, 61767, record, "eno1"), 40_000);

        Assert.NotNull(local);
        Assert.Equal(887, local!.EntityId);
        Assert.Equal("Ninthara", local.Nickname);
        Assert.Equal(2640, local.GearScore);
    }

    [Fact]
    public void Aion2PacketParser_DoesNotFalseLockOnNoisyLoopbackTraffic()
    {
        var (parser, _, _) = CreateParser();
        var events = new List<DamageEvent>();
        parser.DamageEventParsed += (_, e) => events.Add(e);

        // Simula tráfego local ruidoso em Loopback (HTTP/JSON com ASCII '6'/'7'/'8', 0x0036 e 0x4236)
        // antes de o jogo enviar qualquer pacote na placa Wi-Fi.
        var noisyLoopback = Combine(
            [0x06, 0x00, 0x36],
            BuildAion2Record(0x4136, [0x01, 0x02]),       // corpo inválido -> decoder rejeita
            BuildAion2Record(0x4236, [0x01, 0x02]),       // remoção curta não confirma stream
            BuildAion2Record(0x3136, [0x36, 0x37, 0x38]), // opcode desconhecido terminando em 0x36
            BuildAion2Record(0x3237, [0x36, 0x37, 0x38]), // opcode desconhecido terminando em 0x37
            BuildAion2Record(0x3338, [0x36, 0x37, 0x38]), // opcode desconhecido terminando em 0x38
            Encoding.UTF8.GetBytes("{\"port\":56693,\"id\":678678,\"msg\":\"B6 678 678\"}"));

        parser.ProcessPayload(new CapturedPayload(59219, 56693, noisyLoopback, @"\Device\NPF_Loopback"), 10_000);
        Assert.Null(parser.LockedDevice);

        // Agora chega o dano real do AION 2 na interface Wi-Fi (porta 13328)
        var dmg = BuildAion2Record(0x0438, BuildDamage0438Body(
            targetId: 9001, switchVar: 0x04, actorId: 10506, rawSkill: 16020000,
            counter: 1, hitType: 3, flagsByte0: 0, damage: 56534));
        parser.ProcessPayload(new CapturedPayload(Aion2PacketParser.DefaultGamePort, 61767, dmg, @"\Device\NPF_{WIFI}"), 11_000);

        Assert.Equal(@"\Device\NPF_{WIFI}", parser.LockedDevice);
        Assert.Single(events);
        Assert.Equal(56534, events[0].Damage);
    }

    [Fact]
    public void CaptureRecorder_RoundTripsPayloadsToMcap()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"myrkgard_test_{Guid.NewGuid():N}.mcap");
        try
        {
            using (var recorder = new CaptureRecorder(tempFile))
            {
                recorder.Write(new CapturedPayload(13328, 54321, [1, 2, 3, 4], "eno1"), 111_000);
                recorder.Write(new CapturedPayload(13328, 54321, [5, 6, 7], "eno1"), 111_250);
                Assert.Equal(2, recorder.RecordedCount);
            }

            var items = CaptureRecorder.ReadAll(tempFile).ToList();
            Assert.Equal(2, items.Count);
            Assert.Equal(111_000, items[0].TimestampMs);
            Assert.Equal(13328, items[0].Payload.SourcePort);
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, items[0].Payload.Payload);
            Assert.Equal(111_250, items[1].TimestampMs);
            Assert.Equal(new byte[] { 5, 6, 7 }, items[1].Payload.Payload);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    private static (Aion2PacketParser Parser, CombatDataStore Store, JsonSkillRepository Skills) CreateParser()
    {
        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()) });
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        var store = new CombatDataStore();
        IPacketRecordDecoder[] decoders =
        [
            new DamageRecordDecoder(skills, store),
            new DotRecordDecoder(skills, store),
            new SkillCastRecordDecoder(),
            new BatchContainerDecoder(),
            new NicknameRecordDecoder(),
            new LocalPlayerRecordDecoder(),
            new PlayerInfoRecordDecoder(0x4436),
            new PlayerInfoRecordDecoder(0x4536),
            new NpcSpawnRecordDecoder(0x4036),
            new NpcSpawnRecordDecoder(0x4136),
            new EntityRemovalRecordDecoder(),
            new SummonSpawnRecordDecoder(),
            new HpUpdateRecordDecoder(),
        ];
        return (new Aion2PacketParser(NullLogger<Aion2PacketParser>.Instance, decoders), store, skills);
    }

    private static byte[] BuildAion2Record(ushort opcode, byte[] body)
    {
        // actualLen = varLen + 2 + body.Length; totalLen = actualLen + 3
        var innerLen = 2 + body.Length;
        Span<byte> varBuf = stackalloc byte[5];
        var varLen = 1;
        while (true)
        {
            var candidateTotal = (uint)(varLen + innerLen + 3);
            var written = VarintReader.WriteUInt32(varBuf, candidateTotal);
            if (written == varLen) break;
            varLen = written;
        }

        var result = new byte[varLen + innerLen];
        varBuf[..varLen].CopyTo(result);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(varLen, 2), opcode);
        Buffer.BlockCopy(body, 0, result, varLen + 2, body.Length);
        return result;
    }

    private static byte[] BuildLz4Bundle(byte[] plainRecords)
    {
        var compressed = new byte[LZ4Codec.MaximumOutputSize(plainRecords.Length)];
        var compLen = LZ4Codec.Encode(plainRecords, compressed);

        Span<byte> varBuf = stackalloc byte[5];
        var varLen = 1;
        while (true)
        {
            var candidateTotal = (uint)(varLen + 6 + compLen + 3);
            var written = VarintReader.WriteUInt32(varBuf, candidateTotal);
            if (written == varLen) break;
            varLen = written;
        }

        var wire = new byte[varLen + 6 + compLen];
        varBuf[..varLen].CopyTo(wire);
        wire[varLen] = 0xFF;
        wire[varLen + 1] = 0xFF;
        BinaryPrimitives.WriteInt32LittleEndian(wire.AsSpan(varLen + 2, 4), plainRecords.Length);
        Buffer.BlockCopy(compressed, 0, wire, varLen + 6, compLen);
        return wire;
    }

    private static byte[] BuildDamage0438Body(
        int targetId,
        int switchVar,
        int actorId,
        int rawSkill,
        byte counter,
        int hitType,
        byte flagsByte0,
        int damage,
        int[]? multiHits = null)
    {
        using var ms = new MemoryStream();
        WriteVarint(ms, targetId);
        WriteVarint(ms, switchVar);
        WriteVarint(ms, 0); // flag
        WriteVarint(ms, actorId);

        Span<byte> skillBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(skillBytes, rawSkill);
        ms.Write(skillBytes);
        ms.WriteByte(counter);

        WriteVarint(ms, hitType);

        var flagsKind = (switchVar & 0x0F) & 3;
        var flagsLen = flagsKind switch { 0 => 8, 1 => 13, 3 => 15, _ => 11 };
        var flags = new byte[flagsLen];
        flags[0] = flagsByte0;
        ms.Write(flags);

        WriteVarint(ms, 0); // unknown
        WriteVarint(ms, damage);
        WriteVarint(ms, 0); // loop

        if (multiHits is { Length: > 0 })
        {
            WriteVarint(ms, multiHits.Length);
            foreach (var mh in multiHits)
                WriteVarint(ms, mh);
        }

        return ms.ToArray();
    }

    private static byte[] BuildDot0538Body(int targetId, int actorId, int rawSkill, int damage)
    {
        using var ms = new MemoryStream();
        WriteVarint(ms, targetId);
        ms.WriteByte(0x01); // mode
        WriteVarint(ms, actorId);
        WriteVarint(ms, 1); // tick key
        Span<byte> skillBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(skillBytes, rawSkill);
        ms.Write(skillBytes);
        WriteVarint(ms, damage);
        return ms.ToArray();
    }

    private static void WriteVarint(Stream s, int value)
    {
        Span<byte> buf = stackalloc byte[5];
        var n = VarintReader.WriteUInt32(buf, (uint)value);
        s.Write(buf[..n]);
    }

    private static byte[] Combine(params byte[][] parts)
    {
        var total = parts.Sum(p => p.Length);
        var buf = new byte[total];
        var pos = 0;
        foreach (var p in parts)
        {
            Buffer.BlockCopy(p, 0, buf, pos, p.Length);
            pos += p.Length;
        }
        return buf;
    }
}
