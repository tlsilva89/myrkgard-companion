using System.Buffers.Binary;
using MyrkgardCompanion.Domain.Events;

namespace MyrkgardCompanion.Infrastructure.Protocol.Decoders;

/// <summary>
/// Decodificador 0x2136 (PrepareEnterMap_NT): entrada em um mapa — id do mapa e posição de chegada.
/// É a referência de "onde estou" mais confiável: vem no login, em cada teleporte e em cada troca de mapa.
/// Layout: [int32 enterMapTicket][int32 mapId][int64 gameTime][float X][float Y][float Z][float dir]…
/// Coordenadas em centímetros nos eixos do mundo (UE5). Ver achados/05 §posição.
/// </summary>
public sealed class EnterMapRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x2136;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        if (body.Length < 28) return;

        var mapId = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(4, 4));
        if (mapId <= 0) return;

        var x = BinaryPrimitives.ReadSingleLittleEndian(body.Slice(16, 4));
        var y = BinaryPrimitives.ReadSingleLittleEndian(body.Slice(20, 4));
        var z = BinaryPrimitives.ReadSingleLittleEndian(body.Slice(24, 4));
        if (!WorldPosition.IsPlausible(x, y, z)) return;

        sink.EmitMapEntered(new MapEnteredEvent(mapId, x, y, z));
    }
}

/// <summary>
/// Decodificador 0x2A38 (AbnormalAdd_NT): um efeito (buff/debuff) aplicado a uma entidade. Quando o
/// efeito traz <c>rangeBase</c>, ele carrega a posição de onde a skill foi lançada — a única fonte
/// frequente da posição do <b>próprio</b> jogador, já que o servidor não reenvia o movimento de quem
/// está jogando (ele é simulado no cliente; os CharMove* só falam das outras entidades).
///
/// Layout: [varint entityKey][byte quantidade] e, para cada efeito,
/// [byte flags][varint uid][int32 abnormalId][int64 durationMs][int64 expireTime]
/// [varint casterKey se flags&amp;1][byte nível][int32 skillId se flags&amp;2][byte readyToRemove]
/// [varint multiplyCasterKey se flags&amp;4][int32 multiplyValue se flags&amp;8]
/// [float X][float Y][float Z] se flags&amp;16.
/// A posição é emitida para o <c>casterKey</c> (quem lançou), não para quem recebeu o efeito.
/// </summary>
public sealed class AbnormalPositionRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x2A38;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var entityKey) || entityKey <= 0) return;
        if (pos >= body.Length) return;

        var count = body[pos++];
        if (count is 0 or > 16) return;

        for (var i = 0; i < count; i++)
        {
            if (pos >= body.Length) return;
            var flags = body[pos++];

            if (!VarintReader.TryReadInt32(body, ref pos, out _)) return;     // uid
            pos += 4;                                                          // abnormalId
            pos += 16;                                                         // durationMs + expireTime
            if (pos > body.Length) return;

            var caster = entityKey;
            if ((flags & 0x01) != 0 && !VarintReader.TryReadInt32(body, ref pos, out caster)) return;
            pos += 1;                                                          // nível
            if ((flags & 0x02) != 0) pos += 4;                                 // skillId
            pos += 1;                                                          // readyToRemove
            if ((flags & 0x04) != 0 && !VarintReader.TryReadInt32(body, ref pos, out _)) return;
            if ((flags & 0x08) != 0) pos += 4;                                 // multiplyValue

            if ((flags & 0x10) == 0) continue;                                 // sem rangeBase
            if (pos + 12 > body.Length) return;

            var x = BinaryPrimitives.ReadSingleLittleEndian(body.Slice(pos, 4));
            var y = BinaryPrimitives.ReadSingleLittleEndian(body.Slice(pos + 4, 4));
            var z = BinaryPrimitives.ReadSingleLittleEndian(body.Slice(pos + 8, 4));
            pos += 12;

            if (caster > 0 && WorldPosition.IsPlausible(x, y, z))
                sink.EmitEntityPosition(new EntityPositionEvent(caster, x, y, z));
        }
    }
}

/// <summary>
/// Decodificador dos CharMove* (0x1A37 CharMoveStop_NT, 0x1B37 CharMoveStart_NT,
/// 0x1C37 CharMoveUpdateSnapshot_NT): posição das <b>outras</b> entidades à volta.
/// Layout: [varint key][byte flags][byte isRunning se flags&amp;1][float X][float Y][float Z]…
/// </summary>
public sealed class CharMoveRecordDecoder(ushort opcode) : IPacketRecordDecoder
{
    public ushort Opcode { get; } = opcode;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var entityId) || entityId <= 0) return;
        if (pos >= body.Length) return;

        var flags = body[pos++];
        if ((flags & 0x01) != 0) pos++;                                        // isRunning
        if (pos + 12 > body.Length) return;

        var x = BinaryPrimitives.ReadSingleLittleEndian(body.Slice(pos, 4));
        var y = BinaryPrimitives.ReadSingleLittleEndian(body.Slice(pos + 4, 4));
        var z = BinaryPrimitives.ReadSingleLittleEndian(body.Slice(pos + 8, 4));
        if (WorldPosition.IsPlausible(x, y, z))
            sink.EmitEntityPosition(new EntityPositionEvent(entityId, x, y, z));
    }
}

/// <summary>Faixa aceitável para uma coordenada de mundo (cm): descarta lixo de decodificação.</summary>
internal static class WorldPosition
{
    public static bool IsPlausible(float x, float y, float z) =>
        Finite(x) && Finite(y) && Finite(z) && Math.Abs(x) < 3_000_000f && Math.Abs(y) < 3_000_000f && Math.Abs(z) < 3_000_000f;

    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
}

/// <summary>
/// Decodificador 0x4536 (CharAppear_NT): um personagem entrou no seu campo de visão. É a fonte certa
/// do apelido — o que a interface mostra como <c>#1234</c> é alguém de quem nunca recebemos esta
/// mensagem (quem já estava em volta quando o app abriu, por exemplo).
///
/// Layout do começo, que é tudo o que interessa aqui:
/// [varint key][uint32 flags][byte descFlags][string nickname se descFlags&amp;1][int32 pcId (classe)]…
/// String = varint com o tamanho em bytes + UTF-8 (com NUL final opcional).
/// O resto da mensagem (estado, guilda, efeitos, equipamentos) é ignorado de propósito.
/// </summary>
public sealed class CharAppearRecordDecoder(ushort opcode) : IPacketRecordDecoder
{
    public ushort Opcode { get; } = opcode;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var pos = 0;
        if (!VarintReader.TryReadInt32(body, ref pos, out var entityId) || entityId <= 0) return;

        pos += 4; // flags da mensagem
        if (pos >= body.Length) return;

        var descFlags = body[pos++];
        if ((descFlags & 0x01) == 0) return;                       // veio sem apelido (personagem anônimo)

        if (!VarintReader.TryReadInt32(body, ref pos, out var length)) return;
        if (length is < 2 or > 64 || pos + length > body.Length) return;

        var raw = body.Slice(pos, length);
        if (raw[^1] == 0) raw = raw[..^1];                         // alguns nomes vêm com NUL no fim

        var name = NicknameRecordDecoder.SanitizeName(System.Text.Encoding.UTF8.GetString(raw));
        if (name is not null)
            sink.EmitNickname(new NicknameDiscoveredEvent(entityId, name, IsConfirmedPlayer: true));
    }
}
