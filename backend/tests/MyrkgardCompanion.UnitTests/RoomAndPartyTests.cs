using Microsoft.Extensions.Logging.Abstractions;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Infrastructure.Data;
using MyrkgardCompanion.Infrastructure.Localization;
using MyrkgardCompanion.Infrastructure.Protocol;
using MyrkgardCompanion.Infrastructure.Protocol.Decoders;
using Xunit;
using PacketWriter = MyrkgardCompanion.UnitTests.PartyDecoderTests.PacketWriter;

namespace MyrkgardCompanion.UnitTests;

/// <summary>
/// Testes de decodificação de sala (DungeonRoom*_NT/RS), aliança (Force*_NT),
/// listas opcionais em PartyInfo_NT, bit-packing de booleanos e ciclo de vida do PartyService.
/// </summary>
public sealed class RoomAndPartyTests
{
    private static void WriteRoomMember(
        PacketWriter w,
        byte slot,
        long dbid,
        string nick,
        int pcId,
        int level,
        int gs,
        long cp,
        bool ready,
        ushort bornServer = 1001)
    {
        byte flags = 0x02 | 0x04; // ready + bornServerId
        w.U8(flags);
        w.U8(slot);
        w.I64(dbid);
        w.Text(nick);
        w.I32(pcId);
        w.I32(level);
        w.I32(gs);
        w.Bool(ready);
        w.Bool(true); // login
        w.U16(bornServer);
        w.U8(1); // partyRole
        w.I64(cp);
        w.Varint(1); // contentsTickets count
        w.U8(0);
        w.I32(3);
        w.U8(0); // mentoringRole
        w.U8(1); // networkLatencyState
    }

    private static void WriteForceMember(PacketWriter w, int key, long dbid, string nick, int pcId, int level, int gs, long cp, string? legion = null)
    {
        byte flags = string.IsNullOrEmpty(legion) ? (byte)0x00 : (byte)0x01;
        w.U8(flags);
        w.U8(1);
        w.I32(key);
        w.U16(1001);
        w.U16(1001);
        w.Text("acct");
        w.I64(dbid);
        w.Text(nick);
        w.I32(pcId);
        w.Varint(25000); w.Varint(25000);
        w.I64(1110);
        w.I32(0);
        w.Bool(true); // live
        if (!string.IsNullOrEmpty(legion)) w.Text(legion);
        w.I32(level);
        w.I32(0);
        w.Bool(true); // login
        w.I32(gs);
        w.F32(10); w.F32(20); w.F32(30);
        w.I64(cp);
        w.U8(0);
    }

    [Fact]
    public void DungeonRoomInfo_DecodesMultipleMembersWithBitPackedBooleansAndFiltersEmptySlots()
    {
        var w = new PacketWriter();
        w.I32(8841);                           // roomId
        w.Text("Templo 2500+ fast");           // title
        w.U8(1);                               // kind
        w.I32(3010);                           // dungeonId
        w.U8(2);                               // dungeonLevel
        w.U8(1);                               // race
        w.I64(1001);                           // leaderDbid
        w.Bool(true);                          // public (bit 0 do byte de bit-packing)
        w.U8(0);                               // joinType
        w.U8(0);                               // dungeonState
        w.Varint(5);                           // 4 membros + 1 slot vazio (9+ bools totais -> cruza limite de 8 bits!)

        WriteRoomMember(w, 0, 1001, "Ninthara", 25, 45, 2680, 4_650_000, ready: true);
        WriteRoomMember(w, 1, 1002, "Kaelen", 5, 45, 2540, 4_120_000, ready: false);
        WriteRoomMember(w, 2, 1003, "Lyra", 29, 45, 2490, 3_810_000, ready: true);
        WriteRoomMember(w, 3, 1004, "Vex", 17, 45, 2610, 4_400_000, ready: true);
        WriteRoomMember(w, 4, 0, "", 0, 0, 0, 0, ready: false); // slot vazio (dbid == 0)

        w.Varint(0);                           // affixes
        w.U8(0);                               // reason

        var sink = new PositionDecoderTests.CollectingSink();
        new DungeonRoomInfoRecordDecoder().Decode(w.ToArray(), 0, sink);

        var room = Assert.Single(sink.Rooms);
        Assert.Equal(8841, room.RoomId);
        Assert.Equal("Templo 2500+ fast", room.Title);
        Assert.Equal(1001, room.LeaderCharacterId);
        Assert.Equal(4, room.Members.Count);

        Assert.Equal("Ninthara", room.Members[0].Nickname);
        Assert.Equal(2680, room.Members[0].GearScore);
        Assert.Equal(4_650_000, room.Members[0].CombatPower);
        Assert.True(room.Members[0].IsReady);
        Assert.Equal(JobClass.Sorcerer, JobClassExtensions.FromPcId(room.Members[0].ClassId));

        Assert.Equal("Kaelen", room.Members[1].Nickname);
        Assert.False(room.Members[1].IsReady);
        Assert.Equal(JobClass.Gladiator, JobClassExtensions.FromPcId(room.Members[1].ClassId));

        Assert.Equal("Vex", room.Members[3].Nickname);
        Assert.Equal(2610, room.Members[3].GearScore);
        Assert.Equal(4_400_000, room.Members[3].CombatPower);
        Assert.True(room.Members[3].IsReady);
        Assert.Equal(JobClass.Assassin, JobClassExtensions.FromPcId(room.Members[3].ClassId));
    }

