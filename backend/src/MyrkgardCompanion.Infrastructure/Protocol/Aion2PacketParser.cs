using System.Buffers.Binary;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Infrastructure.Protocol;

/// <summary>
/// Contexto de emissão passado aos decodificadores de pacotes do protocolo AION 2.
/// </summary>
public interface IPacketEventSink
{
    void EmitDamage(DamageEvent e);
    void EmitNickname(NicknameDiscoveredEvent e);
    void EmitLocalPlayer(LocalPlayerDiscoveredEvent e);
    void EmitMapEntered(MapEnteredEvent e);
    void EmitEntityPosition(EntityPositionEvent e);
    void EmitPartyRoster(PartyRosterEvent e);
    void EmitPartyMemberStatus(PartyMemberStatusEvent e);
    void EmitPartyMemberRemoved(PartyMemberRemovedEvent e);
    void EmitPartyLeaderChanged(PartyLeaderChangedEvent e);
    void EmitPartyLeft(PartyLeftEvent e);
    void EmitDungeonRoomUpdated(DungeonRoomUpdatedEvent e);
    void EmitDungeonRoomMemberJoined(DungeonRoomMemberJoinedEvent e);
    void EmitDungeonRoomReady(DungeonRoomReadyEvent e);
    void EmitDungeonRoomLeft(DungeonRoomLeftEvent e);
    void EmitMobName(MobNameDiscoveredEvent e);
    void EmitNpcTemplate(NpcTemplateDiscoveredEvent e);
    void EmitSummonDetected(SummonDetectedEvent e);
    void EmitSummonAppeared(SummonAppearedEvent e);
    void EmitNpcAppeared(NpcAppearedEvent e);
    void EmitEntityRemoved(EntityRemovedEvent e);
    void EmitHpUpdate(HpUpdateEvent e);
    void EmitBossSkillCast(BossSkillCastEvent e);
    void EmitBossEnrage(BossEnrageEvent e);
    void EmitServerClock(ServerClockEvent e);
    void EmitPetCollection(PetCollectionEvent e);
    void EmitPetSoulsGained(PetSoulsGainedEvent e);
    void EmitPetLeveledUp(PetLeveledUpEvent e);
    void DispatchEmbeddedRecord(ReadOnlySpan<byte> rawRecord, long timestampMs);
}

/// <summary>Contrato extensível para decodificadores de opcodes individuais do protocolo AION 2.</summary>
public interface IPacketRecordDecoder
{
    ushort Opcode { get; }
    void Decode(ReadOnlySpan<byte> body, long timestampMs, IPacketEventSink sink);
}

/// <summary>
/// Parser próprio (clean-room) do fluxo TCP servidor→cliente do AION 2 (porta padrão 13328 + túneis VPN/proxy).
/// Isola streams por tupla (srcPort, dstPort, device), remonta quadros varint/LZ4 e despacha opcodes
/// para decodificadores registrados.
/// </summary>
public sealed class Aion2PacketParser : IPacketParser, IPacketEventSink
{
    public const ushort DefaultGamePort = 13328;
    public const string GamePortEnvVar = "MYRKGARD_GAME_PORT";

    private const int ProbeByteBudget = 32 * 1024;
    private const int MaxBatchDepth = 3;

    private readonly ILogger<Aion2PacketParser> _logger;
    private readonly ushort _configuredGamePort;
    private readonly ConcurrentDictionary<(ushort Src, ushort Dst, string Device), StreamState> _streams = new();
    private readonly Dictionary<ushort, IPacketRecordDecoder> _decoders = new();
    private string? _lockedDevice;
    private long _framesDecoded;
    private long _decodedHits;
    private long _unknownOpcodes;
    private int _currentDepth;
    private bool _strongEventEmitted;

    public Aion2PacketParser(ILogger<Aion2PacketParser> logger, IEnumerable<IPacketRecordDecoder>? decoders = null)
    {
        _logger = logger;
        _configuredGamePort = ushort.TryParse(Environment.GetEnvironmentVariable(GamePortEnvVar), out var envPort) && envPort > 0
            ? envPort
            : DefaultGamePort;

        if (decoders is not null)
        {
            foreach (var decoder in decoders)
                _decoders[decoder.Opcode] = decoder;
        }
    }

