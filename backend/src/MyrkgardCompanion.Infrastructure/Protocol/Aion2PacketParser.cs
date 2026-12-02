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
            var hit = DispatchRawRecord(frame, timestampMs, depth: 0);
            if (hit)
                state.ValidHits++;
        }

        if (!state.Confirmed)
        {
            if (state.ValidHits >= 2)
            {
                state.Confirmed = true;
                TryLockDevice(payload);
            }
            else if (state.BytesSeen >= ProbeByteBudget && state.ValidHits == 0)
            {
                state.Ignored = true;
                state.Reassembler.Reset();
            }
        }
        else if (_lockedDevice is null && (isKnownGamePort || state.ValidHits > 0))
        {
            TryLockDevice(payload);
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
            return true; // delimitador/keepalive padrão AION 2 (0x06 0x00 0x36)

        var body = rawRecord[(offset + 2)..];
        if (_decoders.TryGetValue(opcode, out var decoder))
        {
            Interlocked.Increment(ref _decodedHits);
            var prevDepth = _currentDepth;
            _currentDepth = depth;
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
            return true;
        }

        Interlocked.Increment(ref _unknownOpcodes);
        if (_logger.IsEnabled(LogLevel.Trace))
            _logger.LogTrace("Opcode não mapeado 0x{Op:X4} ({Len} bytes)", opcode, body.Length);

        var opLo = (byte)(opcode & 0xFF);
        return opLo is 0x36 or 0x37 or 0x38 or 0x8D;
    }

    public void EmitDamage(DamageEvent e) => DamageEventParsed?.Invoke(this, e);
    public void EmitNickname(NicknameDiscoveredEvent e) => NicknameDiscovered?.Invoke(this, e);
    public void EmitLocalPlayer(LocalPlayerDiscoveredEvent e) => LocalPlayerDiscovered?.Invoke(this, e);
    public void EmitMobName(MobNameDiscoveredEvent e) => MobNameDiscovered?.Invoke(this, e);
    public void EmitNpcTemplate(NpcTemplateDiscoveredEvent e) => NpcTemplateDiscovered?.Invoke(this, e);
    public void EmitSummonDetected(SummonDetectedEvent e) => SummonDetected?.Invoke(this, e);
    public void EmitSummonAppeared(SummonAppearedEvent e) => SummonAppeared?.Invoke(this, e);
    public void EmitNpcAppeared(NpcAppearedEvent e) => NpcAppeared?.Invoke(this, e);
    public void EmitEntityRemoved(EntityRemovedEvent e) => EntityRemoved?.Invoke(this, e);
    public void EmitHpUpdate(HpUpdateEvent e) => HpUpdateEventParsed?.Invoke(this, e);
    public void EmitBossSkillCast(BossSkillCastEvent e) => BossSkillCastEventParsed?.Invoke(this, e);
    public void EmitBossEnrage(BossEnrageEvent e) => BossEnrageDetected?.Invoke(this, e);
    public void EmitServerClock(ServerClockEvent e) => ServerClockDiscovered?.Invoke(this, e);
    public void EmitPetCollection(PetCollectionEvent e) => PetCollectionReceived?.Invoke(this, e);
    public void EmitPetSoulsGained(PetSoulsGainedEvent e) => PetSoulsGained?.Invoke(this, e);
    public void EmitPetLeveledUp(PetLeveledUpEvent e) => PetLeveledUp?.Invoke(this, e);

    private sealed class StreamState(bool confirmed)
    {
        public GameStreamReassembler Reassembler { get; } = new();
        public bool Confirmed { get; set; } = confirmed;
        public bool Ignored { get; set; }
        public long BytesSeen { get; set; }
        public int ValidHits { get; set; }
    }
}