    [Fact]
    public void DungeonRoomIncrementalPackets_DecodeJoinReadyAndLeave()
    {
        var sink = new PositionDecoderTests.CollectingSink();

        var join = new PacketWriter();
        WriteRoomMember(join, 2, 2005, "Soraia", 13, 45, 2595, 4_300_000, ready: false);
        new DungeonRoomAddMemberRecordDecoder().Decode(join.ToArray(), 0, sink);

        var joined = Assert.Single(sink.RoomJoins).Member;
        Assert.Equal("Soraia", joined.Nickname);
        Assert.Equal(2595, joined.GearScore);
        Assert.Equal(4_300_000, joined.CombatPower);
        Assert.Equal(JobClass.Ranger, JobClassExtensions.FromPcId(joined.ClassId));

        var readyNt = new PacketWriter();
        readyNt.I64(2005);
        readyNt.Bool(true);
        new DungeonRoomReadyRecordDecoder().Decode(readyNt.ToArray(), 0, sink);
        Assert.Equal(2005, sink.RoomReadies[0].CharacterId);
        Assert.True(sink.RoomReadies[0].IsReady);

        var readyRs = new PacketWriter();
        readyRs.U16(0);
        readyRs.Bool(true);
        new DungeonRoomReadyResultRecordDecoder().Decode(readyRs.ToArray(), 0, sink);
        Assert.Null(sink.RoomReadies[1].CharacterId);
        Assert.True(sink.RoomReadies[1].IsReady);

        var leaveRs = new PacketWriter();
        leaveRs.U16(0);
        new DungeonRoomLeaveResultRecordDecoder().Decode(leaveRs.ToArray(), 0, sink);
        new DungeonRoomKickoutRecordDecoder().Decode([1], 0, sink);
        Assert.Equal(2, sink.RoomLeftCount);
    }

