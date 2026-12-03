using System.Buffers.Binary;
using System.Text;
using MyrkgardCompanion.Domain.Events;

namespace MyrkgardCompanion.Infrastructure.Protocol.Decoders;

/// <summary>
/// Leitor sequencial dos tipos do protocolo AION 2 (varint, inteiros, texto e booleanos empacotados em bits).
/// No serializador do jogo, até 8 chamadas de <see cref="Bool"/> no mesmo pacote compartilham um único byte
/// (mesmo com outros campos entre elas), reservado na primeira chamada de <see cref="Bool"/>.
/// </summary>
internal ref struct FieldReader(ReadOnlySpan<byte> body)
{
    private readonly ReadOnlySpan<byte> _body = body;
    private int _pos = 0;
    private int _bitBytePos = -1;
    private int _bitIndex = 0;

    public bool Failed { get; private set; }
    public readonly int Position => _pos;
    public readonly bool Exact => !Failed && _pos == _body.Length;

    private bool Need(int bytes)
    {
        if (Failed) return false;
        if (bytes < 0 || _pos + bytes > _body.Length) Failed = true;
        return !Failed;
    }

    public byte U8() => Need(1) ? _body[_pos++] : (byte)0;

    /// <summary>
    /// Lê um booleano com bit-packing (8 bits por byte alocado na primeira leitura de booleano do bloco).
    /// </summary>
    public bool Bool()
    {
        if (Failed) return false;
        if (_bitBytePos < 0)
        {
            if (!Need(1)) return false;
            _bitBytePos = _pos++;
            _bitIndex = 0;
        }

        var value = (_body[_bitBytePos] & (1 << _bitIndex)) != 0;
        _bitIndex++;
        if (_bitIndex > 7)
        {
            _bitBytePos = -1;
            _bitIndex = 0;
        }
        return value;
    }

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

    public void SkipVec3()
    {
        F32(); F32(); F32();
    }

    public void Skip(int bytes)
    {
        if (Need(bytes)) _pos += bytes;
    }
}

/// <summary>Helpers para pular listas auxiliares de marcadores em PartyInfo_NT / ForceInfo_NT.</summary>
internal static class PartyAuxReaders
{
    public static void SkipFocusTarget(ref FieldReader r)
    {
        var flags = r.U8();
        r.I32(); // targetKey
        if ((flags & 0x01) != 0) r.I32(); // partsId
        r.I32(); // targetType
    }

    public static bool SkipTargetMarkers(ref FieldReader r)
    {
        var count = r.Varint();
        if (r.Failed || count is < 0 or > 64) return false;
        for (var i = 0; i < count; i++)
        {
            var flags = r.U8();
            r.U8(); // markerType
            r.I32(); // charKey
            r.Text(); // charName
            if ((flags & 0x01) != 0) r.I32(); // partsId
        }
        return !r.Failed;
    }

    public static bool SkipWorldMarkers(ref FieldReader r)
    {
        var count = r.Varint();
        if (r.Failed || count is < 0 or > 64) return false;
        for (var i = 0; i < count; i++)
        {
            r.U8(); // markerType
            r.I32(); // mapId
            r.SkipVec3(); // pos
            r.Bool(); // isRegistered
        }
        return !r.Failed;
    }

    public static bool SkipScanList(ref FieldReader r)
    {
        var count = r.Varint();
        if (r.Failed || count is < 0 or > 64) return false;
        for (var i = 0; i < count; i++)
        {
            r.U8();
            r.Varint();
            r.Text();
            r.I32();
            r.Text();
            r.I64();
            r.I32();
            r.I32();
        }
        return !r.Failed;
    }
}

