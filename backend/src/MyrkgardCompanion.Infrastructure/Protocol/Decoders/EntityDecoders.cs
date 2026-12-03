using System.Buffers.Binary;
using System.Text;
using MyrkgardCompanion.Domain.Events;

namespace MyrkgardCompanion.Infrastructure.Protocol.Decoders;

/// <summary>Decodificador 0x048D: nome de jogador descoberto em combate/party.</summary>
public sealed class NicknameRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x048D;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out _)) return; // targetId
        pos += 4;
        if (pos >= body.Length) return;

        if (!VarintReader.TryReadInt32(body, ref pos, out var playerId) || playerId <= 0) return;
        pos += 2; // serverId uint16 LE
        if (pos >= body.Length) return;

        var nameLen = body[pos++];
        if (nameLen < 1 || nameLen > 72 || pos + nameLen > body.Length) return;

        var name = SanitizeName(Encoding.UTF8.GetString(body.Slice(pos, nameLen)));
        if (name is not null)
            sink.EmitNickname(new NicknameDiscoveredEvent(playerId, name, IsConfirmedPlayer: true));
    }

    internal static string? SanitizeName(string raw)
    {
        var trimmed = raw.Trim('\0', ' ', '\t', '\r', '\n');
        if (trimmed.Length is < 2 or > 32) return null;
        foreach (var ch in trimmed)
        {
            if (char.IsControl(ch) || ch == '\uFFFD') return null;
        }
        return trimmed;
    }
}

/// <summary>
/// Decodificador 0x3336: pacote de entrada no mundo / jogador local (EntityId + nickname).
/// Layout observado no AION 2: [varint entityId][4B cabeçalho][0x37][nameLen][UTF-8 name][uint16 serverId][uint32 classInfo][1B facção][uint32 level]...
/// </summary>
public sealed class LocalPlayerRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x3336;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var entityId) || entityId <= 0) return;

        var limit = Math.Min(pos + 24, body.Length - 2);
        string? fallbackName = null;

        for (var i = pos; i < limit; i++)
        {
            var marker = body[i];
            if ((marker & 0x0F) != 0x07) continue;

            var nameLen = body[i + 1];
            if (nameLen < 2 || nameLen > 40 || i + 2 + nameLen > body.Length) continue;

            var name = NicknameRecordDecoder.SanitizeName(Encoding.UTF8.GetString(body.Slice(i + 2, nameLen)));
            if (name is null) continue;

            // Passo preferencial: confirma a assinatura estrutural imediatamente após o nome
            // ([uint16 serverId > 0][uint32 classInfo <= 255][1B facção 1..4][uint32 level 1..200][int32 equipItemLevel]).
            var after = i + 2 + nameLen;
            if (after + 11 <= body.Length)
            {
                var serverId = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(after, 2));
                var classInfo = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(after + 2, 4));
                var faction = body[after + 6];
                var level = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(after + 7, 4));
                if (serverId > 0 && classInfo <= 255 && faction is >= 1 and <= 4 && level is >= 1 and <= 200)
                {
                    var gs = after + 15 <= body.Length
                        ? BinaryPrimitives.ReadInt32LittleEndian(body.Slice(after + 11, 4))
                        : 0;
                    if (gs is < 0 or > 100_000) gs = 0;
                    sink.EmitLocalPlayer(new LocalPlayerDiscoveredEvent(entityId, name, GearScore: gs));
                    return;
                }
            }

            if (fallbackName is null && marker is 0x37 or 0x07 or 0x17)
                fallbackName = name;
        }

        if (fallbackName is not null)
            sink.EmitLocalPlayer(new LocalPlayerDiscoveredEvent(entityId, fallbackName));
    }
}

/// <summary>Decodificador 0x4436 / 0x4536: spawn/informação de jogador (nome confirmado).</summary>
public sealed class PlayerInfoRecordDecoder : IPacketRecordDecoder
{
    public PlayerInfoRecordDecoder(ushort opcode) => Opcode = opcode;

    public ushort Opcode { get; }

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var entityId) || entityId <= 0) return;

        var limit = Math.Min(pos + 24, body.Length - 2);
        for (var i = pos; i < limit; i++)
        {
            if (body[i] != 0x07 && body[i] != 0x17) continue;
            var nameLen = body[i + 1];
            if (nameLen < 2 || nameLen > 40 || i + 2 + nameLen > body.Length) continue;

            var name = NicknameRecordDecoder.SanitizeName(Encoding.UTF8.GetString(body.Slice(i + 2, nameLen)));
            if (name is not null)
            {
                sink.EmitNickname(new NicknameDiscoveredEvent(entityId, name, IsConfirmedPlayer: true));
                return;
            }
        }
    }
}

/// <summary>Decodificador 0x4036 / 0x4136: spawn de NPC e associação EntityId → NpcTemplateId.</summary>
public sealed class NpcSpawnRecordDecoder : IPacketRecordDecoder
{
    public NpcSpawnRecordDecoder(ushort opcode) => Opcode = opcode;

    public ushort Opcode { get; }

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var entityId) || entityId <= 0) return;
        if (pos + 9 > body.Length) return;

        pos += 3; // 1 byte header + 2 bytes flags
        foreach (var candidateOffset in new[] { pos + 2, pos })
        {
            if (candidateOffset + 6 > body.Length) continue;
            var npcId = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(candidateOffset, 4));
            if (npcId is >= 1_000_000 and <= 10_000_000 && body[candidateOffset + 5] == 0x02)
            {
                sink.EmitNpcAppeared(new NpcAppearedEvent(entityId, npcId, timestampMs, FromDispatch: true));
                sink.EmitNpcTemplate(new NpcTemplateDiscoveredEvent(entityId, npcId));
                return;
            }
        }
    }
}

/// <summary>Decodificador 0x4236: remoção/despawn de entidade.</summary>
public sealed class EntityRemovalRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x4236;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var entityId) || entityId <= 0) return;
        var reason = pos < body.Length ? body[pos] : 0;
        sink.EmitEntityRemoved(new EntityRemovedEvent(entityId, reason, timestampMs));
    }
}

/// <summary>Decodificador 0x3538: invocação (SummonId → OwnerId).</summary>
public sealed class SummonSpawnRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x3538;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var summonId) || summonId <= 0) return;
        if (pos >= body.Length || body[pos] != 0x00) return;
        pos++;
        if (!VarintReader.TryReadInt32(body, ref pos, out var ownerId) || ownerId <= 0 || ownerId == summonId) return;

        sink.EmitSummonDetected(new SummonDetectedEvent(summonId, ownerId));
    }
}

/// <summary>Decodificador 0x008D: atualização de HP atual de entidade/chefe.</summary>
public sealed class HpUpdateRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x008D;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var entityId) || entityId <= 0) return;
        if (pos + 7 > body.Length) return;

        if (body[pos] == 0x02 && body[pos + 1] == 0x01 && body[pos + 2] == 0x00)
        {
            var hp = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(pos + 3, 4));
            if (hp <= 500_000_000)
                sink.EmitHpUpdate(new HpUpdateEvent(entityId, hp, 0, timestampMs));
        }
    }
}