    [Fact]
    public void PartyInfo_WithOptionalFocusAndMarkers_StillDecodesMembers()
    {
        var w = new PacketWriter();
        w.U8(0x01 | 0x02 | 0x04);              // focusTarget + targetMarkers + worldMarkers
        w.I64(99L);                            // key
        w.I64(501L);                           // leaderDbid
        w.I32(4);                              // limitMember
        w.U8(0); w.U8(0); w.U8(0); w.U8(0);

        // focusTarget (Zi)
        w.U8(0x01); w.I32(777); w.I32(2); w.I32(1);
        // targetMarkerList (1 x Ei)
        w.Varint(1); w.U8(0x00); w.U8(1); w.I32(777); w.Text("Boss");
        // worldMarkerList (1 x Di — usa bit 0 do byte de bit-packing!)
        w.Varint(1); w.U8(2); w.I32(1110); w.F32(1); w.F32(2); w.F32(3); w.Bool(true);

        // 1 membro de party (usa bits 1, 2, 3 do mesmo byte de bit-packing!)
        w.Varint(1);
        w.U8(0x01);                            // guildName presente
        w.U8(0);
        w.I32(4001);
        w.U16(1); w.U16(1);
        w.Text("acct");
        w.I64(501L);
        w.Text("Alden");
        w.I32(5);                              // Templar
        w.Varint(40000); w.Varint(40000);
        for (var i = 0; i < 6; i++) w.I32(100);
        w.I64(1110); w.I32(0);
        w.F32(0); w.F32(0); w.F32(0);
        w.Bool(true);                          // live
        w.Text("Myrkgard");                    // guildName
        w.I32(45); w.I32(0); w.I32(2710);
        w.Bool(true);                          // canTakeDropItem
        w.Bool(true);                          // login
        w.I64(4_890_000);
        w.U8(0);

        var sink = new PositionDecoderTests.CollectingSink();
        new PartyInfoRecordDecoder().Decode(w.ToArray(), 0, sink);

        var roster = Assert.Single(sink.Rosters);
        var m = Assert.Single(roster.Members);
        Assert.Equal("Alden", m.Nickname);
        Assert.Equal("Myrkgard", m.Legion);
        Assert.Equal(2710, m.GearScore);
        Assert.Equal(4_890_000, m.CombatPower);
    }

    [Fact]
    public void ForceInfo_DecodesMultiPartyRaidMembers()
    {
        var w = new PacketWriter();
        w.U8(0x00);
        w.I64(700L);
        w.I64(9001L);
        w.Varint(0); // vice leaders
        w.I32(8);
        w.U8(0); w.U8(0); w.U8(0);
        w.Varint(2); // 2 sub-parties

        // Sub-party 0
        w.I64(1L); w.U8(0); w.I32(4); w.Varint(1);
        WriteForceMember(w, 6001, 9001, "Ragnar", 5, 45, 2650, 4_700_000, "Myrkgard");

        // Sub-party 1
        w.I64(2L); w.U8(1); w.I32(4); w.Varint(1);
        WriteForceMember(w, 6002, 9002, "Freya", 33, 45, 2580, 4_250_000, "Myrkgard");

        var sink = new PositionDecoderTests.CollectingSink();
        new ForceInfoRecordDecoder().Decode(w.ToArray(), 0, sink);

        var roster = Assert.Single(sink.Rosters);
        Assert.Equal(2, roster.Members.Count);
        Assert.Equal(0, roster.Members[0].GroupIndex);
        Assert.Equal(1, roster.Members[1].GroupIndex);
        Assert.Equal(4_250_000, roster.Members[1].CombatPower);
        Assert.Equal(JobClass.Chanter, JobClassExtensions.FromPcId(roster.Members[1].ClassId));
    }