/// <summary>
/// Leitura de membro de grupo (Party) e de aliança (Force).
/// Carrega poder de combate (CP) e nível de equipamento (GS) dos companheiros.
/// </summary>
internal static class PartyMemberReader
{
    /// <summary>Lê um membro de Party (<c>PartyInfo_NT</c>, <c>PartyAddMember_NT</c>, <c>PartyReconnectMember_NT</c>).</summary>
    public static PartyMemberEvent? ReadPartyMember(ref FieldReader r)
    {
        var flags = r.U8();
        r.U8();                                   // number (posição no grupo)
        var key = r.I32();
        var bornServerId = r.U16();
        r.U16();                                  // currentServerId
        r.Text();                                 // gameAccountId
        var dbid = r.I64();
        var nickname = r.Text();
        var pcId = r.I32();                       // classe
        r.Varint64(); r.Varint64();               // hp, hpMax
        for (var i = 0; i < 6; i++) r.I32();      // mp, mpMax, ap, apMax, dp, dpMax
        r.I64();                                  // mapKey
        r.I32();                                  // subzoneId
        r.SkipVec3();                             // posição
        r.Bool();                                 // live
        var guildName = (flags & 0x01) != 0 ? r.Text() : string.Empty;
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

        if (r.Failed || key < 0 || nickname.Length is < 2 or > 32) return null;
        if (level is < 1 or > 200 || gearScore < 0 || combatPower < 0) return null;

        return new PartyMemberEvent(
            key, nickname, pcId, level, gearScore, combatPower,
            CharacterId: dbid,
            Legion: string.IsNullOrWhiteSpace(guildName) ? null : guildName,
            ServerId: bornServerId);
    }

    /// <summary>Lê um membro de aliança/raid (<c>ForceInfo_NT</c>, <c>ForceAddMember_NT</c>, <c>ForceReconnectMember_NT</c>).</summary>
    public static PartyMemberEvent? ReadForceMember(ref FieldReader r, int groupIndex = 0)
    {
        var flags = r.U8();
        r.U8();                                   // number
        var key = r.I32();
        var bornServerId = r.U16();
        r.U16();                                  // currentServerId
        r.Text();                                 // gameAccountId
        var dbid = r.I64();
        var nickname = r.Text();
        var pcId = r.I32();
        r.Varint64(); r.Varint64();               // hp, hpMax
        r.I64();                                  // mapKey
        r.I32();                                  // subzoneId
        r.Bool();                                 // live
        var guildName = (flags & 0x01) != 0 ? r.Text() : string.Empty;
        if ((flags & 0x02) != 0) r.I32();         // guildEmblemId
        var level = r.I32();
        r.I32();                                  // conquerorLevel
        r.Bool();                                 // login
        var gearScore = r.I32();                  // equipItemLevel
        r.SkipVec3();                             // posição
        var combatPower = r.I64();
        r.U8();                                   // networkLatencyState

        if (r.Failed || key < 0 || nickname.Length is < 2 or > 32) return null;
        if (level is < 1 or > 200 || gearScore < 0 || combatPower < 0) return null;

        return new PartyMemberEvent(
            key, nickname, pcId, level, gearScore, combatPower,
            CharacterId: dbid,
            Legion: string.IsNullOrWhiteSpace(guildName) ? null : guildName,
            ServerId: bornServerId,
            GroupIndex: groupIndex);
    }

    /// <summary>Lê uma sub-party de Force (<c>ForceAddParty_NT</c> / <c>ForceInfo_NT</c>).</summary>
    public static bool ReadForceSubParty(ref FieldReader r, List<PartyMemberEvent> target)
    {
        r.I64();                                  // key
        var groupNumber = r.U8();
        r.I32();                                  // limitMember
        var count = r.Varint();
        if (r.Failed || count is < 0 or > 12) return false;
        for (var i = 0; i < count; i++)
        {
            if (ReadForceMember(ref r, groupNumber) is not { } m) return false;
            target.Add(m);
        }
        return !r.Failed;
    }