    public long FramesDecoded => Interlocked.Read(ref _framesDecoded);
    public long DecodedHits => Interlocked.Read(ref _decodedHits);
    public long UnknownOpcodes => Interlocked.Read(ref _unknownOpcodes);
    public string? LockedDevice => _lockedDevice;

    public event EventHandler<DamageEvent>? DamageEventParsed;
    public event EventHandler<NicknameDiscoveredEvent>? NicknameDiscovered;
    public event EventHandler<LocalPlayerDiscoveredEvent>? LocalPlayerDiscovered;
    public event EventHandler<MapEnteredEvent>? MapEntered;
    public event EventHandler<EntityPositionEvent>? EntityPositionUpdated;
    public event EventHandler<PartyRosterEvent>? PartyRosterReceived;
    public event EventHandler<PartyMemberStatusEvent>? PartyMemberStatusUpdated;
    public event EventHandler<PartyMemberRemovedEvent>? PartyMemberRemoved;
    public event EventHandler<PartyLeaderChangedEvent>? PartyLeaderChanged;
    public event EventHandler<PartyLeftEvent>? PartyLeft;
    public event EventHandler<DungeonRoomUpdatedEvent>? DungeonRoomUpdated;
    public event EventHandler<DungeonRoomMemberJoinedEvent>? DungeonRoomMemberJoined;
    public event EventHandler<DungeonRoomReadyEvent>? DungeonRoomReadyChanged;
    public event EventHandler<DungeonRoomLeftEvent>? DungeonRoomLeft;
    public event EventHandler<MobNameDiscoveredEvent>? MobNameDiscovered;
    public event EventHandler<NpcTemplateDiscoveredEvent>? NpcTemplateDiscovered;
    public event EventHandler<SummonDetectedEvent>? SummonDetected;
    public event EventHandler<SummonAppearedEvent>? SummonAppeared;
    public event EventHandler<NpcAppearedEvent>? NpcAppeared;
    public event EventHandler<EntityRemovedEvent>? EntityRemoved;
    public event EventHandler<HpUpdateEvent>? HpUpdateEventParsed;
    public event EventHandler<BossSkillCastEvent>? BossSkillCastEventParsed;
    public event EventHandler<BossEnrageEvent>? BossEnrageDetected;
    public event EventHandler<ServerClockEvent>? ServerClockDiscovered;
    public event EventHandler<PetCollectionEvent>? PetCollectionReceived;
    public event EventHandler<PetSoulsGainedEvent>? PetSoulsGained;
    public event EventHandler<PetLeveledUpEvent>? PetLeveledUp;

    public void RegisterDecoder(IPacketRecordDecoder decoder) => _decoders[decoder.Opcode] = decoder;

