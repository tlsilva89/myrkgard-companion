using System.Buffers.Binary;
using System.Text;
using MyrkgardCompanion.Domain.Events;

namespace MyrkgardCompanion.Infrastructure.Protocol.Decoders;

/// <summary>
/// Leitor sequencial dos tipos do protocolo (varint, inteiros, texto), usado pelos decodificadores que
/// precisam percorrer uma estrutura inteira em vez de pescar um campo.
/// </summary>
internal ref struct FieldReader(ReadOnlySpan<byte> body)
{
    private readonly ReadOnlySpan<byte> _body = body;
    private int _pos = 0;

    public bool Failed { get; private set; }
    public readonly int Position => _pos;

    private bool Need(int bytes)
    {
        if (Failed) return false;
        if (_pos + bytes > _body.Length) Failed = true;
        return !Failed;
    }

    public byte U8() => Need(1) ? _body[_pos++] : (byte)0;

    public bool Bool() => U8() != 0;

    public ushort U16()
    {
        if (!Need(2)) return 0;
        var v = BinaryPrimitives.ReadUInt16LittleEndian(_body[_pos..]);
        _pos += 2;
        return v;
    }

    public int I32()
    {
        if (!Need(4)) return 0;
        var v = BinaryPrimitives.ReadInt32LittleEndian(_body[_pos..]);
        _pos += 4;
        return v;
    }

    public long I64()
    {
        if (!Need(8)) return 0;
        var v = BinaryPrimitives.ReadInt64LittleEndian(_body[_pos..]);
        _pos += 8;
        return v;
    }

    public float F32()
    {
        if (!Need(4)) return 0;
        var v = BinaryPrimitives.ReadSingleLittleEndian(_body[_pos..]);
        _pos += 4;
        return v;
    }

    public int Varint()
    {
        if (Failed) return 0;
        if (!VarintReader.TryReadInt32(_body, ref _pos, out var v)) { Failed = true; return 0; }
        return v;
    }

    /// <summary>Varint de 64 bits (campos de vida, que passam de 2 bilhões).</summary>
    public long Varint64()
    {
        long value = 0;
        var shift = 0;
        while (shift < 64)
        {
            if (!Need(1)) return 0;
            var b = _body[_pos++];
            value |= (long)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return value;
            shift += 7;
        }
        Failed = true;
        return 0;
    }

    /// <summary>Texto: varint com o tamanho em bytes + UTF-8 (com NUL final opcional).</summary>
    public string Text()
    {
        var len = Varint();
        if (Failed || len < 0 || !Need(len)) { Failed = true; return string.Empty; }
        var raw = _body.Slice(_pos, len);
        _pos += len;
        if (raw.Length > 0 && raw[^1] == 0) raw = raw[..^1];
        return Encoding.UTF8.GetString(raw);
    }

    public void Skip(int bytes)
    {
        if (Need(bytes)) _pos += bytes;
    }
}

/// <summary>
/// Membro do grupo, como o jogo descreve ao formar ou atualizar a party. É a única fonte de
/// <b>poder de combate</b> e <b>nível de equipamento</b> dos companheiros. Layout em achados/05.
/// </summary>
internal static class PartyMemberReader
{
    public static PartyMemberEvent? Read(ref FieldReader r)
    {
        var flags = r.U8();
        r.U8();                                   // number (posição no grupo)
        var key = r.I32();
        r.U16();                                  // bornServerId
        r.U16();                                  // currentServerId
        r.Text();                                 // gameAccountId
        r.I64();                                  // dbid
        var nickname = r.Text();
        var pcId = r.I32();                       // classe
        r.Varint64(); r.Varint64();               // hp, hpMax
        for (var i = 0; i < 6; i++) r.I32();      // mp, mpMax, ap, apMax, dp, dpMax
        r.I64();                                  // mapKey
        r.I32();                                  // subzoneId
        r.F32(); r.F32(); r.F32();                // posição
        r.Bool();                                 // live
        if ((flags & 0x01) != 0) r.Text();        // guildName
        if ((flags & 0x02) != 0) r.I32();         // guildEmblemId
        var level = r.I32();
        r.I32();                                  // conquerorLevel
        var gearScore = r.I32();                  // equipItemLevel
        r.Bool();                                 // canTakeDropItem
        r.Bool();                                 // login
        if ((flags & 0x04) != 0)
        {
            var count = r.Varint();               // rebirthSkillList
            if (count is < 0 or > 64) return null;
            for (var i = 0; i < count; i++)
            {
                var skillFlags = r.U8();
                r.I32();                          // skillId
                r.U8();                           // skillLevel
                if ((skillFlags & 0x01) != 0) r.Varint();
            }
        }
        var combatPower = r.I64();
        r.U8();                                   // networkLatencyState

        if (r.Failed || key <= 0 || nickname.Length is < 2 or > 32) return null;
        if (level is < 1 or > 200 || gearScore < 0 || combatPower < 0) return null;

        return new PartyMemberEvent(key, nickname, pcId, level, gearScore, combatPower);
    }
}

/// <summary>Decodificador 0x0D92 (PartyAddMember_NT) e 0x2292 (PartyReconnectMember_NT): um membro.</summary>
public sealed class PartyMemberRecordDecoder(ushort opcode) : IPacketRecordDecoder
{
    public ushort Opcode { get; } = opcode;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var reader = new FieldReader(body);
        if (PartyMemberReader.Read(ref reader) is { } membro)
            sink.EmitPartyRoster(new PartyRosterEvent([membro], Complete: false));
    }
}

/// <summary>
/// Decodificador 0x0092 (PartyInfo_NT): o grupo inteiro. Antes da lista de membros vêm quatro listas
/// opcionais (alvo focado, marcadores de alvo, marcadores de mundo, varredura), cada uma ligada por um
/// bit do cabeçalho — se alguma delas vier, não há como pular com segurança sem o layout dela, e o
/// decodificador desiste em vez de inventar.
/// </summary>
public sealed class PartyInfoRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x0092;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var flags = r.U8();
        if ((flags & 0x0F) != 0) return;          // listas opcionais presentes: layout não confirmado

        r.I64();                                  // key do grupo
        r.I64();                                  // leaderDbid
        r.I32();                                  // limitMember
        r.U8(); r.U8(); r.U8(); r.U8();           // tipos de distribuição e de entrada

        var count = r.Varint();
        if (r.Failed || count is < 1 or > 12) return;

        var membros = new List<PartyMemberEvent>(count);
        for (var i = 0; i < count; i++)
        {
            if (PartyMemberReader.Read(ref r) is not { } membro) return;
            membros.Add(membro);
        }

        sink.EmitPartyRoster(new PartyRosterEvent(membros, Complete: true));
    }
}