    [Fact]
    public void PartyService_TracksRoomLifecycleAndEnrichesDpsCalculatorWithGsAndCp()
    {
        var parser = new Aion2PacketParser(NullLogger<Aion2PacketParser>.Instance);
        var store = new CombatDataStore();
        store.SetLocalPlayer(101, "Ninthara");
        var party = new PartyService(parser, store);

        // 1. Entra na sala do Party Finder
        parser.EmitDungeonRoomUpdated(new DungeonRoomUpdatedEvent(
            RoomId: 50,
            Title: "Santuário +2500",
            DungeonId: 3010,
            DungeonLevel: 1,
            LeaderCharacterId: 1001,
            Members:
            [
                new DungeonRoomMemberEvent(1001, "Ninthara", 25, 45, 2600, 4_500_000, IsReady: true),
                new DungeonRoomMemberEvent(1002, "Kaelen", 5, 45, 2400, 3_900_000, IsReady: false),
            ]));

        var room = party.GetActiveRoomSnapshot();
        Assert.NotNull(room);
        Assert.True(room!.IsRoom);
        Assert.Equal(2, room.Members.Count);
        Assert.Equal(2500, room.AverageGearScore);
        Assert.Equal(4_200_000, room.AverageCombatPower);

        // 2. Kaelen marca Pronto
        parser.EmitDungeonRoomReady(new DungeonRoomReadyEvent(1002, true));
        Assert.All(party.GetActiveRoomSnapshot()!.Members, m => Assert.True(m.IsReady));

        // 3. Grupo se forma e entra no mapa da dungeon -> sala fecha automaticamente e grupo fica ativo
        parser.EmitPartyRoster(new PartyRosterEvent(
            [
                new PartyMemberEvent(101, "Ninthara", 25, 45, 2600, 4_500_000, CharacterId: 1001),
                new PartyMemberEvent(102, "Kaelen", 5, 45, 2400, 3_900_000, CharacterId: 1002),
            ],
            Complete: true,
            LeaderCharacterId: 1001));
        parser.EmitMapEntered(new MapEnteredEvent(3010, 0, 0, 0));

        Assert.Null(party.GetActiveRoomSnapshot());
        var active = party.GetActiveRosterSnapshot();
        Assert.False(active.IsRoom);
        Assert.Equal(2, active.Members.Count);

        // 4. Atualização de equipamento no meio da dungeon atualiza GS/CP no roster e no DPS
        parser.EmitPartyMemberStatus(new PartyMemberStatusEvent(1002, 5, 45, 2550, 4_200_000, "Myrkgard"));

        // 5. DpsCalculatorService já traz GS e CP direto no PlayerStatistics!
        var loc = new LocalizationService();
        var paths = new GameDataPathResolver(new CompanionOptions { DataDirectory = Path.Combine(Path.GetTempPath(), "no-data-" + Guid.NewGuid()) });
        var skills = new JsonSkillRepository(paths, loc, NullLogger<JsonSkillRepository>.Instance);
        var mobs = new JsonMobRepository(paths, loc, NullLogger<JsonMobRepository>.Instance);
        var calc = new DpsCalculatorService(store, skills, mobs);

        store.AppendDamageEvent(new DamageEvent { Timestamp = 1000, ActorId = 101, TargetId = 900, Damage = 10000, SkillCode = 15010000 });
        store.AppendDamageEvent(new DamageEvent { Timestamp = 3000, ActorId = 102, TargetId = 900, Damage = 8000, SkillCode = 11010000 });

        var snap = calc.CalculateDps();
        Assert.Equal(2600, snap.PlayerStats[101].GearScore);
        Assert.Equal(4_500_000, snap.PlayerStats[101].CombatPower);
        Assert.Equal(2550, snap.PlayerStats[102].GearScore);
        Assert.Equal(4_200_000, snap.PlayerStats[102].CombatPower);

        // 6. Sair do grupo limpa o roster
        parser.EmitPartyLeft(new PartyLeftEvent());
        Assert.False(party.GetActiveRosterSnapshot().HasMembers);
    }

    [Theory]
    [InlineData(0, JobClass.Unknown)]
    [InlineData(1, JobClass.Unknown)]
    [InlineData(4, JobClass.Unknown)]
    [InlineData(5, JobClass.Gladiator)]
    [InlineData(8, JobClass.Gladiator)]
    [InlineData(9, JobClass.Templar)]
    [InlineData(12, JobClass.Templar)]
    [InlineData(13, JobClass.Ranger)]
    [InlineData(16, JobClass.Ranger)]
    [InlineData(17, JobClass.Assassin)]
    [InlineData(20, JobClass.Assassin)]
    [InlineData(21, JobClass.Spiritmaster)]
    [InlineData(24, JobClass.Spiritmaster)]
    [InlineData(25, JobClass.Sorcerer)]
    [InlineData(28, JobClass.Sorcerer)]
    [InlineData(29, JobClass.Cleric)]
    [InlineData(32, JobClass.Cleric)]
    [InlineData(33, JobClass.Chanter)]
    [InlineData(36, JobClass.Chanter)]
    [InlineData(37, JobClass.Fighter)]
    [InlineData(40, JobClass.Fighter)]
    [InlineData(41, JobClass.Unknown)]
    public void FromPcId_MapsAllNinePlayableClassesWithOffsetFive(int pcId, JobClass expected)
    {
        Assert.Equal(expected, JobClassExtensions.FromPcId(pcId));
    }
}