    public void ProcessPayload(CapturedPayload payload) =>
        ProcessPayload(payload, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    /// <summary>Processa um payload com timestamp explícito (usado também no replay offline de arquivos `.mcap`).</summary>
    public void ProcessPayload(CapturedPayload payload, long timestampMs)
    {
        if (payload.Payload.Length == 0) return;

        // Evita contagem duplicada quando o tráfego passa simultaneamente por NIC física e túnel/loopback.
        if (_lockedDevice is not null && !string.Equals(_lockedDevice, payload.DeviceName, StringComparison.Ordinal))
            return;

        var isKnownGamePort = payload.SourcePort == _configuredGamePort || payload.DestinationPort == _configuredGamePort;
        var key = (payload.SourcePort, payload.DestinationPort, payload.DeviceName);
        var state = _streams.GetOrAdd(key, _ => new StreamState(isKnownGamePort));
        if (state.Ignored) return;

        state.BytesSeen += payload.Payload.Length;
        state.Reassembler.Append(payload.Payload);

        var frames = state.Reassembler.DrainFrames();
        if (frames.Count == 0)
        {
            if (!state.Confirmed && state.BytesSeen >= ProbeByteBudget)
            {
                state.Ignored = true;
                state.Reassembler.Reset();
            }
            return;
        }

        foreach (var frame in frames)
        {
            Interlocked.Increment(ref _framesDecoded);
            if (DispatchRawRecord(frame, timestampMs, depth: 0))
                state.StrongHits++;
        }

        if (isKnownGamePort)
        {
            // Na porta real do jogo (13328), basta 1 evento estrutural válido para travar a interface
            // e evitar duplicação com túneis/loopback.
            if (state.StrongHits >= 1)
            {
                state.Confirmed = true;
                TryLockDevice(payload);
            }
        }
        else if (!state.Confirmed)
        {
            // Em portas desconhecidas (ex.: VPN/proxy em loopback), exige múltiplos eventos estruturais
            // reais do jogo antes de travar a interface — tráfego HTTP/JSON/IPC local nunca dispara isso.
            if (state.StrongHits >= 3)
            {
                state.Confirmed = true;
                TryLockDevice(payload);
            }
            else if (state.BytesSeen >= ProbeByteBudget && state.StrongHits == 0)
            {
                state.Ignored = true;
                state.Reassembler.Reset();
            }
        }
    }

    public void ResetEntityLife(int entityId)
    {
        // Ponto de extensão para limpar caches por entidade quando um NPC/invocação despawna.
    }

    public void DispatchEmbeddedRecord(ReadOnlySpan<byte> rawRecord, long timestampMs)
    {
        if (_currentDepth >= MaxBatchDepth) return;
        DispatchRawRecord(rawRecord, timestampMs, _currentDepth + 1);
    }

    private void TryLockDevice(CapturedPayload payload)
    {
        if (Interlocked.CompareExchange(ref _lockedDevice, payload.DeviceName, null) is null)
        {
            _logger.LogInformation("Stream AION 2 confirmado em {Device} ({Src}->{Dst})",
                payload.DeviceName, payload.SourcePort, payload.DestinationPort);
        }
    }

    private bool DispatchRawRecord(ReadOnlySpan<byte> rawRecord, long timestampMs, int depth)
    {
        var offset = 0;
        if (!VarintReader.TryReadUInt32(rawRecord, ref offset, out _))
            return false;

        if (offset + 2 > rawRecord.Length)
            return false;

        var opcode = BinaryPrimitives.ReadUInt16BigEndian(rawRecord.Slice(offset, 2));
        if (opcode == 0x0036)
            return false; // delimitador/keepalive padrão AION 2 (0x06 0x00 0x36)

        var body = rawRecord[(offset + 2)..];
        if (_decoders.TryGetValue(opcode, out var decoder))
        {
            Interlocked.Increment(ref _decodedHits);
            var prevDepth = _currentDepth;
            var prevEmitted = _strongEventEmitted;
            _currentDepth = depth;
            if (depth == 0) _strongEventEmitted = false;
            try
            {
                decoder.Decode(body, timestampMs, this);
            }
            catch (Exception ex)
            {
                _logger.LogTrace(ex, "Erro decodificando opcode 0x{Op:X4}", opcode);
            }
            finally
            {
                _currentDepth = prevDepth;
            }
            var emitted = _strongEventEmitted;
            if (depth > 0) _strongEventEmitted = prevEmitted || emitted;
            return emitted;
        }

        Interlocked.Increment(ref _unknownOpcodes);
        if (_logger.IsEnabled(LogLevel.Trace))
            _logger.LogTrace("Opcode não mapeado 0x{Op:X4} ({Len} bytes)", opcode, body.Length);

        return false;
    }

    public void EmitDamage(DamageEvent e) { _strongEventEmitted = true; DamageEventParsed?.Invoke(this, e); }
    public void EmitNickname(NicknameDiscoveredEvent e) { _strongEventEmitted = true; NicknameDiscovered?.Invoke(this, e); }
    public void EmitLocalPlayer(LocalPlayerDiscoveredEvent e) { _strongEventEmitted = true; LocalPlayerDiscovered?.Invoke(this, e); }
    public void EmitMapEntered(MapEnteredEvent e) { _strongEventEmitted = true; MapEntered?.Invoke(this, e); }
    public void EmitEntityPosition(EntityPositionEvent e) => EntityPositionUpdated?.Invoke(this, e);
    public void EmitPartyRoster(PartyRosterEvent e) { _strongEventEmitted = true; PartyRosterReceived?.Invoke(this, e); }
    public void EmitPartyMemberStatus(PartyMemberStatusEvent e) { _strongEventEmitted = true; PartyMemberStatusUpdated?.Invoke(this, e); }
    public void EmitPartyMemberRemoved(PartyMemberRemovedEvent e) => PartyMemberRemoved?.Invoke(this, e);
    public void EmitPartyLeaderChanged(PartyLeaderChangedEvent e) => PartyLeaderChanged?.Invoke(this, e);
    public void EmitPartyLeft(PartyLeftEvent e) => PartyLeft?.Invoke(this, e);
    public void EmitDungeonRoomUpdated(DungeonRoomUpdatedEvent e) { _strongEventEmitted = true; DungeonRoomUpdated?.Invoke(this, e); }
    public void EmitDungeonRoomMemberJoined(DungeonRoomMemberJoinedEvent e) { _strongEventEmitted = true; DungeonRoomMemberJoined?.Invoke(this, e); }
    public void EmitDungeonRoomReady(DungeonRoomReadyEvent e) => DungeonRoomReadyChanged?.Invoke(this, e);
    public void EmitDungeonRoomLeft(DungeonRoomLeftEvent e) => DungeonRoomLeft?.Invoke(this, e);
    public void EmitMobName(MobNameDiscoveredEvent e) { _strongEventEmitted = true; MobNameDiscovered?.Invoke(this, e); }
    public void EmitNpcTemplate(NpcTemplateDiscoveredEvent e) { _strongEventEmitted = true; NpcTemplateDiscovered?.Invoke(this, e); }
    public void EmitSummonDetected(SummonDetectedEvent e) { _strongEventEmitted = true; SummonDetected?.Invoke(this, e); }
    public void EmitSummonAppeared(SummonAppearedEvent e) { _strongEventEmitted = true; SummonAppeared?.Invoke(this, e); }
    public void EmitNpcAppeared(NpcAppearedEvent e) { _strongEventEmitted = true; NpcAppeared?.Invoke(this, e); }
    public void EmitEntityRemoved(EntityRemovedEvent e) => EntityRemoved?.Invoke(this, e);
    public void EmitHpUpdate(HpUpdateEvent e) { _strongEventEmitted = true; HpUpdateEventParsed?.Invoke(this, e); }
    public void EmitBossSkillCast(BossSkillCastEvent e) { _strongEventEmitted = true; BossSkillCastEventParsed?.Invoke(this, e); }
    public void EmitBossEnrage(BossEnrageEvent e) { _strongEventEmitted = true; BossEnrageDetected?.Invoke(this, e); }
    public void EmitServerClock(ServerClockEvent e) { _strongEventEmitted = true; ServerClockDiscovered?.Invoke(this, e); }
    public void EmitPetCollection(PetCollectionEvent e) { _strongEventEmitted = true; PetCollectionReceived?.Invoke(this, e); }
    public void EmitPetSoulsGained(PetSoulsGainedEvent e) { _strongEventEmitted = true; PetSoulsGained?.Invoke(this, e); }
    public void EmitPetLeveledUp(PetLeveledUpEvent e) { _strongEventEmitted = true; PetLeveledUp?.Invoke(this, e); }

    private sealed class StreamState(bool confirmed)
    {
        public GameStreamReassembler Reassembler { get; } = new();
        public bool Confirmed { get; set; } = confirmed;
        public bool Ignored { get; set; }
        public long BytesSeen { get; set; }
        public int StrongHits { get; set; }
    }
}