    /// <summary>Lê um membro de sala do Party Finder (<c>DungeonRoomInfo_NT</c> / <c>DungeonRoomAddMember_NT</c>).</summary>
    public static bool TryReadRoomMember(ref FieldReader r, out DungeonRoomMemberEvent? member)
    {
        member = null;
        var flags = r.U8();
        r.U8();                                   // number (slot)
        var dbid = r.I64();
        var nickname = r.Text();
        var pcId = r.I32();
        var level = r.I32();
        if ((flags & 0x01) != 0) r.I32();         // conquerorLevel
        var gearScore = r.I32();                  // equipItemLevel
        var ready = (flags & 0x02) != 0 && r.Bool();
        r.Bool();                                 // login
        var bornServerId = (flags & 0x04) != 0 ? r.U16() : (ushort)0;
        if ((flags & 0x08) != 0) r.U16();         // currentServerId
        var partyRole = r.U8();
        var combatPower = r.I64();

        var ticketCount = r.Varint();             // contentsTickets: map<u8, i32>
        if (r.Failed || ticketCount is < 0 or > 64) return false;
        for (var i = 0; i < ticketCount; i++)
        {
            r.U8();
            r.I32();
        }

        if ((flags & 0x10) != 0) r.I64();         // rebirthMyselfItemCount
        r.U8();                                   // mentoringRole
        r.U8();                                   // networkLatencyState

        if (r.Failed) return false;

        // Slots vazios na sala vêm com dbid == 0: são válidos no wire e apenas filtrados da lista.
        if (dbid == 0) return true;
        if (nickname.Length is < 2 or > 32 || level is < 1 or > 200 || gearScore < 0 || combatPower < 0)
            return false;

        member = new DungeonRoomMemberEvent(
            dbid, nickname, pcId, level, gearScore, combatPower, ready, bornServerId, partyRole);
        return true;
    }
}

// =================================================================================================
// Party (grupo de 4 jogadores)
// =================================================================================================

/// <summary>Decodificador 0x0D92 (PartyAddMember_NT) e 0x2292 (PartyReconnectMember_NT): um membro.</summary>
public sealed class PartyMemberRecordDecoder(ushort opcode) : IPacketRecordDecoder
{
    public ushort Opcode { get; } = opcode;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var reader = new FieldReader(body);
        if (PartyMemberReader.ReadPartyMember(ref reader) is { } membro)
            sink.EmitPartyRoster(new PartyRosterEvent([membro], Complete: false));
    }
}

/// <summary>Decodificador 0x0092 (PartyInfo_NT): grupo inteiro (incluindo listas opcionais de marcadores).</summary>
public sealed class PartyInfoRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x0092;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var flags = r.U8();

        r.I64();                                  // key do grupo
        var leaderDbid = r.I64();
        r.I32();                                  // limitMember
        r.U8(); r.U8(); r.U8(); r.U8();           // tipos de distribuição e de entrada

        if ((flags & 0x01) != 0) PartyAuxReaders.SkipFocusTarget(ref r);
        if ((flags & 0x02) != 0 && !PartyAuxReaders.SkipTargetMarkers(ref r)) return;
        if ((flags & 0x04) != 0 && !PartyAuxReaders.SkipWorldMarkers(ref r)) return;
        if ((flags & 0x08) != 0 && !PartyAuxReaders.SkipScanList(ref r)) return;

        var count = r.Varint();
        if (r.Failed || count is < 1 or > 12) return;

        var membros = new List<PartyMemberEvent>(count);
        for (var i = 0; i < count; i++)
        {
            if (PartyMemberReader.ReadPartyMember(ref r) is not { } membro) return;
            membros.Add(membro);
        }

        sink.EmitPartyRoster(new PartyRosterEvent(membros, Complete: true, LeaderCharacterId: leaderDbid));
    }
}

/// <summary>Decodificador 0x1C92 (PartyUpdateMemberStatus_NT) e 0x2C96 (ForceUpdateMemberStatus_NT).</summary>
public sealed class PartyMemberStatusRecordDecoder(ushort opcode) : IPacketRecordDecoder
{
    public ushort Opcode { get; } = opcode;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var dbid = r.I64();
        var pcId = r.I32();
        r.I64();                                  // mapKey
        r.I32();                                  // subzoneId
        r.SkipVec3();                             // pos
        var level = r.I32();
        r.I32();                                  // conquerorLevel
        var gearScore = r.I32();                  // equipItemLevel
        var guildName = r.Text();
        r.I32();                                  // guildEmblemId
        r.Bool();                                 // canTakeDropItem
        var combatPower = r.I64();
        r.U8();                                   // networkLatencyState

        if (r.Failed || dbid == 0 || level is < 1 or > 200 || gearScore < 0 || combatPower < 0) return;

        sink.EmitPartyMemberStatus(new PartyMemberStatusEvent(
            dbid, pcId, level, gearScore, combatPower,
            string.IsNullOrWhiteSpace(guildName) ? null : guildName));
    }
}

/// <summary>Decodificador 0x1192 (PartyNewLeader_NT): troca de líder do grupo.</summary>
public sealed class PartyLeaderRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x1192;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var leaderDbid = r.I64();
        if (!r.Failed && leaderDbid != 0)
            sink.EmitPartyLeaderChanged(new PartyLeaderChangedEvent(leaderDbid));
    }
}

/// <summary>Decodificador 0x1392 (PartyLeave_RS) e 0x0C96 (ForceLeave_RS): resposta de saída (result == 0).</summary>
public sealed class PartyLeaveResultRecordDecoder(ushort opcode) : IPacketRecordDecoder
{
    public ushort Opcode { get; } = opcode;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var result = r.U16();
        if (!r.Failed && result == 0)
            sink.EmitPartyLeft(new PartyLeftEvent());
    }
}

/// <summary>Decodificadores de saída/expulsão/dissolução de grupo ou aliança.</summary>
public sealed class PartyLeaveRecordDecoder(ushort opcode) : IPacketRecordDecoder
{
    public ushort Opcode { get; } = opcode;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink) =>
        sink.EmitPartyLeft(new PartyLeftEvent());
}

// =================================================================================================
// Force / Alliance (raids de 8+ jogadores)
// =================================================================================================

/// <summary>Decodificador 0x0296 (ForceInfo_NT): composição completa de uma aliança.</summary>
public sealed class ForceInfoRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x0296;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var flags = r.U8();
        r.I64();                                  // key
        var leaderDbid = r.I64();

        var viceCount = r.Varint();
        if (r.Failed || viceCount is < 0 or > 16) return;
        for (var i = 0; i < viceCount; i++) r.I64();

        r.I32();                                  // limitMember
        r.U8(); r.U8(); r.U8();                   // distribution fields

        if ((flags & 0x01) != 0 && !PartyAuxReaders.SkipTargetMarkers(ref r)) return;
        if ((flags & 0x02) != 0 && !PartyAuxReaders.SkipWorldMarkers(ref r)) return;

        var partyCount = r.Varint();
        if (r.Failed || partyCount is < 1 or > 8) return;

        var membros = new List<PartyMemberEvent>();
        for (var i = 0; i < partyCount; i++)
        {
            if (!PartyMemberReader.ReadForceSubParty(ref r, membros)) return;
        }

        if (membros.Count > 0)
            sink.EmitPartyRoster(new PartyRosterEvent(membros, Complete: true, LeaderCharacterId: leaderDbid));
    }
}

/// <summary>Decodificador 0x0A96 (ForceAddMember_NT) e 0x1B96 (ForceReconnectMember_NT).</summary>
public sealed class ForceMemberRecordDecoder(ushort opcode, bool hasLeadingPartyKey) : IPacketRecordDecoder
{
    public ushort Opcode { get; } = opcode;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        if (hasLeadingPartyKey) r.I64();
        if (PartyMemberReader.ReadForceMember(ref r) is { } membro)
            sink.EmitPartyRoster(new PartyRosterEvent([membro], Complete: false));
    }
}

/// <summary>Decodificador 0x1D96 (ForceAddParty_NT) e 0x1E96 (ForceUpdateParties_NT).</summary>
public sealed class ForcePartiesRecordDecoder(ushort opcode, bool isList) : IPacketRecordDecoder
{
    public ushort Opcode { get; } = opcode;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var membros = new List<PartyMemberEvent>();
        if (isList)
        {
            var count = r.Varint();
            if (r.Failed || count is < 1 or > 8) return;
            for (var i = 0; i < count; i++)
                if (!PartyMemberReader.ReadForceSubParty(ref r, membros)) return;
        }
        else
        {
            if (!PartyMemberReader.ReadForceSubParty(ref r, membros)) return;
        }

        if (membros.Count > 0)
            sink.EmitPartyRoster(new PartyRosterEvent(membros, Complete: false));
    }
}

/// <summary>Decodificador 0x2296 (ForceRemoveMember_NT): remove membro da aliança.</summary>
public sealed class ForceRemoveMemberRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x2296;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var memberDbid = r.I64();
        if (!r.Failed && memberDbid != 0)
            sink.EmitPartyMemberRemoved(new PartyMemberRemovedEvent(memberDbid));
    }
}

// =================================================================================================
// Dungeon Room / Party Finder (visualização de GS / CP ao entrar na sala)
// =================================================================================================

/// <summary>Decodificador 0x0297 (DungeonRoomInfo_NT): snapshot completo da sala com GS/CP de cada membro.</summary>
public sealed class DungeonRoomInfoRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x0297;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var roomId = r.I32();
        var title = r.Text();
        r.U8();                                   // kind
        var dungeonId = r.I32();
        var dungeonLevel = r.U8();
        r.U8();                                   // race
        var leaderDbid = r.I64();
        r.Bool();                                 // public (compartilha byte de bit-packing com os membros!)
        r.U8();                                   // joinType
        r.U8();                                   // dungeonState

        var count = r.Varint();
        if (r.Failed || count is < 0 or > 24) return;

        var members = new List<DungeonRoomMemberEvent>(count);
        for (var i = 0; i < count; i++)
        {
            if (!PartyMemberReader.TryReadRoomMember(ref r, out var member)) return;
            if (member is not null) members.Add(member);
        }

        if (members.Count == 0) return;

        sink.EmitDungeonRoomUpdated(new DungeonRoomUpdatedEvent(
            roomId, title, dungeonId, dungeonLevel, leaderDbid, members));
    }
}

/// <summary>Decodificador 0x0B97 (DungeonRoomAddMember_NT): novo jogador entrou na sala.</summary>
public sealed class DungeonRoomAddMemberRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x0B97;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        if (PartyMemberReader.TryReadRoomMember(ref r, out var member) && member is not null)
            sink.EmitDungeonRoomMemberJoined(new DungeonRoomMemberJoinedEvent(member));
    }
}

/// <summary>Decodificador 0x1597 (DungeonRoomReady_RS): confirmação de pronto do próprio jogador.</summary>
public sealed class DungeonRoomReadyResultRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x1597;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var result = r.U16();
        var ready = r.Bool();
        if (!r.Failed && result == 0)
            sink.EmitDungeonRoomReady(new DungeonRoomReadyEvent(null, ready));
    }
}

/// <summary>Decodificador 0x1697 (DungeonRoomReady_NT): mudança de pronto de um membro da sala.</summary>
public sealed class DungeonRoomReadyRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x1697;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var dbid = r.I64();
        var ready = r.Bool();
        if (!r.Failed && dbid != 0)
            sink.EmitDungeonRoomReady(new DungeonRoomReadyEvent(dbid, ready));
    }
}

/// <summary>Decodificador 0x1D97 (DungeonRoomLeave_RS): saída da sala (result == 0).</summary>
public sealed class DungeonRoomLeaveResultRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x1D97;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink)
    {
        var r = new FieldReader(body);
        var result = r.U16();
        if (!r.Failed && result == 0)
            sink.EmitDungeonRoomLeft(new DungeonRoomLeftEvent());
    }
}

/// <summary>Decodificador 0x2A97 (DungeonRoomKickout_NT): expulsão ou encerramento da sala.</summary>
public sealed class DungeonRoomKickoutRecordDecoder : IPacketRecordDecoder
{
    public ushort Opcode => 0x2A97;

    public void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink) =>
        sink.EmitDungeonRoomLeft(new DungeonRoomLeftEvent());
}
